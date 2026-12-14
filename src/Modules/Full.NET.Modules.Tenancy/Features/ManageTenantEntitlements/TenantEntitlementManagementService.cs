using System.Text.RegularExpressions;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements;

/// <summary>在本地命令事务中维护权益目录、租户绑定和全局执行阶段。</summary>
internal sealed partial class TenantEntitlementManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    TenantEntitlementQueryService queries,
    IClock clock,
    IIdGenerator idGenerator)
{
    private static readonly Regex CodePattern = CodeRegex();

    /// <summary>用规范化编码创建活动权益目录条目；不覆盖已存在的同码条目。</summary>
    /// <param name="request">待创建条目的编码与元数据。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>新条目；编码无效或已存在时返回失败。</returns>
    public Task<Result<TenantEntitlementCatalogResponse>> CreateCatalogAsync(
        CreateTenantEntitlementCatalogRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(
            token => CreateCatalogCoreAsync(request, token),
            cancellationToken);

    /// <summary>为指定租户新增一条绑定，目录条目必须存在且仍启用。</summary>
    /// <param name="tenantId">目标租户标识。</param>
    /// <param name="request">要绑定的权益与生效窗口。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>新建的管理视图；目录不可用时返回失败。</returns>
    /// <remarks>每次创建分配新的绑定标识，不按租户和权益合并，也不保证请求重放幂等。</remarks>
    public Task<Result<TenantEntitlementBindingResponse>> CreateBindingAsync(
        Guid tenantId,
        CreateTenantEntitlementBindingRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(
            token => CreateBindingCoreAsync(tenantId, request, token),
            cancellationToken);

    /// <summary>使用调用方看到的版本更新全局执行阶段，避免覆盖并发修改。</summary>
    /// <param name="request">目标阶段和调用方最后读取的版本。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>更新后的阶段与版本；阶段无效或当前版本不匹配时返回失败。</returns>
    public Task<Result<TenantEntitlementEnforcementResponse>> UpdateEnforcementPhaseAsync(
        UpdateTenantEntitlementEnforcementRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(
            token => UpdateEnforcementPhaseCoreAsync(request, token),
            cancellationToken);

    internal static Result<string> ValidateCatalogCode(string? code)
    {
        var normalized = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!CodePattern.IsMatch(normalized))
        {
            return Result<string>.Failure(new Error(
                TenancyErrorCodes.EntitlementCodeInvalid,
                "Entitlement code is invalid.",
                ErrorType.Validation));
        }

        return Result<string>.Success(normalized);
    }

    private async Task<Result<TenantEntitlementCatalogResponse>> CreateCatalogCoreAsync(
        CreateTenantEntitlementCatalogRequest request,
        CancellationToken cancellationToken)
    {
        var codeValidation = ValidateCatalogCode(request.Code);
        if (!codeValidation.IsSuccess)
        {
            return Result<TenantEntitlementCatalogResponse>.Failure(codeValidation.Error!);
        }

        var existing = await queryExecutor.QuerySingleOrDefaultAsync<TenantEntitlementCatalogRecord>(
                TenantEntitlementSql.FindCatalogByCode,
                Tenancy.Persistence.TenancySqlParameters.Create(("Code", codeValidation.Value)),
                cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return Result<TenantEntitlementCatalogResponse>.Failure(new Error(
                TenancyErrorCodes.EntitlementCodeExists,
                "The entitlement code already exists.",
                ErrorType.Conflict));
        }

        var now = clock.UtcNow;
        var id = idGenerator.NewId();
        await commandExecutor.ExecuteAsync(
                TenantEntitlementSql.InsertCatalog,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("Id", id),
                    ("Code", codeValidation.Value),
                    ("Name", request.Name.Trim()),
                    ("Description", request.Description?.Trim()),
                    ("EntitlementType", request.EntitlementType.Trim()),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now)),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<TenantEntitlementCatalogResponse>.Success(
            new TenantEntitlementCatalogResponse(
                id,
                codeValidation.Value!,
                request.Name.Trim(),
                request.Description?.Trim(),
                request.EntitlementType.Trim(),
                true,
                1));
    }

    private async Task<Result<TenantEntitlementBindingResponse>> CreateBindingCoreAsync(
        Guid tenantId,
        CreateTenantEntitlementBindingRequest request,
        CancellationToken cancellationToken)
    {
        var entitlement = await queryExecutor.QuerySingleOrDefaultAsync<TenantEntitlementCatalogRecord>(
                TenantEntitlementSql.FindCatalogById,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("EntitlementId", request.EntitlementId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (entitlement is null || !entitlement.IsActive)
        {
            return Result<TenantEntitlementBindingResponse>.Failure(new Error(
                TenancyErrorCodes.EntitlementBindingNotFound,
                "The entitlement catalog entry was not found.",
                ErrorType.NotFound));
        }

        var now = clock.UtcNow;
        var id = idGenerator.NewId();
        await commandExecutor.ExecuteAsync(
                TenantEntitlementSql.InsertBinding,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("Id", id),
                    ("TenantId", tenantId),
                    ("EntitlementId", request.EntitlementId),
                    ("EffectiveFromUtc", request.EffectiveFromUtc),
                    ("EffectiveToUtc", request.EffectiveToUtc),
                    ("SourcePackageId", request.SourcePackageId),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now)),
                cancellationToken)
            .ConfigureAwait(false);
        var bindings = await queries.ListBindingsAsync(tenantId, cancellationToken)
            .ConfigureAwait(false);
        var created = bindings.Value!.FirstOrDefault(binding => binding.Id == id);
        if (created is null)
        {
            return Result<TenantEntitlementBindingResponse>.Failure(new Error(
                TenancyErrorCodes.EntitlementBindingNotFound,
                "The entitlement binding was not found after creation.",
                ErrorType.NotFound));
        }

        return Result<TenantEntitlementBindingResponse>.Success(created);
    }

    private async Task<Result<TenantEntitlementEnforcementResponse>> UpdateEnforcementPhaseCoreAsync(
        UpdateTenantEntitlementEnforcementRequest request,
        CancellationToken cancellationToken)
    {
        var phase = request.Phase?.Trim() ?? string.Empty;
        if (phase is not (
            TenantEntitlementEnforcementPhases.Compatibility
            or TenantEntitlementEnforcementPhases.Shadow
            or TenantEntitlementEnforcementPhases.Enforced))
        {
            return Result<TenantEntitlementEnforcementResponse>.Failure(new Error(
                TenancyErrorCodes.EntitlementPhaseInvalid,
                "Entitlement enforcement phase is invalid.",
                ErrorType.Validation));
        }

        var affected = await commandExecutor.ExecuteAsync(
                TenantEntitlementSql.UpdateEnforcementPhase,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("SettingsId", TenancySettingsConstants.SettingsId),
                    ("Phase", phase),
                    ("UpdatedAtUtc", clock.UtcNow),
                    ("Version", request.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected != 1)
        {
            return Result<TenantEntitlementEnforcementResponse>.Failure(new Error(
                TenancyErrorCodes.SettingsVersionConflict,
                "Tenancy settings were updated concurrently.",
                ErrorType.Conflict));
        }

        return await queries.GetEnforcementPhaseAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // 与 TenantEntitlementCatalogCodes 一致：单段 snake 或多段 dot 机器码（如 compatibility.baseline）。
    [GeneratedRegex("^[a-z](?:[a-z0-9_]{2,63}|[a-z0-9_]*(?:\\.[a-z][a-z0-9_]*)+)$")]
    private static partial Regex CodeRegex();
}
