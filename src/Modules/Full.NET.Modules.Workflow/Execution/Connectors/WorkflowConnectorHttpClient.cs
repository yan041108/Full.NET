using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.Modules.Workflow.Execution.Connectors;

/// <summary>只执行已绑定连接器的一次请求；租约重领不能替代稳定业务幂等键或未知结果对账。</summary>
internal sealed class WorkflowConnectorHttpClient(Func<WorkflowBoundHttpConnector, HttpClient> createClient,
    Func<string, string?> resolveSecret)
{
    public async Task<WorkflowConnectorCallResult> SendAsync(WorkflowBoundHttpConnector connector,
        Guid activationId, string inputJson, CancellationToken token, WorkflowConnectorPolicy? policy = null)
    {
        token.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Post, connector.Definition.Target);
        var timeout = policy?.TimeoutSeconds ?? connector.Definition.TimeoutSeconds;
        try
        {
            if (activationId == Guid.Empty || timeout < 1 || timeout > connector.Definition.TimeoutSeconds ||
                Encoding.UTF8.GetByteCount(inputJson) > 131072 || !TryCreateContent(request, inputJson, connector.Definition.RequestSchema))
                return Rejected("workflow.connector.input_invalid");
        }
        catch (JsonException) { return Rejected("workflow.connector.input_invalid"); }
        string? secret = null;
        if (connector.Definition.BearerSecretReference is { } reference)
        {
            secret = resolveSecret(reference);
            if (string.IsNullOrEmpty(secret) || secret.Length > 8192 || secret.Any(value => value <= 32 || value >= 127))
                return Rejected("workflow.connector.secret_unavailable");
        }
        request.Headers.TryAddWithoutValidation("Idempotency-Key", activationId.ToString("D"));
        if (secret is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(timeout));
        int? receivedStatus = null;
        try
        {
            using var client = createClient(connector);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            receivedStatus = status;
            if (status is >= 300 and < 400) return new("outcome_unknown", status, null, "workflow.connector.redirect_refused");
            if (status is 408 or 429 || status >= 500)
                return new(connector.Definition.SupportsIdempotency ? "retryable" : "outcome_unknown", status, null, "workflow.connector.remote_failure");
            if (!response.IsSuccessStatusCode) return new("rejected", status, null, "workflow.connector.remote_rejected");
            if (response.Content.Headers.ContentLength > WorkflowConnectorPolicy.MaximumResponseBytes)
                return new("failed", status, null, "workflow.connector.response_too_large");
            await using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            var buffer = new byte[WorkflowConnectorPolicy.MaximumResponseBytes + 1];
            var length = 0;
            while (length < buffer.Length)
            {
                var read = await body.ReadAsync(buffer.AsMemory(length), deadline.Token).ConfigureAwait(false);
                if (read == 0) break;
                length += read;
            }
            if (length > WorkflowConnectorPolicy.MaximumResponseBytes) return new("failed", status, null, "workflow.connector.response_too_large");
            var json = length == 0 ? "{}" : new UTF8Encoding(false, true).GetString(buffer, 0, length);
            using var responseBody = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            var root = responseBody.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() != root.EnumerateObject().Count())
                return new("failed", status, null, "workflow.connector.response_invalid");
            var action = policy?.ResponseAction(root) ?? WorkflowResponseAction.Apply;
            if (action == WorkflowResponseAction.Reject) return new("rejected", status, null, "workflow.connector.business_rejected");
            // 明确忽略或终止的返回不要求成功载荷。网络错误和不明确的业务码不能触发这些动作。
            if (action == WorkflowResponseAction.Invalid ||
                action == WorkflowResponseAction.Apply && !ValidResponse(root, connector.Definition.ResponseSchema))
                return new("failed", status, null, "workflow.connector.response_invalid");
            return new("succeeded", status, json, null);
        }
        catch (HttpRequestException exception) when (BlockedDestination(exception))
        { return Rejected("workflow.connector.destination_denied"); }
        catch (WorkflowConnectorDestinationException)
        { return Rejected("workflow.connector.destination_denied"); }
        catch (Exception exception) when (exception is DecoderFallbackException or JsonException)
        { return new("failed", receivedStatus, null, "workflow.connector.response_invalid"); }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            // 已收到的状态码属于本次尝试，响应体中断也必须保留它供对账。
            // 发送后失联不能证明远端未生效；仅明确支持幂等的固定版本允许稳定键重试。
            return new(connector.Definition.SupportsIdempotency ? "retryable" : "outcome_unknown", receivedStatus, null,
                "workflow.connector.result_unconfirmed");
        }
    }

    public static HttpClient CreateProtectedClient(WorkflowBoundHttpConnector connector)
    {
        var network = new WorkflowConnectorNetwork((host, token) => Dns.GetHostAddressesAsync(host, token), WorkflowConnectorNetwork.ConnectSocketAsync);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxResponseHeadersLength = 16,
            ConnectTimeout = TimeSpan.FromSeconds(Math.Min(10, connector.Definition.TimeoutSeconds)),
            ConnectCallback = (context, token) => network.ConnectAsync(connector.Definition.Target, context.DnsEndPoint, token)
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>命名客户端复用连接池；每个新连接仍按该请求的固定目标重新校验并固定DNS结果。</summary>
    public static HttpMessageHandler CreateProtectedHandler()
    {
        var network = new WorkflowConnectorNetwork((host, token) => Dns.GetHostAddressesAsync(host, token), WorkflowConnectorNetwork.ConnectSocketAsync);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxResponseHeadersLength = 16,
            ConnectTimeout = TimeSpan.FromSeconds(10), PooledConnectionLifetime = TimeSpan.FromMinutes(1),
            ConnectCallback = (context, token) => network.ConnectAsync(context.InitialRequestMessage.RequestUri
                ?? throw new WorkflowConnectorDestinationException(), context.DnsEndPoint, token)
        };
    }

    private static WorkflowConnectorCallResult Rejected(string code) => new("rejected", null, null, code);
    /// <summary>请求快照仍包含全部参数。每次发送从同一快照拆分请求头，禁止头参数重复进入正文。</summary>
    private static bool TryCreateContent(HttpRequestMessage request, string json, WorkflowFormSchema schema)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in document.RootElement.EnumerateObject())
            if (!values.TryAdd(field.Name, field.Value)) return false;
        if (!WorkflowFormValueValidator.Validate(schema, values)) return false;
        if (values.Keys.Any(WorkflowConnectorParameters.IsHeader))
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                foreach (var (key, value) in values)
                {
                    if (WorkflowConnectorParameters.IsHeader(key))
                    {
                        if (!WorkflowConnectorParameters.ValidHeader(key) || !WorkflowConnectorParameters.ValidHeaderValue(value)) return false;
                        request.Headers.Add(key["header.".Length..], value.GetString());
                        continue;
                    }
                    writer.WritePropertyName(key);
                    value.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            json = Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return true;
    }

    private static bool ValidResponse(JsonElement body, WorkflowFormSchema schema)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in schema.Sections.SelectMany(section => section.Fields))
        {
            if (!WorkflowConnectorParameters.TryReadPath(body, field.FieldKey, out var value)) return false;
            if (value.ValueKind != JsonValueKind.Undefined) values.Add(field.FieldKey, value);
        }
        return WorkflowFormValueValidator.Validate(schema, values);
    }

    private static bool BlockedDestination(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is WorkflowConnectorDestinationException) return true;
        return false;
    }
}

/// <summary>结果不含凭据或网络异常原文，未知副作用必须由活动状态机保存并挂起对账。</summary>
internal sealed record WorkflowConnectorCallResult(string OutcomeKey, int? HttpStatusCode, string? ResponseJson, string? ErrorKey);
