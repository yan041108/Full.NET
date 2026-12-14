using System.Resources;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Jobs.Contracts;

namespace Full.NET.Modules.Jobs.Resources;

/// <summary>按 Jobs 错误码前缀提供 ProblemDetails 的嵌入式翻译资源。</summary>
internal sealed class JobsErrorResourceSource()
    : ResourceManagerErrorResourceSource(
        JobsErrorCodes.Prefix,
        new ResourceManager(
            "Full.NET.Modules.Jobs.Resources.JobsErrors",
            typeof(JobsErrorResourceSource).Assembly));
