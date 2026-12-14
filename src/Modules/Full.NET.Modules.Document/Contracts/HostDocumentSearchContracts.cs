namespace Full.NET.Modules.Document.Contracts;

/// <summary>搜索仅返回已授权对象的最小展示身份，不包含正文与文件下载地址。</summary>
/// <param name="Id">命中的文档标识；后续打开文档须重新通过访问校验。</param>
/// <param name="Title">供搜索结果展示的标题。</param>
/// <param name="Number">供展示的文档编号；无编号时为空。</param>
public sealed record HostDocumentSearchHit(Guid Id, string Title, string? Number);

/// <summary>近期搜索按来源分页；上限截断与没有后续结果分别表达。</summary>
/// <param name="Items">本页已授权的命中项；未命中时为空集合。</param>
/// <param name="Page">当前页码，从 1 开始。</param>
/// <param name="HasMore">是否还有可请求的下一页。</param>
/// <param name="IsTruncated">是否已达到分页上限但还有匹配项；此时不能继续翻页。</param>
/// <param name="WindowDays">服务端限制的搜索时间窗口，单位为天。</param>
public sealed record HostDocumentSearchPage(IReadOnlyList<HostDocumentSearchHit> Items, int Page, bool HasMore, bool IsTruncated, int WindowDays);
