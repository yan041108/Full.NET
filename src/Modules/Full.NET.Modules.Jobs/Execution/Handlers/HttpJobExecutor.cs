using System.Net.Http.Headers;
using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Serialization;
using Full.NET.Modules.Settings.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Execution.Handlers;

/// <summary>可配置 HTTP 任务执行器；解析 Args、SSRF 校验后发起无 Body 请求。</summary>
internal sealed class HttpJobExecutor(
    IHttpClientFactory httpClientFactory,
    ISettingsSecretValueResolver secretValueResolver,
    IOptions<JobsHttpOptions> httpOptions) : IJobHandlerExecutor
{
    public const string HttpClientName = "Jobs.Http";

    internal const string WriteReplayBlocked = "jobs.http_write_replay_blocked";

    private const int MaxErrorBodyBytes = 2048;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public string HandlerKind => JobHandlerKinds.Http;

    public async Task ExecuteAsync(
        JobExecutionContext context,
        CancellationToken cancellationToken)
    {
        var args = DeserializeArgs(context.ArgsJson);
        if (!HttpJobArgsValidator.TryValidate(args, rejectSensitivePlainHeaders: true, out _))
        {
            throw new InvalidOperationException("HTTP job args are invalid.");
        }

        var safeToRetry = HttpJobArgsValidator.IsSafeToRetry(args.Method);
        // 旧租约可能已发送写请求，数据库无法证明目标端未提交。再次领取时在任何网络调用前停止。
        if (context.AttemptCount > 1 && !safeToRetry)
        {
            throw new InvalidOperationException(WriteReplayBlocked);
        }

        if (!Uri.TryCreate(args.Url.Trim(), UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("HTTP job URL is invalid.");
        }

        var allowPrivate = httpOptions.Value.AllowPrivateNetwork;
        var (allowed, reason) = await HttpSsrfGuard
            .ValidateAsync(uri, allowPrivate, cancellationToken)
            .ConfigureAwait(false);
        if (!allowed)
        {
            throw new InvalidOperationException(reason ?? "HTTP job URL is blocked.");
        }

        using var request = new HttpRequestMessage(
            new HttpMethod(args.Method.Trim().ToUpperInvariant()),
            uri);
        request.Headers.TryAddWithoutValidation("User-Agent", "Full.NET-Jobs/1.0");

        if (args.Headers is not null)
        {
            foreach (var (name, value) in args.Headers)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }

        if (args.SecretHeaders is not null)
        {
            foreach (var (name, reference) in args.SecretHeaders)
            {
                var resolved = await secretValueResolver
                    .ResolveSecretValueAsync(reference.ConfigKey, cancellationToken)
                    .ConfigureAwait(false);
                if (!resolved.IsSuccess || string.IsNullOrEmpty(resolved.Value))
                {
                    throw new InvalidOperationException(
                        "HTTP job secret header could not be resolved.");
                }

                request.Headers.Remove(name);
                request.Headers.TryAddWithoutValidation(name, resolved.Value);
            }
        }

        var timeoutSeconds = args.TimeoutSeconds ?? 30;
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var response = await SendAsync(client, request, safeToRetry, timeoutSource.Token, cancellationToken)
            .ConfigureAwait(false);

        var successCodes = args.SuccessStatusCodes ?? [200, 201, 202, 204];
        if (successCodes.Contains((int)response.StatusCode))
        {
            return;
        }

        string summary;
        try
        {
            summary = await BuildFailureSummaryAsync(request.Method.Method, uri, response, timeoutSource.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            summary = $"HTTP {(int)response.StatusCode}; response body deadline exceeded.";
        }
        // 自定义成功码优先。只重试只读请求的短暂故障，认证、校验及其他业务错误直接失败。
        if (safeToRetry && (int)response.StatusCode is 408 or 429 or 500 or 502 or 503 or 504)
        {
            throw new RetryableJobException(summary);
        }

        throw new InvalidOperationException(summary);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpRequestMessage request, bool safeToRetry,
        CancellationToken requestToken, CancellationToken executionToken)
    {
        try
        {
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (safeToRetry && !executionToken.IsCancellationRequested)
        {
            throw new RetryableJobException("HTTP request timed out.");
        }
        catch (HttpRequestException exception) when (safeToRetry && !executionToken.IsCancellationRequested &&
            exception.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded
                or HttpRequestError.NameResolutionError)
        {
            throw new RetryableJobException("HTTP request encountered a temporary network error.");
        }
    }

    private static HttpJobArgs DeserializeArgs(string? argsJson)
    {
        if (string.IsNullOrWhiteSpace(argsJson))
        {
            throw new InvalidOperationException("HTTP job args are required.");
        }

        return JsonSerializer.Deserialize(
                argsJson,
                JobsJsonSerializerContext.Default.HttpJobArgs)
            ?? throw new InvalidOperationException("HTTP job args are invalid.");
    }

    private static async Task<string> BuildFailureSummaryAsync(
        string method,
        Uri uri,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string reason = response.ReasonPhrase ?? string.Empty;
        try
        {
            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            var buffer = new byte[MaxErrorBodyBytes];
            var read = await stream
                .ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                .ConfigureAwait(false);
            if (read > 0)
            {
                reason = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // 错误摘要仅使用状态行；读取响应体失败时保留 reason phrase。
        }

        var hostPath = $"{uri.Host}{uri.AbsolutePath}";
        var trimmedReason = reason.Length > 256 ? reason[..256] : reason;
        return $"{method} {hostPath} failed with {(int)response.StatusCode}: {trimmedReason}";
    }
}
