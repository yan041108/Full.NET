using System.Resources;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Settings.Contracts;

namespace Full.NET.Modules.Settings.Resources;

/// <summary>按 Settings 错误码前缀提供 ProblemDetails 的嵌入式翻译资源。</summary>
internal sealed class SettingsErrorResourceSource()
    : ResourceManagerErrorResourceSource(
        SettingsErrorCodes.Prefix,
        new ResourceManager(
            "Full.NET.Modules.Settings.Resources.SettingsErrors",
            typeof(SettingsErrorResourceSource).Assembly));
