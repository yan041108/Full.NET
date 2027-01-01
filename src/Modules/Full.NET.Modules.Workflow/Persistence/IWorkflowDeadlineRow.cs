namespace Full.NET.Modules.Workflow.Persistence;

/// <summary>到期扫描按数据库中的时间和步骤标识排序，同一时刻的记录由标识打破平局。</summary>
internal interface IWorkflowDeadlineRow
{
    Guid Id { get; }
    DateTimeOffset DueAtUtc { get; }
}
