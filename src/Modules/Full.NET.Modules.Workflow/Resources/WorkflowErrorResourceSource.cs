using System.Resources;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Workflow.Resources;

/// <summary>按 Workflow 错误码前缀提供 ProblemDetails 使用的嵌入式翻译资源。</summary>
internal sealed class WorkflowErrorResourceSource()
    : ResourceManagerErrorResourceSource(
        WorkflowErrorCodes.Prefix,
        new ResourceManager(
            "Full.NET.Modules.Workflow.Resources.WorkflowErrors",
            typeof(WorkflowErrorResourceSource).Assembly));
