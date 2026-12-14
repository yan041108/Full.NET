using System.Text.Json.Serialization;

namespace Full.NET.Modules.Document.Contracts;

/// <summary>
/// 主机文档的内容类型稳定枚举；序列化为整型存储，新增值必须追加以保持机器码兼容。
/// </summary>
/// <remarks>机器码顺序不可变更；新增枚举值只能追加到末尾，避免破坏既有持久化与协议兼容。</remarks>
public enum HostDocumentType
{
    /// <summary>未知或未分类的文档类型。</summary>
    Unknown = 0,

    /// <summary>可通过文档预览器直接打开的非媒体文件，如 PDF、Office 文档等。</summary>
    Document = 1,

    /// <summary>图片类文件。</summary>
    Image = 2,

    /// <summary>视频类文件。</summary>
    Video = 3,

    /// <summary>音频类文件。</summary>
    Audio = 4,

    /// <summary>压缩归档文件，如 zip、rar、7z 等。</summary>
    Archive = 5,

    /// <summary>不属于上述已知类别的其他文件。</summary>
    Other = 99,
}

/// <summary>
/// 主机文档生命周期状态稳定枚举；机器码顺序不可变更，新增值只能追加。
/// </summary>
public enum HostDocumentStatus
{
    /// <summary>草稿状态，仅创建者及显式授权用户可见，不参与对外分享与统计。</summary>
    Draft = 0,

    /// <summary>已发布状态，正常参与查询、分享与统计。</summary>
    Published = 1,

    /// <summary>已归档状态，进入只读保留期，不允许修改或新增版本。</summary>
    Archived = 2,
}

/// <summary>
/// 文档-标签关联响应契约，承载标签分配的最小稳定子集。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="TagId">标签标识。</param>
/// <param name="TagName">标签展示名称。</param>
public sealed record HostDocumentTagAssignmentResponse(
    Guid TagId,
    string TagName);

/// <summary>
/// 创建主机文档项的请求契约；<c>JsonUnmappedMemberHandling.Disallow</c> 保证协议字段严格匹配。
/// </summary>
/// <remarks>
/// 契约字段顺序为机器码的一部分；新增可选字段只能追加以避免位置参数漂移。
/// </remarks>
/// <param name="Title">文档标题。</param>
/// <param name="Description">文档可选描述。</param>
/// <param name="DocumentType">文档内容类型枚举。</param>
/// <param name="Status">文档初始状态枚举。</param>
/// <param name="Sort">同分类下的排序值，升序排列。</param>
/// <param name="Thumbnail">缩略图引用地址，可为空。</param>
/// <param name="CategoryId">所属分类标识，可空表示未分类。</param>
/// <param name="TagIds">初始化分配的标签标识集合，可空表示无标签。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[method: JsonConstructor]
public sealed record CreateHostDocumentItemRequest(
    string Title,
    string? Description,
    HostDocumentType DocumentType,
    HostDocumentStatus Status,
    int Sort,
    string? Thumbnail,
    Guid? CategoryId,
    IReadOnlyList<Guid>? TagIds)
{
    /// <summary>
    /// 保留对标扩展前的构造方式，避免新增可选元数据破坏既有 .NET 调用方。
    /// </summary>
    /// <param name="title">文档标题；通过此入口创建的请求默认使用草稿状态。</param>
    /// <param name="description">可省略的文档说明。</param>
    public CreateHostDocumentItemRequest(string title, string? description)
        : this(
            title,
            description,
            HostDocumentType.Unknown,
            HostDocumentStatus.Draft,
            0,
            null,
            null,
            null)
    {
    }
}

