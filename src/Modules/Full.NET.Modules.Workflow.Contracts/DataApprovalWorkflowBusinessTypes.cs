namespace Full.NET.Modules.Workflow.Contracts;

/// <summary>DataApproval 与 Workflow 交互时使用的稳定业务类型机器码。</summary>
public static class DataApprovalWorkflowBusinessTypes
{
    /// <summary>Host 流水号规则变更审批。</summary>
    public const string SerialRuleUpdate = "data_approval.serial_rule.update";

    /// <summary>Host 流水号规则启用审批。</summary>
    public const string SerialRuleEnable = "data_approval.serial_rule.enable";

    /// <summary>Host 流水号规则禁用审批。</summary>
    public const string SerialRuleDisable = "data_approval.serial_rule.disable";
}
