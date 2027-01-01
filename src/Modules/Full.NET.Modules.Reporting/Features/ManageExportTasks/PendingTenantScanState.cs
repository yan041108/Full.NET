using Full.NET.Data.Dapper;

namespace Full.NET.Modules.Reporting.Features.ManageExportTasks;

/// <summary>Worker 跨轮保留候选游标；只影响公平调度，不缓存租户授权或持有任务租约。</summary>
internal sealed class PendingTenantScanState
{
    private readonly object _gate = new();
    private Guid? _afterTenantId;
    private DistributedQueuePosition? _position;

    internal (Guid? TenantId, DistributedQueuePosition? Position) Read()
    {
        lock (_gate) return (_afterTenantId, _position);
    }

    internal void Advance(Guid? tenantId, DistributedQueuePosition? position = null)
    {
        lock (_gate)
        {
            _afterTenantId = tenantId;
            _position = position;
        }
    }
}
