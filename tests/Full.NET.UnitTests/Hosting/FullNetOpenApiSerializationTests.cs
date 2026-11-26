using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using Full.NET.Hosting.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Hosting;

/// <summary>文件与流虽然不走 JSON 请求绑定，OpenAPI 的静态 Schema 导出仍需要其声明类型元数据。</summary>
[TestClass]
public sealed class FullNetOpenApiSerializationTests
{
    [TestMethod]
    public void Multipart_and_stream_schema_roots_are_available_without_reflection()
    {
        using var services = new ServiceCollection().AddFullNetJson().BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        foreach (var resolver in options.TypeInfoResolverChain.OfType<DefaultJsonTypeInfoResolver>().ToArray())
            options.TypeInfoResolverChain.Remove(resolver);
        foreach (var type in new[] { typeof(IFormFile), typeof(IFormFileCollection), typeof(Stream) })
        {
            Assert.IsNotNull(HostingJsonSerializerContext.Default.GetTypeInfo(type));
            Assert.IsNotNull(options.GetJsonSchemaAsNode(type));
        }
    }

    [TestMethod]
    public void Prompt_version_generated_json_matches_non_nullable_client_schema()
    {
        using var services = new ServiceCollection().AddFullNetJson().BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        options.TypeInfoResolverChain.Insert(0, Full.NET.Modules.Ai.Serialization.AiJsonSerializerContext.Default);
        var body = new Full.NET.Modules.Ai.Contracts.AiPromptBody(Guid.NewGuid(), "zh-CN", "{{input}}", 10, 10);
        var response = new Full.NET.Modules.Ai.Contracts.AiPromptVersionResponse(
            Guid.NewGuid(), Guid.NewGuid(), 1, body, 1, "fixture", "fixture", "hash", false, DateTimeOffset.UtcNow);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(response, options));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json"))) root = root.Parent;
        Assert.IsNotNull(root);
        using var openApi = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName,
            "contracts", "openapi", "fullnet-client-v1.openapi.json")));
        var schema = openApi.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("AiPromptVersionResponse").GetProperty("properties");
        // 缺失执行绑定时仍输出非空兜底，验证真实源生成序列化与收紧后的客户端契约一致。
        foreach (var name in new[] { "definitionKey", "inputSchemaKey", "outputSchemaKey", "retrievalStrategyKey" })
        {
            Assert.AreEqual(JsonValueKind.String, document.RootElement.GetProperty(name).ValueKind);
            Assert.AreEqual("string", schema.GetProperty(name).GetProperty("type").GetString());
        }
        Assert.AreEqual(JsonValueKind.Array, document.RootElement.GetProperty("allowedToolNames").ValueKind);
        Assert.AreEqual(0, document.RootElement.GetProperty("allowedToolNames").GetArrayLength());
        Assert.AreEqual("array", schema.GetProperty("allowedToolNames").GetProperty("type").GetString());
    }
}
