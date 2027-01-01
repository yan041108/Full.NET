namespace Full.NET.Modules.Organization.Contracts;

/// <summary>任职和流程共用的标签名称。名称按原文精确匹配，不使用模糊查询和隐式大小写转换。</summary>
public static class OrganizationPersonnelTag
{
    public static bool IsValid(string? name) =>
        name is { Length: >= 1 and <= 32 } && name.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or >= '一' and <= '\u9fff');

    /// <summary>单个任职最多八个不同标签。空数组用于主动清除，省略时沿用既有关系。</summary>
    public static bool IsValidSet(string[]? tags) => tags is null ||
        tags.Length <= 8 && tags.All(IsValid) && tags.Distinct(StringComparer.Ordinal).Count() == tags.Length;
}
