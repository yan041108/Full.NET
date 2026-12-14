using System.Text.Json;
using System.Text.Json.Serialization;
using Full.NET.Modules.Settings.Contracts;
using ZiggyCreatures.Caching.Fusion.Internals.Distributed;

namespace Full.NET.Modules.Settings.Serialization;

/// <summary>为网格偏好的 FusionCache L2 包装生成静态元数据，保持 SDK 默认格式，不采用 HTTP Web 命名。</summary>
/// <remarks>诊断策略由权威轮询维护进程快照，不纳入通用 L2 缓存载荷。</remarks>
[JsonSourceGenerationOptions(JsonSerializerDefaults.General)]
[JsonSerializable(typeof(FusionCacheDistributedEntry<GridPreferenceResponse>))]
internal partial class SettingsCacheJsonSerializerContext : JsonSerializerContext;