/// <summary>完整替换可编辑元数据；缺字段拒绝，显式 null 清空可空字段，状态使用独立命令。</summary>
/// <param name="Title">文档标题，不能为空。</param>
/// <param name="Description">完整描述；显式 null 清空。</param>
/// <param name="CategoryId">完整分类绑定；显式 null 清空。</param>
/// <param name="Thumbnail">完整缩略图引用；显式 null 清空。</param>
/// <param name="Sort">完整排序值。</param>
/// <param name="TagIds">完整标签集合；空集合清空，不接受 null。</param>
/// <param name="Version">当前文档的乐观并发版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[method: JsonConstructor]
public sealed record UpdateHostDocumentItemRequest(
    [property: JsonRequired] string Title,
    [property: JsonRequired] string? Description,
    [property: JsonRequired] Guid? CategoryId,
    [property: JsonRequired] string? Thumbnail,
    [property: JsonRequired] int Sort,
    [property: JsonRequired] IReadOnlyList<Guid> TagIds,
    [property: JsonRequired] long Version);

/// <summary>显式生命周期命令；状态由 Endpoint 决定，不能从元数据更新绕过。</summary>
/// <param name="Version">当前文档的乐观并发版本，防止陈旧状态转换。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeHostDocumentStatusRequest([property: JsonRequired] long Version);

/// <summary>
/// 为主机文档追加一个新版本的请求契约；版本号由服务端单调递增。
/// </summary>
/// <remarks>
/// 契约字段顺序为机器码的一部分；新增可选字段只能追加。
/// </remarks>
/// <param name="FileId">Files 模块中已完成上传并就绪的文件标识。</param>
/// <param name="ChangeDescription">本次版本变更的可读说明，可为空。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[method: JsonConstructor]
public sealed record AddHostDocumentVersionRequest(
    Guid FileId,
    string? ChangeDescription)
{
    /// <summary>调用者提供的随机请求标识，重试必须复用。</summary>
    [JsonRequired]
    public Guid RequestKey { get; init; }
    /// <summary>
    /// 保留原版本上传构造方式，变更说明缺省为空。
    /// </summary>
    public AddHostDocumentVersionRequest(Guid fileId)
        : this(fileId, null)
    {
    }
}

/// <summary>
/// 软删除主机文档项的请求契约，使用乐观并发 Version 守卫，避免并发删除冲突。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Version">乐观并发版本号，必须等于当前行版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeleteHostDocumentItemRequest(long Version);

/// <summary>
/// 从回收站恢复主机文档项的请求契约，使用乐观并发 Version 守卫。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Version">乐观并发版本号，必须等于当前行版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RestoreHostDocumentItemRequest(long Version);

/// <summary>
/// 将文档当前版本指针回滚到既有历史版本的请求契约，使用乐观并发 Version 守卫。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Version">文档项乐观并发版本号，必须等于当前行版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RollbackHostDocumentVersionRequest(long Version);

/// <summary>
/// 主机文档单个版本的响应契约，用于版本列表与当前版本引用。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Id">版本行标识。</param>
/// <param name="VersionNumber">文档内的单调递增版本号，从 1 开始。</param>
/// <param name="FileId">Files 模块中关联的就绪文件标识。</param>
/// <param name="ContentHash">文件内容摘要，供下游校验一致性，可空表示未计算。</param>
/// <param name="SizeBytes">文件字节数。</param>
/// <param name="ChangeDescription">版本变更说明，可为空。</param>
/// <param name="CreatedAtUtc">版本创建时间（UTC）。</param>
/// <param name="UploadedByUserId">上传该版本的用户标识。</param>
public sealed record HostDocumentVersionResponse(
    Guid Id,
    int VersionNumber,
    Guid FileId,
    string? ContentHash,
    long SizeBytes,
    string? ChangeDescription,
    DateTimeOffset CreatedAtUtc,
    Guid UploadedByUserId);

