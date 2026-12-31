using System.Text.Json;

namespace Full.NET.UnitTests.CodeGeneration;

/// <summary>为其他诊断场景补齐生产缓存配置，保留用例本身的 JSON 布局和无效输入。</summary>
internal static class DiagnoseProductionTestConfiguration
{
    internal static string WithCache(string configuration)
    {
        const string cache = """ "Cache":{"RedisConnectionString":"cache.example.invalid:6380,ssl=true"} """;
        try
        {
            using var document = JsonDocument.Parse(configuration,
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || root.EnumerateObject().Any(property => property.Name.Equals("Cache", StringComparison.OrdinalIgnoreCase)
                    || property.Name.StartsWith("Cache:", StringComparison.OrdinalIgnoreCase)))
                return configuration;

            var objectText = root.GetRawText();
            var objectStart = configuration.IndexOf(objectText, StringComparison.Ordinal);
            return configuration.Insert(objectStart + 1, cache + (root.EnumerateObject().Any() ? "," : ""));
        }
        catch (JsonException)
        {
            return configuration;
        }
    }
}
