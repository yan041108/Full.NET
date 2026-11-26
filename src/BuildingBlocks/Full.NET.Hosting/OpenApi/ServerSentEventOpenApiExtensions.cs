using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Full.NET.Hosting.OpenApi;

/// <summary>为手动写入的 SSE 响应声明静态事件类型，保持实际传输与生成契约一致。</summary>
public static class ServerSentEventOpenApiExtensions
{
    /// <summary>登记一个 SSE 事件名称与具体载荷类型；多个事件合成为 OpenAPI 3.2 的 itemSchema。</summary>
    /// <typeparam name="TPayload">已在源生成 JSON 上下文登记的事件载荷类型。</typeparam>
    /// <param name="builder">流式端点。</param>
    /// <param name="eventName">实际写入 SSE event 字段的稳定名称。</param>
    /// <returns>原端点构建器。</returns>
    public static RouteHandlerBuilder ProducesServerSentEvent<TPayload>(this RouteHandlerBuilder builder, string eventName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        if (eventName.AsSpan().ContainsAny('\r', '\n')) throw new ArgumentException("SSE 事件名称不得换行。", nameof(eventName));
        return builder.WithMetadata(new ServerSentEventMetadata(eventName, typeof(TPayload)))
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream");
    }

    internal static async Task ApplyAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var events = context.Description.ActionDescriptor.EndpointMetadata.OfType<ServerSentEventMetadata>().ToArray();
        if (events.Length == 0) return;
        if (events.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count() != events.Length)
            throw new InvalidOperationException("SSE 事件名称重复，不能生成有歧义的客户端契约。");
        var alternatives = new List<IOpenApiSchema>();
        foreach (var entry in events)
        {
            var payload = await context.GetOrCreateSchemaAsync(entry.PayloadType, cancellationToken: cancellationToken).ConfigureAwait(false);
            alternatives.Add(new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string>(["event", "data"], StringComparer.Ordinal),
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["event"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create(entry.Name)!] },
                    ["data"] = payload
                }
            });
        }
        if (operation.Responses?["200"] is not OpenApiResponse response)
            throw new InvalidOperationException("SSE 端点缺少成功响应元数据。");
        response.Content ??= new Dictionary<string, IOpenApiMediaType>();
        response.Content["text/event-stream"] = new OpenApiMediaType
        {
            ItemSchema = new OpenApiSchema { OneOf = alternatives }
        };
    }

    private sealed record ServerSentEventMetadata(string Name, Type PayloadType);
}
