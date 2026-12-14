using System.Resources;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Document.Contracts;

namespace Full.NET.Modules.Document.Resources;

/// <summary>按 Document 错误码前缀提供 ProblemDetails 的嵌入式翻译资源。</summary>
internal sealed class DocumentErrorResourceSource()
    : ResourceManagerErrorResourceSource(
        DocumentErrorCodes.Prefix,
        new ResourceManager(
            "Full.NET.Modules.Document.Resources.DocumentErrors",
            typeof(DocumentErrorResourceSource).Assembly));