/// <summary>
/// 主机文档项完整响应契约，用于列表与详情；字段顺序为线格式稳定的一部分。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Id">文档标识。</param>
/// <param name="DocumentNo">稳定可读文档编号，用于对外引用。</param>
/// <param name="Title">文档标题。</param>
/// <param name="Description">文档描述，可空。</param>
/// <param name="CategoryId">所属分类标识，可空表示未分类。</param>
/// <param name="CategoryName">所属分类展示名称，冗余投影以避免二次查询。</param>
/// <param name="CategoryColor">分类颜色，冗余投影。</param>
/// <param name="DocumentType">文档内容类型枚举。</param>
/// <param name="SizeKb">当前版本文件大小（KB，取整）。</param>
/// <param name="Thumbnail">缩略图地址，可空。</param>
/// <param name="Status">文档生命周期状态枚举。</param>
/// <param name="AccessCount">访问次数累计。</param>
/// <param name="Sort">同分类下的排序值，升序排列。</param>
/// <param name="LastAccessTime">最后访问时间，可空。</param>
/// <param name="CurrentVersion">当前生效版本的详情投影，可空表示无有效版本。</param>
/// <param name="Tags">已分配的标签集合。</param>
/// <param name="CreatedAtUtc">创建时间（UTC）。</param>
/// <param name="CreatedByUserId">创建者用户标识。</param>
/// <param name="UpdatedAtUtc">最后更新时间（UTC），可空。</param>
/// <param name="UpdatedByUserId">最后更新者用户标识，可空。</param>
/// <param name="DeletedAtUtc">软删除时间（UTC），可空表示未删除。</param>
/// <param name="DeletedByUserId">删除执行者用户标识，可空。</param>
/// <param name="Version">乐观并发版本号，用于后续更新、删除请求。</param>
public sealed record HostDocumentItemResponse(
    Guid Id,
    string DocumentNo,
    string Title,
    string? Description,
    Guid? CategoryId,
    string? CategoryName,
    string? CategoryColor,
    HostDocumentType DocumentType,
    long SizeKb,
    string? Thumbnail,
    HostDocumentStatus Status,
    int AccessCount,
    int Sort,
    DateTimeOffset? LastAccessTime,
    HostDocumentVersionResponse? CurrentVersion,
    IReadOnlyList<HostDocumentTagAssignmentResponse> Tags,
    DateTimeOffset CreatedAtUtc,
    Guid CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    Guid? UpdatedByUserId,
    DateTimeOffset? DeletedAtUtc,
    Guid? DeletedByUserId,
    long Version)
{
    /// <summary>显式 host 或 restricted；restricted 空授权集合仍然拒绝内容访问。</summary>
    public string VisibilityMode { get; init; } = "host";
    /// <summary>当前版本的安全 MIME 快照，供能力入口判断；无版本时为空。</summary>
    public string? MimeType { get; init; }
    /// <summary>本次版本操作实际对应的版本标识；幂等重放时不一定等于响应中的当前版本，普通查询时为空。</summary>
    public Guid? AppliedVersionId { get; init; }
}

/// <summary>
/// 设置主机文档精确权限的请求契约；提交集合为整体覆盖，按用户幂等替换。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="DocumentId">目标文档标识。</param>
/// <param name="Permissions">完整授权集合；restricted 空集合拒绝所有内容访问。</param>
/// <param name="VisibilityMode">显式 host 或 restricted，不由授权条目数量推断。</param>
/// <param name="Version">当前文档的乐观并发版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetHostDocumentPermissionsRequest(
    Guid DocumentId,
    IReadOnlyList<HostDocumentPermissionEntry> Permissions,
    string VisibilityMode,
    long Version);

