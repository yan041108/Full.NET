namespace Full.NET.Modules.Workflow.Contracts;

/// <summary>由跨模块入口共同执行的工作流实例权限。</summary>
public static class WorkflowInstancePermissions
{
    /// <summary>查询工作流实例与轨迹；仍须校验实例数据访问范围。</summary>
    public const string Read = "workflow.instances.read";
}
