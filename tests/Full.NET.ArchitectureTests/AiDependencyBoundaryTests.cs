using System.Xml.Linq;

namespace Full.NET.ArchitectureTests;

/// <summary>将新 AI 目录纳入依赖门禁，防止通过新目录绕开业务模块边界。</summary>
[TestClass]
public sealed class AiDependencyBoundaryTests
{
    [TestMethod]
    public void Docx_runtime_consumers_stay_inside_ai_and_keep_parser_external()
    {
        foreach (var source in Directory.GetFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin")))
        {
            var text = File.ReadAllText(source);
            if (!text.Contains("AiKnowledgeDocx", StringComparison.Ordinal) && !text.Contains("AiKnowledgeIndexDocument", StringComparison.Ordinal)) continue;
            Assert.IsTrue(source.Contains(Path.Combine("Modules", "Full.NET.Modules.Ai") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || source.Contains(Path.Combine("Modules", "Full.NET.Modules.Ai.Contracts") + Path.DirectorySeparatorChar, StringComparison.Ordinal), source);
            Assert.DoesNotContain("ISqlExecutor", text, StringComparison.Ordinal, source);
            Assert.DoesNotContain("Process.Start", text, StringComparison.Ordinal, source);
            Assert.DoesNotContain("Full.NET.Ai.DocxParser", text, StringComparison.Ordinal, source);
        }
    }

    [TestMethod]
    public void Docx_parser_stays_in_an_independent_bcl_only_process()
    {
        var path = Path.Combine(Root(), "src", "Tools", "Full.NET.Ai.DocxParser", "Full.NET.Ai.DocxParser.csproj");
        var project = XDocument.Load(path);
        Assert.IsFalse(project.Descendants("ProjectReference").Any());
        Assert.IsFalse(project.Descendants("FrameworkReference").Any());
        Assert.IsFalse(project.Descendants("PackageReference").Any());
        Assert.AreEqual("true", project.Descendants("IsAotCompatible").Single().Value);
        foreach (var source in Directory.GetFiles(Path.Combine(Root(), "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin") && p != path))
        {
            var other = XDocument.Load(source);
            Assert.IsFalse(other.Descendants("ProjectReference").Any(p =>
                Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, p.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar))) == path), source);
        }
    }

    [TestMethod]
    public void Pdf_parser_has_an_independent_dependency_boundary()
    {
        var path = Path.Combine(Root(), "src", "Tools", "Full.NET.Ai.PdfParser", "Full.NET.Ai.PdfParser.csproj");
        Assert.IsTrue(File.Exists(path), "不可信 PDF 不能在模块或宿主中直接运行解析库。");
        var project = XDocument.Load(path);
        Assert.IsFalse(project.Descendants("ProjectReference").Any());
        Assert.IsFalse(project.Descendants("FrameworkReference").Any());
        CollectionAssert.AreEqual(new[] { "PdfPig" }, project.Descendants("PackageReference").Select(p => p.Attribute("Include")!.Value).ToArray());
        var version = XDocument.Load(Path.Combine(Root(), "Directory.Packages.props")).Descendants("PackageVersion").Single(p => p.Attribute("Include")?.Value == "PdfPig");
        Assert.AreEqual("0.1.16", version.Attribute("Version")!.Value);
        foreach (var source in Directory.GetFiles(Path.Combine(Root(), "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin") && p != path))
        {
            var other = XDocument.Load(source);
            Assert.IsFalse(other.Descendants("PackageReference").Any(p => p.Attribute("Include")?.Value == "PdfPig"), source);
            Assert.IsFalse(other.Descendants("ProjectReference").Any(p =>
                Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, p.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar))) == path), source);
        }
    }

    private static readonly HashSet<string> McpServiceTokenDecryptionAllowlist = new(StringComparer.Ordinal)
    {
        "src/Modules/Full.NET.Modules.Ai/Mcp/AiMcpRemoteTokenProtector.cs",
        "src/Modules/Full.NET.Modules.Ai/Mcp/AiMcpRemoteToolCatalog.cs",
        "src/Modules/Full.NET.Modules.Ai/Features/ManageMcpRemoteConnections/AiMcpRemoteConnectionManagementService.cs",
    };
    [TestMethod]
    public void Agent_framework_sdk_stays_inside_the_replaceable_adapter()
    {
        var package = XDocument.Load(Path.Combine(Root(), "Directory.Packages.props"))
            .Descendants("PackageVersion").Single(item => item.Attribute("Include")?.Value == "Microsoft.Agents.AI");
        Assert.AreEqual(Full.NET.Agents.Runtime.AgentFrameworkRuntime.FrameworkVersion, package.Attribute("Version")!.Value,
            "持久化会话版本必须随实际 SDK 一起演进。");
        var directory = Path.Combine(Root(), "src", "AI", "Full.NET.Agents");
        foreach (var source in Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin" or "Framework")))
        {
            Assert.DoesNotContain("Microsoft.Agents.AI", File.ReadAllText(source), StringComparison.Ordinal, source);
        }
    }

    [TestMethod]
    public void Chat_execution_does_not_depend_on_http_transport()
    {
        var source = File.ReadAllText(Path.Combine(Root(), "src", "Modules", "Full.NET.Modules.Ai",
            "Features", "ManageChatSessions", "AiChatStreamService.cs"));
        Assert.DoesNotContain("HttpContext", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Microsoft.AspNetCore.Http", source, StringComparison.Ordinal);
        Assert.DoesNotContain("AiChatSseWriter", source, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Ai_business_module_has_no_credential_decryption_or_provider_http_paths()
    {
        var sources = Directory.GetFiles(Path.Combine(Root(), "src", "Modules", "Full.NET.Modules.Ai"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"));
        foreach (var source in sources)
        {
            var relativePath = Path.GetRelativePath(Root(), source).Replace('\\', '/');
            var text = File.ReadAllText(source);
            const string reviewCursorPath = "src/Modules/Full.NET.Modules.Ai/Domain/AiKnowledgeAnswerFeedbackReviewCursor.cs";
            const string evaluationTokenPath = "src/Modules/Full.NET.Modules.Ai/Domain/AiFeedbackEvaluationToken.cs";
            const string knowledgeEvaluationTokenPath = "src/Modules/Full.NET.Modules.Ai/Domain/AiKnowledgeEvaluationCandidateToken.cs";
            if (relativePath == reviewCursorPath)
            {
                // 仅允许专用不透明扫描位置，不允许复用模型或服务令牌的解密用途。
                Assert.Contains("CreateProtector(\"Full.NET.Ai.KnowledgeAnswerFeedback.ReviewCursor.v1\")", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ApiKey", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ServiceToken", text, StringComparison.Ordinal);
            }
            else if (relativePath == evaluationTokenPath)
            {
                // 候选凭据只承载人工脱敏样例与原登录绑定，固定用途不能复用为提供程序密钥或服务令牌。
                Assert.Contains("CreateProtector(\"Full.NET.Ai.FeedbackEvaluation.Candidate.v1\")", text, StringComparison.Ordinal);
                Assert.Contains("AiJsonSerializerContext.Default.AiFeedbackEvaluationEnvelope", text, StringComparison.Ordinal);
                Assert.Contains("envelope.ActorUserId == actor && envelope.TenantId == tenant", text, StringComparison.Ordinal);
                Assert.Contains("envelope.SessionId == session", text, StringComparison.Ordinal);
                Assert.Contains("clock.UtcNow.AddMinutes(15)", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ApiKey", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ServiceToken", text, StringComparison.Ordinal);
            }
            else if (relativePath == knowledgeEvaluationTokenPath)
            {
                // 评估集候选只承载已核证来源与原登录绑定，固定用途不能复用为提供程序密钥或服务令牌。
                Assert.Contains("CreateProtector(\"Full.NET.Ai.KnowledgeEvaluation.Persistence.v1\")", text, StringComparison.Ordinal);
                Assert.Contains("AiKnowledgeEvaluationJsonContext.Default.AiKnowledgeEvaluationCandidateEnvelope", text, StringComparison.Ordinal);
                Assert.Contains("value.ActorUserId == actor && value.TenantId == tenant", text, StringComparison.Ordinal);
                Assert.Contains("value.SessionId == session && value.KnowledgeBaseId == knowledge", text, StringComparison.Ordinal);
                Assert.Contains("clock.UtcNow.AddMinutes(15)", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ApiKey", text, StringComparison.Ordinal);
                Assert.DoesNotContain("ServiceToken", text, StringComparison.Ordinal);
            }
            else if (!McpServiceTokenDecryptionAllowlist.Contains(relativePath))
            {
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(text, @"\.Unprotect\s*\("), source);
            }
            Assert.DoesNotContain("/api/tags", text, StringComparison.Ordinal, source);
            Assert.DoesNotContain("/chat/completions", text, StringComparison.Ordinal, source);
        }
    }

    [TestMethod]
    public void Ai_projects_do_not_reference_business_modules()
    {
        var projects = Directory.GetFiles(Path.Combine(Root(), "src", "AI"), "*.csproj", SearchOption.AllDirectories);
        Assert.IsTrue(projects.Length >= 4);
        foreach (var project in projects)
        {
            var references = XDocument.Load(project).Descendants("ProjectReference")
                .Select(item => item.Attribute("Include")!.Value);
            Assert.IsFalse(references.Any(value =>
                value.Contains("Full.NET.Modules.", StringComparison.Ordinal)
                && !value.Contains(".Contracts", StringComparison.Ordinal)), project);
        }
    }

    [TestMethod]
    public void Ai_business_module_does_not_reference_provider_assemblies()
    {
        var dependencies = typeof(Full.NET.Modules.Ai.AiModule).Assembly.GetReferencedAssemblies();
        Assert.IsFalse(dependencies.Any(item => item.Name!.StartsWith("Full.NET.AI.Providers.", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Ai_abstractions_do_not_depend_on_web_or_provider_implementations()
    {
        var project = XDocument.Load(Path.Combine(Root(), "src", "AI", "Full.NET.AI.Abstractions", "Full.NET.AI.Abstractions.csproj"));
        Assert.IsFalse(project.Descendants("FrameworkReference").Any());
        Assert.IsFalse(project.Descendants("ProjectReference").Any());
        var packages = project.Descendants("PackageReference").Select(item => item.Attribute("Include")!.Value).ToArray();
        CollectionAssert.AreEqual(new[] { "Microsoft.Extensions.AI.Abstractions" }, packages);
    }

    private static string Root()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Full.NET.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("未找到仓库根目录。");
    }
}