/// <summary>全局治理所需的最小文档上下文，不包含文件或正文信息。</summary>
/// <param name="DocumentId">目标文档标识。</param>
/// <param name="Title">治理定位所需的标题。</param>
/// <param name="DocumentNo">稳定文档编号。</param>
/// <param name="VisibilityMode">当前显式可见模式。</param>
/// <param name="Version">提交治理更新需要的并发版本。</param>
public sealed record HostDocumentPermissionContext(Guid DocumentId, string Title, string DocumentNo, string VisibilityMode, long Version);
/// <summary>同一事务读取的文档授权快照；空授权集合仍携带可用于保存的修订号。</summary>
/// <param name="DocumentId">活动 Host 文档标识。</param>
/// <param name="Version">文档修订号；文档内容或授权变更都会使旧快照失效。</param>
/// <param name="Permissions">该修订下的完整显式授权集合。</param>
/// <param name="VisibilityMode">与权限及修订同事务读取的公开或受限可见模式。</param>
public sealed record HostDocumentPermissionSnapshotResponse(
    Guid DocumentId,
    long Version,
    IReadOnlyList<HostDocumentPermissionResponse> Permissions,
    string VisibilityMode);

/// <summary>
/// 文档权限条目，显式组合单个用户的独立操作。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="UserId">被授权用户标识。</param>
/// <param name="Actions">read/write/delete/share 动作集合；写、删、分享隐含 read，不包含治理权限。</param>
public sealed record HostDocumentPermissionEntry(
    Guid UserId,
    IReadOnlyList<string> Actions);

/// <summary>
/// 文档权限响应契约，用于回显已保存的授权条目。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Id">权限行标识。</param>
/// <param name="DocumentId">所属文档标识。</param>
/// <param name="UserId">被授权用户标识。</param>
/// <param name="Actions">规范化动作集合，含隐式 read。</param>
/// <param name="CreatedAtUtc">授权创建时间（UTC）。</param>
public sealed record HostDocumentPermissionResponse(
    Guid Id,
    Guid DocumentId,
    Guid UserId,
    IReadOnlyList<string> Actions,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// 创建主机文档匿名分享的请求契约；通过分享码对外暴露，不依赖登录态。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="DocumentId">目标文档标识。</param>
/// <param name="ValidDays">分享有效天数，从创建时刻起计算。</param>
/// <param name="Password">可选访问口令；传入后匿名访问必须提交匹配口令。</param>
/// <param name="MaxAccessCount">可选最大访问次数；到达后分享自动失效，null 表示不限制。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateHostDocumentShareRequest(
    Guid DocumentId,
    int ValidDays,
    string? Password = null,
    int? MaxAccessCount = null)
{
    /// <summary>创建意图标识，同一操作者针对同一文档重试须复用原值。</summary>
    public required Guid RequestKey { get; init; }
}

/// <summary>Host 文档分享批量创建的有界上限。</summary>
public static class HostDocumentShareBatchLimits
{
    /// <summary>单次批量创建分享允许的最大文档数。</summary>
    public const int MaxDocumentCount = 50;
}

/// <summary>批量创建主机文档分享的请求契约；各文档共用同一有效期、口令与访问上限策略。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="DocumentIds">目标文档标识集合；顺序决定结果回显顺序。</param>
/// <param name="ValidDays">分享有效天数，从创建时刻起计算。</param>
/// <param name="Password">可选访问口令；传入后匿名访问必须提交匹配口令。</param>
/// <param name="MaxAccessCount">可选最大访问次数；到达后分享自动失效，null 表示不限制。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BatchCreateHostDocumentSharesRequest(
    IReadOnlyList<Guid> DocumentIds,
    int ValidDays,
    string? Password = null,
    int? MaxAccessCount = null)
{
    /// <summary>创建意图标识，同一操作者针对同一文档重试须复用原值。</summary>
    public required Guid RequestKey { get; init; }
}

/// <summary>批量创建分享的单条结果。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="DocumentId">本条结果对应的文档标识。</param>
/// <param name="Succeeded">本条是否创建成功。</param>
/// <param name="Share">成功时返回创建的分享投影；失败时为 null。</param>
/// <param name="ErrorCode">失败时返回稳定错误码；成功时为 null。</param>
/// <param name="Message">失败时的可读说明；成功时为 null。</param>
public sealed record BatchCreateHostDocumentShareItem(
    Guid DocumentId,
    bool Succeeded,
    HostDocumentShareResponse? Share,
    string? ErrorCode,
    string? Message);

