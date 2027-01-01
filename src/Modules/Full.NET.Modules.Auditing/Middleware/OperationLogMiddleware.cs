using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Full.NET.Modules.Auditing.Features.WriteOperationLogs;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Auditing.Middleware;

/// <summary>
/// HTTP 操作日志中间件。记录已认证用户的写操作请求（POST/PUT/PATCH/DELETE，排除 /health /openapi /scalar 等非业务端点），
/// 汇总行包含 ActionKey、HTTP 方法、路径、状态码、耗时、用户/租户、TraceId、IP 指纹、权限码等，
/// 由 OperationLogWriter 捕获，经有界缓冲与协调器写入 B1。B0 由模块在业务事务内独立记录。
/// </summary>
internal sealed class OperationLogMiddleware(RequestDelegate next)
{
    private const string TenantItemKey = "FullNet.TenantId";
    private const int MaxPathLength = 512;
    private const int MaxActionKeyLength = 256;
    private const int MaxPermissionLength = 128;
    private const int MaxRequiredPermissions = 16;
    private const string OpenAccessPermissionPrefix = "FullNet.OpenAccess:";

    private static readonly HashSet<string> MutationMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Post,
        HttpMethods.Put,
        HttpMethods.Patch,
        HttpMethods.Delete,
    };

    public async Task InvokeAsync(
        HttpContext httpContext,
        OperationLogWriter writer,
        AuditOperationDetailsCapture? detailsCapture = null)
    {
        if (!ShouldCapture(httpContext))
        {
            await next(httpContext).ConfigureAwait(false);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var unhandled = false;
        try
        {
            await next(httpContext).ConfigureAwait(false);
        }
        catch (Exception)
        {
            unhandled = true;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            var model = BuildModel(httpContext, stopwatch.Elapsed, unhandled);
            if (detailsCapture?.TryCapture(httpContext) is { } details)
            {
                model = model with { Details = details };
            }

            writer.Capture(model);
        }
    }

    private static bool ShouldCapture(HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (!MutationMethods.Contains(httpContext.Request.Method))
        {
            return false;
        }

        var path = httpContext.Request.Path;
        if (!path.StartsWithSegments("/api"))
        {
            return false;
        }

        if (path.StartsWithSegments("/health")
            || path.StartsWithSegments("/openapi")
            || path.StartsWithSegments("/scalar"))
        {
            return false;
        }

        return true;
    }

    private static OperationLogWriteModel BuildModel(
        HttpContext httpContext,
        TimeSpan elapsed,
        bool unhandled)
    {
        Guid? userId = null;
        var subject = httpContext.User.FindFirst(FullNetIdentityClaimTypes.Subject)?.Value;
        if (Guid.TryParse(subject, out var parsedUserId))
        {
            userId = parsedUserId;
        }

        Guid? tenantId = null;
        if (httpContext.Items.TryGetValue(TenantItemKey, out var tenantValue)
            && tenantValue is Guid parsedTenantId)
        {
            tenantId = parsedTenantId;
        }

        var method = httpContext.Request.Method;
        if (method.Length > 16)
        {
            method = method[..16];
        }

        var path = httpContext.Request.Path.Value ?? "/";
        if (path.Length > MaxPathLength)
        {
            path = path[..MaxPathLength];
        }

        var endpointName = httpContext.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
        var actionKey = AuditReliabilityCatalog.ResolveHttpAction(endpointName) ?? $"{method} {path}";
        if (actionKey.Length > MaxActionKeyLength)
        {
            actionKey = actionKey[..MaxActionKeyLength];
        }

        var requiredPermissions = ResolveRequiredPermissions(httpContext);
        var permissionCode = requiredPermissions.Length == 1
            ? requiredPermissions[0]
            : null;

        var traceId = Full.NET.Hosting.Observability.HttpLogCorrelation.Capture(httpContext).TraceId;
        if (traceId is { Length: > 64 })
        {
            traceId = traceId[..64];
        }

        var durationMs = elapsed.TotalMilliseconds > int.MaxValue
            ? int.MaxValue
            : (int)Math.Round(elapsed.TotalMilliseconds);
        var statusCode = httpContext.Response.StatusCode;

        return new OperationLogWriteModel(
            actionKey,
            method,
            path,
            statusCode,
            durationMs,
            !unhandled && statusCode < StatusCodes.Status400BadRequest,
            userId,
            tenantId,
            string.IsNullOrWhiteSpace(traceId) ? null : traceId,
            FingerprintClientIp(httpContext),
            permissionCode)
        {
            RequiredPermissions = requiredPermissions,
        };
    }

    private static ImmutableArray<string> ResolveRequiredPermissions(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        if (endpoint is null || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return [];
        }

        var required = ImmutableArray.CreateBuilder<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var authorization in endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>())
        {
            if (authorization.Policy is not { } policy
                || !TryReadRequiredPermission(policy, out var permissionCode))
            {
                continue;
            }

            if (permissionCode.Length > MaxPermissionLength)
            {
                return [];
            }

            if (!seen.Add(permissionCode))
            {
                continue;
            }

            if (required.Count == MaxRequiredPermissions)
            {
                // 授权要求超过诊断预算时不返回残缺集合，旧单值字段也必须留空。
                return [];
            }

            required.Add(permissionCode);
        }

        return required.ToImmutable();
    }

    private static bool TryReadRequiredPermission(string policy, out string permissionCode)
    {
        if (FullNetPermissionPolicies.TryRead(policy, out permissionCode))
        {
            return true;
        }

        if (policy.StartsWith(OpenAccessPermissionPrefix, StringComparison.Ordinal)
            && policy.Length > OpenAccessPermissionPrefix.Length)
        {
            permissionCode = policy[OpenAccessPermissionPrefix.Length..];
            return true;
        }

        permissionCode = string.Empty;
        return false;
    }

    private static string? FingerprintClientIp(HttpContext httpContext)
    {
        var address = httpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        return Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(address)));
    }
}
