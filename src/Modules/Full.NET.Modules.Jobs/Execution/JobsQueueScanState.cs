namespace Full.NET.Modules.Jobs.Execution;

/// <summary>单个后台轮询循环持有的续扫位置，只在领取或派发事务提交后推进。</summary>
internal sealed class JobsQueueScanState
{
    internal JobsQueuePosition? Position { get; set; }

    // 锁竞争时多读一批候选，使单条占用记录不阻塞同一轮中的其他任务。
    internal static int CandidateLimit(int batchSize) => (int)Math.Clamp((long)batchSize * 2, 16, 256);
}

/// <summary>当前位置用时间和主键共同排序，启动调度的时间键允许为空。</summary>
internal sealed record JobsQueuePosition(Guid Id, DateTimeOffset? Time);