/// <summary>批量创建分享汇总响应。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="SucceededCount">实际创建成功的分享数。</param>
/// <param name="Results">逐条结果；顺序与请求集合一致。</param>
public sealed record BatchCreateHostDocumentSharesResponse(
    int SucceededCount,
    IReadOnlyList<BatchCreateHostDocumentShareItem> Results);

/// <summary>
/// 启用或停用文档匿名分享的请求契约，使用乐观并发 Version 守卫。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="IsEnabled">true 表示启用分享入口，false 表示停用。</param>
/// <param name="Version">乐观并发版本号，必须等于当前行版本。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateHostDocumentShareStatusRequest(
    bool IsEnabled,
    long Version);

/// <summary>
/// 主机文档匿名分享响应契约；字段顺序为稳定机器码的一部分。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Id">分享行标识。</param>
/// <param name="DocumentId">所属文档标识。</param>
/// <param name="ShareCode">对外使用的稳定分享码，URL 安全。</param>
/// <param name="CreatedAtUtc">分享创建时间（UTC）。</param>
/// <param name="ExpireTime">分享到期时间（UTC），由 ValidDays 推算。</param>
/// <param name="Password">始终传 null 的兼容占位，查询响应永不回显口令；实际是否存在口令由 HasPassword 指示。</param>
/// <param name="MaxAccessCount">最大访问次数限制，null 表示不限制。</param>
/// <param name="AccessCount">当前累计访问次数。</param>
/// <param name="IsEnabled">分享是否处于启用状态。</param>
/// <param name="Version">乐观并发版本号，用于后续状态变更请求。</param>
/// <param name="HasPassword">是否设置了访问口令；Password 恒为 null 时由该字段传递口令状态。</param>
[method: JsonConstructor]
public sealed record HostDocumentShareResponse(
    Guid Id,
    Guid DocumentId,
    string ShareCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpireTime,
    [property: JsonIgnore] string? Password,
    int? MaxAccessCount,
    int AccessCount,
    bool IsEnabled,
    long Version,
    bool HasPassword)
{
    /// <summary>
    /// 使用旧签名构造分享响应；默认已启用、无口令、不限次、访问计数为 0、并发版本为 1。
    /// </summary>
    /// <param name="id">分享标识。</param>
    /// <param name="documentId">被分享的文档标识。</param>
    /// <param name="shareCode">对外使用的分享码。</param>
    /// <param name="createdAtUtc">分享创建的 UTC 时间。</param>
    /// <param name="expireTime">分享失效时刻。</param>
    [Obsolete("保留用于源码兼容；建议使用带完整字段的构造函数")]
    public HostDocumentShareResponse(
        Guid id,
        Guid documentId,
        string shareCode,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expireTime)
        : this(
            id,
            documentId,
            shareCode,
            createdAtUtc,
            expireTime,
            null,
            null,
            0,
            true,
            1L,
            HasPassword: false)
    {
    }

    /// <summary>
    /// 兼容调用方：使用位置参数传入 Password 的旧签名。
    /// Password 仅用于推导 HasPassword（非空则为 true），属性本身立即被置空，
    /// 保证 [JsonIgnore] 的 Password 永远不带值对外。
    /// </summary>
    /// <param name="id">分享标识。</param>
    /// <param name="documentId">被分享的文档标识。</param>
    /// <param name="shareCode">对外使用的分享码。</param>
    /// <param name="createdAtUtc">分享创建的 UTC 时间。</param>
    /// <param name="expireTime">分享失效时刻。</param>
    /// <param name="Password">只用于推导是否设有口令，响应不保留该值。</param>
    /// <param name="MaxAccessCount">允许的访问次数上限；为空表示不限次。</param>
    /// <param name="AccessCount">已累计的访问次数。</param>
    /// <param name="IsEnabled">分享是否已启用。</param>
    /// <param name="Version">用于后续状态更新的并发版本。</param>
    public HostDocumentShareResponse(
        Guid id,
        Guid documentId,
        string shareCode,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expireTime,
        string? Password,
        int? MaxAccessCount,
        int AccessCount,
        bool IsEnabled,
        long Version)
        : this(
            id,
            documentId,
            shareCode,
            createdAtUtc,
            expireTime,
            Password: null,
            MaxAccessCount,
            AccessCount,
            IsEnabled,
            Version,
            HasPassword: !string.IsNullOrEmpty(Password))
    {
    }
}

