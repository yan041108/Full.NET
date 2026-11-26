using System.Text.Json;
using Full.NET.Hosting.OpenApi;
using Full.NET.Hosting.Serialization;
using Full.NET.Modules.Ai.Contracts;
using Full.NET.Modules.Ai.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Full.NET.UnitTests.Hosting;

/// <summary>真实导出的 SSE Schema 必须把 event 名称与对应 data 载荷绑定。</summary>
[TestClass]
public sealed class ServerSentEventOpenApiTests
{
    [TestMethod]
    public async Task Event_schema_preserves_each_named_payload_without_reflection_fallback()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddEndpointsApiExplorer().AddFullNetOpenApi().AddFullNetJson();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Clear();
            options.SerializerOptions.TypeInfoResolverChain.Add(AiJsonSerializerContext.Default);
            options.SerializerOptions.TypeInfoResolverChain.Add(HostingJsonSerializerContext.Default);
        });
        await using var app = builder.Build();
        app.MapGet("/events", () => Microsoft.AspNetCore.Http.Results.Empty).AllowAnonymous()
            .ProducesServerSentEvent<AiChatStreamDeltaEvent>("delta")
            .ProducesServerSentEvent<AiChatStreamDoneEvent>("done")
            .ProducesServerSentEvent<AiChatStreamErrorEvent>("error");
        app.MapFullNetOpenApi();
        await app.StartAsync();
        using var http = new HttpClient();
        using var response = await http.GetAsync(app.Urls.Single() + "/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("3.2.0", document.RootElement.GetProperty("openapi").GetString());
        var variants = document.RootElement.GetProperty("paths").GetProperty("/events").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("text/event-stream")
            .GetProperty("itemSchema").GetProperty("oneOf").EnumerateArray().ToArray();
        Assert.HasCount(3, variants);
        var names = variants.Select(variant => variant.GetProperty("properties").GetProperty("event")
            .GetProperty("enum")[0].GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { "delta", "done", "error" }, names);
        var expectedProperties = new[] { "delta", "assistantMessageId", "message" };
        for (var index = 0; index < variants.Length; index++)
        {
            var variant = variants[index];
            CollectionAssert.AreEquivalent(new[] { "event", "data" }, variant.GetProperty("required")
                .EnumerateArray().Select(value => value.GetString()).ToArray());
            var payload = variant.GetProperty("properties").GetProperty("data");
            if (payload.TryGetProperty("$ref", out var reference))
                payload = document.RootElement.GetProperty("components").GetProperty("schemas")
                    .GetProperty(reference.GetString()!.Split('/').Last());
            Assert.IsTrue(payload.GetProperty("properties").TryGetProperty(expectedProperties[index], out _));
        }
    }
}
