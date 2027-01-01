using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Full.NET.Data.Abstractions;

namespace Full.NET.IntegrationTests.Api;

/// <summary>
/// 从真实 Integration Host 导出并核对客户端 OpenAPI 规范化快照。
/// </summary>
internal static class OpenApiClientSnapshotContractAssertions
{
    private const string ExportPathEnvironmentVariable =
        "FULLNET_CLIENT_OPENAPI_EXPORT_PATH";

    public static async Task VerifyAsync(
        HttpClient client,
        DatabaseProvider provider,
        CancellationToken cancellationToken = default,
        string? exportPathOverride = null)
    {
        using var response = await client.GetAsync("/openapi/v1.json", cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var rawDocument = await response.Content.ReadAsStringAsync(cancellationToken);
        AssertOmittablePropertiesAreOptional(rawDocument);
        AssertKnowledgeFileContract(rawDocument);
        // 企业示例声明无损 Decimal 转换器时，客户端不能把金额推断成浮点数或任意 JSON。
        using (var wireDocument = JsonDocument.Parse(rawDocument))
        {
            var schemas = wireDocument.RootElement.GetProperty("components").GetProperty("schemas");
            if (schemas.TryGetProperty("EnterpriseRequestResponse", out var enterprise))
                Assert.AreEqual("string", enterprise.GetProperty("properties").GetProperty("totalAmount").GetProperty("type").GetString());
        }

        var exportPath = exportPathOverride ?? Environment.GetEnvironmentVariable(ExportPathEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            var exportDirectory = Path.GetDirectoryName(exportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }
            await File.WriteAllTextAsync(
                exportPath,
                rawDocument,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                cancellationToken);
            return;
        }

        var repositoryRoot = FindRepositoryRoot();
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"fullnet-client-openapi-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            var rawPath = Path.Combine(temporaryDirectory, "runtime.openapi.json");
            var normalizedPath = Path.Combine(temporaryDirectory, "normalized.openapi.json");
            await File.WriteAllTextAsync(
                rawPath,
                rawDocument,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                cancellationToken);
            await NormalizeAsync(
                repositoryRoot,
                rawPath,
                normalizedPath,
                cancellationToken);

            var expectedPath = Path.Combine(
                repositoryRoot,
                "contracts",
                "openapi",
                "fullnet-client-v1.openapi.json");
            var expected = (await File.ReadAllTextAsync(expectedPath, cancellationToken))
                .ReplaceLineEndings("\n");
            var actual = (await File.ReadAllTextAsync(normalizedPath, cancellationToken))
                .ReplaceLineEndings("\n");
            // 整份快照按序精确比较，差异仅报告位置和长度，避免测试框架把数兆字节的文档重复写入日志。
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                Assert.Fail($"{provider} 客户端 OpenAPI 快照漂移：{FindFirstDifference(expected, actual)}"
                    + $"期望长度 {expected.Length}，实际长度 {actual.Length}。");
            }
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    /// <summary>上传必须表达原始二进制流，来源下载和删除不得伪装成 JSON 成功响应。</summary>
    private static void AssertKnowledgeFileContract(string rawDocument)
    {
        using var document = JsonDocument.Parse(rawDocument);
        var root = document.RootElement;
        var paths = root.GetProperty("paths");
        const string route = "/api/v1/ai/knowledge-bases/{knowledgeBaseId}/documents/{documentId}";
        var upload = paths.GetProperty(route + "/versions").GetProperty("post");
        Assert.AreEqual("aiUploadKnowledgeVersion", upload.GetProperty("operationId").GetString());
        var body = upload.GetProperty("requestBody");
        Assert.IsTrue(body.GetProperty("required").GetBoolean());
        var content = body.GetProperty("content");
        CollectionAssert.AreEquivalent(new[] { "application/pdf", "text/markdown", "text/plain", "text/csv", "text/html", "application/msword",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.ms-excel",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.ms-powerpoint",
            "application/vnd.openxmlformats-officedocument.presentationml.presentation", "image/jpeg", "image/png", "image/apng",
            "image/webp", "image/bmp", "image/tiff", "image/gif", "image/heic", "image/heif", "image/avif", "image/jp2", "image/jxl",
            "image/vnd.microsoft.icon", "image/x-tga", "image/vnd.zbrush.pcx", "image/x-portable-anymap", "image/x-portable-bitmap",
            "image/x-portable-graymap", "image/x-portable-pixmap", "image/svg+xml", "image/wmf", "image/emf", "image/vnd.adobe.photoshop" },
            content.EnumerateObject().Select(item => item.Name).ToArray());
        foreach (var item in content.EnumerateObject())
        {
            var schema = item.Value.GetProperty("schema");
            if (schema.TryGetProperty("$ref", out var reference))
                schema = root.GetProperty("components").GetProperty("schemas").GetProperty(reference.GetString()!.Split('/')[^1]);
            Assert.AreEqual("string", schema.GetProperty("type").GetString());
            Assert.AreEqual("binary", schema.GetProperty("format").GetString());
        }
        Assert.IsTrue(upload.GetProperty("security").GetArrayLength() > 0);
        CollectionAssert.AreEquivalent(new[] { "knowledgeBaseId", "documentId", "version", "requestKey", "fileName", "parsingPolicy" },
            upload.GetProperty("parameters").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToArray());
        Assert.IsTrue(upload.GetProperty("parameters").EnumerateArray().Where(item => item.GetProperty("name").GetString() != "parsingPolicy").All(item => item.GetProperty("required").GetBoolean()));
        var policy = upload.GetProperty("parameters").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "parsingPolicy");
        Assert.AreEqual("query", policy.GetProperty("in").GetString());
        Assert.IsFalse(policy.TryGetProperty("required", out var policyRequired) && policyRequired.GetBoolean());
        var schemas = root.GetProperty("components").GetProperty("schemas");
        CollectionAssert.AreEquivalent(new[] { "blockSequence", "kind", "pageNumber", "paragraphNumber", "tableNumber", "rowNumber", "cellNumber", "grid", "slide", "htmlPath", "image" },
            schemas.GetProperty("AiKnowledgeSourceLocationResponse").GetProperty("properties").EnumerateObject().Select(item => item.Name).ToArray());
        CollectionAssert.AreEquivalent(new[] { "frameNumber", "imageWidth", "imageHeight", "x", "y", "width", "height", "confidence", "tableNumber", "rowNumber", "columnNumber", "parent" },
            schemas.GetProperty("AiKnowledgeImageLocationResponse").GetProperty("properties").EnumerateObject().Select(item => item.Name).ToArray());
        Assert.IsTrue(upload.GetProperty("responses").GetProperty("202").GetProperty("content").TryGetProperty("application/json", out _));
        var source = paths.GetProperty(route + "/versions/{versionId}/source").GetProperty("get");
        Assert.IsTrue(source.GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/octet-stream", out _));
        var deleted = paths.GetProperty(route).GetProperty("delete").GetProperty("responses").GetProperty("204");
        Assert.IsFalse(deleted.TryGetProperty("content", out _));
    }

    /// <summary>
    /// 核对响应序列化时允许省略的兼容字段不会被客户端契约误标为必填。
    /// </summary>
    /// <param name="rawDocument">运行时导出的原始 OpenAPI 文档。</param>
    private static void AssertOmittablePropertiesAreOptional(string rawDocument)
    {
        using var document = JsonDocument.Parse(rawDocument);
        var requestSchema = document.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("CodeGenerationPreviewRequest");
        var requiredProperties = requestSchema
            .GetProperty("required")
            .EnumerateArray()
            .Select(property => property.GetString())
            .ToArray();

        Assert.IsFalse(
            requiredProperties.Contains("hasVersion", StringComparer.Ordinal),
            "CodeGenerationPreviewRequest.hasVersion 可在现代响应中省略，不得生成必填客户端守卫。");
        var citation = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("AiKnowledgeCitationResponse");
        Assert.IsTrue(citation.GetProperty("properties").TryGetProperty("docxLocation", out _));
        // TXT/PDF 及旧历史可以省略 DOCX 坐标，客户端不能要求新增兼容字段。
        Assert.IsFalse(citation.TryGetProperty("required", out var citationRequired)
            && citationRequired.EnumerateArray().Any(property => property.GetString() == "docxLocation"));
        Assert.IsTrue(citation.GetProperty("properties").TryGetProperty("sourceLocation", out _));
        Assert.IsFalse(citation.TryGetProperty("required", out citationRequired)
            && citationRequired.EnumerateArray().Any(property => property.GetString() == "sourceLocation"));
    }

    private static async Task NormalizeAsync(
        string repositoryRoot,
        string inputPath,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("node")
        {
            WorkingDirectory = repositoryRoot,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(
            Path.Combine(repositoryRoot, "scripts", "openapi", "snapshot-client-openapi.mjs"));
        startInfo.ArgumentList.Add("--normalize-only");
        startInfo.ArgumentList.Add("--input");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("--output");
        startInfo.ArgumentList.Add(outputPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 Node.js OpenAPI 规范化进程。");
        var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var standardError = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                "OpenAPI 规范化失败。"
                + Environment.NewLine
                + await standardOutput
                + Environment.NewLine
                + await standardError);
        }
    }

    private static string FindFirstDifference(string expected, string actual)
    {
        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');
        var count = Math.Max(expectedLines.Length, actualLines.Length);
        for (var index = 0; index < count; index++)
        {
            var expectedLine = index < expectedLines.Length ? expectedLines[index] : null;
            var actualLine = index < actualLines.Length ? actualLines[index] : null;
            if (!string.Equals(expectedLine, actualLine, StringComparison.Ordinal))
            {
                return $"第 {index + 1} 行不一致。";
            }
        }
        return "字节内容不同。";
    }

    private static string FindRepositoryRoot()
    {
        // 与API夹具共用正式隔离构建的源码定位规则，不能假定程序集就在仓库树下。
        return FullNetApiFactory.FindRepositoryRoot();
    }
}