/// <summary>匿名分享访问请求：通过 POST 提交口令，规避 GET 产生副作用与缓存泄漏。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Password">访问口令；与分享创建时设置的口令匹配才允许访问，null 表示无口令。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AccessHostDocumentShareRequest(
    string? Password = null)
{
    /// <summary>内容用途，仅允许 download 或 preview；省略时为 download。</summary>
    public string? AccessTypeKey { get; init; }
    /// <summary>一次打开或内容操作的随机幂等键；重试与 Range 保持相同。</summary>
    public Guid RequestKey { get; init; }
    /// <summary>短期分享会话凭据，用于固定版本的内容与预览；所有入口均重查权威修订。</summary>
    public string? PreviewGrant { get; init; }
}

/// <summary>匿名分享访问响应：仅回传文档定位、标题元数据与实际下载/展示入口，不含口令相关字段。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="ShareId">分享行标识。</param>
/// <param name="DocumentId">所属文档标识。</param>
/// <param name="ShareCode">对外使用的稳定分享码，URL 安全。</param>
/// <param name="Title">文档标题，用于展示。</param>
/// <param name="FileName">当前版本文件名，可空表示无有效版本。</param>
/// <param name="MimeType">文件 MIME 类型，可空表示未识别。</param>
/// <param name="FileSizeBytes">当前版本文件字节数。</param>
/// <param name="HasPassword">是否设置了访问口令；true 时代码访问必须提交口令。</param>
/// <param name="AccessCountRemaining">剩余访问次数，最低为 0；不限次时为 <see cref="int.MaxValue"/>。</param>
public sealed record HostDocumentShareAccessResponse(
    Guid ShareId,
    Guid DocumentId,
    string ShareCode,
    string Title,
    string? FileName,
    string? MimeType,
    long FileSizeBytes,
    bool HasPassword,
    int AccessCountRemaining)
{
    /// <summary>已原子消费一次访问后的短期任务创建凭据。</summary>
    public string? PreviewGrant { get; init; }
}

/// <summary>
/// 文档统计汇总响应契约，提供总量级别的聚合指标。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="TotalItems">当前可读的未删除 Published 文档数，含无版本者。</param>
/// <param name="TotalVersions">当前统计范围内的全部版本记录数。</param>
/// <param name="TotalSizeKb">当前统计范围的当前版本合计大小（KB，取整）。</param>
/// <param name="TotalSizeInfo">可读大小描述，如 "12.4 GB"。</param>
public sealed record HostDocumentStatisticsSummaryResponse(
    long TotalItems,
    long TotalVersions,
    long TotalSizeKb,
    string TotalSizeInfo)
{
    /// <summary>当前可读发布文档的当前版本字节合计，先累计后换算。</summary>
    public long TotalSizeBytes { get; init; }
    /// <summary>同一范围内非当前版本的字节合计，与当前大小分开展示。</summary>
    public long HistorySizeBytes { get; init; }
}

