using System.Resources;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Tenancy.Resources;

/// <summary>按 Tenancy 错误码前缀为 ProblemDetails 提供嵌入式本地化资源。</summary>
internal sealed class TenancyErrorResourceSource()
    : ResourceManagerErrorResourceSource(
        TenancyErrorCodes.Prefix,
        new ResourceManager(
            "Full.NET.Modules.Tenancy.Resources.TenancyErrors",
            typeof(TenancyErrorResourceSource).Assembly));
