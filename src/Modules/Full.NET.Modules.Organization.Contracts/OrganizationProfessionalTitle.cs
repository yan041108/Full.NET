namespace Full.NET.Modules.Organization.Contracts;

/// <summary>任职编辑与流程条件共用规范职称，禁止控制字符、空白名称和隐式截断。</summary>
public static class OrganizationProfessionalTitle
{
    public static bool IsValid(string? value) =>
        value is { Length: >= 1 and <= 32 } && value == value.Trim() && !value.Any(char.IsControl);
}