/// <summary>
/// 按文件扩展名分组的文档统计条目。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Extension">标准化文件扩展名（含前导点），null 表示未识别类型。</param>
/// <param name="Count">该扩展名对应的文档数量。</param>
/// <param name="TotalSizeKb">该扩展名下文档合计大小（KB，取整）。</param>
public sealed record HostDocumentStatisticsTypeItem(
    string? Extension,
    long Count,
    long TotalSizeKb)
{
    /// <summary>该类型当前版本的字节合计。</summary>
    public long TotalSizeBytes { get; init; }
}

/// <summary>
/// 按分类分组的文档统计条目。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="CategoryId">分类标识，null 表示未分类桶。</param>
/// <param name="CategoryName">分类展示名称，用于界面直接渲染。</param>
/// <param name="Count">该分类下的文档数量。</param>
public sealed record HostDocumentStatisticsCategoryItem(
    Guid? CategoryId,
    string? CategoryName,
    long Count);

/// <summary>Host 文档历史版本自动保留策略快照（有效值：数据库覆盖优先于 appsettings）。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="MinimumRetainedVersionsPerItem">每个文档至少保留的历史版本数。</param>
/// <param name="MaximumRetainedHistoryVersions">全模块保留的历史版本总数上限。</param>
/// <param name="PollSeconds">清理 Worker 轮询周期（秒）。</param>
/// <param name="BatchSize">单次清理批大小，控制单次事务影响。</param>
public sealed record HostDocumentVersionRetentionSettingsResponse(
    int MinimumRetainedVersionsPerItem,
    int MaximumRetainedHistoryVersions,
    int PollSeconds,
    int BatchSize)
{
    /// <summary>数据库修订号；0 表示尚无数据库覆盖，使用配置默认值。</summary>
    [JsonRequired]
    public long Version { get; init; }
}

/// <summary>更新 Host 版本保留策略的请求契约；持久化后通过 Options 合并立即生效。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="MinimumRetainedVersionsPerItem">每个文档至少保留的历史版本数。</param>
/// <param name="MaximumRetainedHistoryVersions">全模块保留的历史版本总数上限。</param>
/// <param name="PollSeconds">清理 Worker 轮询周期（秒）。</param>
/// <param name="BatchSize">单次清理批大小，控制单次事务影响。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateHostDocumentVersionRetentionRequest(
    int MinimumRetainedVersionsPerItem,
    int MaximumRetainedHistoryVersions,
    int PollSeconds,
    int BatchSize)
{
    /// <summary>读取时取得的修订号；省略或 0 仅允许首次初始化，陈旧修订返回冲突。</summary>
    public long Version { get; init; }
}

/// <summary>
/// 主机文档完整统计响应契约，用于后台统计看板。
/// </summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Summary">总量级汇总。</param>
/// <param name="ByType">按扩展名分组的统计集合。</param>
/// <param name="ByCategory">按分类分组的统计集合。</param>
/// <param name="ShareCount">当前有效的匿名分享总数。</param>
/// <param name="TodayAccessCount">今日访问次数（自然日，UTC 分区）。</param>
/// <param name="TodayDownloadCount">今日成功打开源流的逻辑下载请求数（UTC），不代表传输完成。</param>
/// <param name="TodayCreatedCount">今日新创建文档数（自然日，UTC 分区）。</param>
/// <param name="RecycleBinCount">当前回收站中未清理的软删除文档数。</param>
public sealed record HostDocumentStatisticsResponse(
    HostDocumentStatisticsSummaryResponse Summary,
    IReadOnlyList<HostDocumentStatisticsTypeItem> ByType,
    IReadOnlyList<HostDocumentStatisticsCategoryItem> ByCategory,
    long ShareCount,
    long TodayAccessCount,
    long TodayDownloadCount,
    long TodayCreatedCount,
    long RecycleBinCount)
{
    /// <summary>UTC 当日成功打开预览内容的逻辑请求数，不含轮询和同键重试。</summary>
    public long TodayPreviewCount { get; init; }
    /// <summary>UTC 当日成功创建分享访问会话数，不含同键重试。</summary>
    public long TodayShareAccessCount { get; init; }
}
