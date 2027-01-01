using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Jobs.Persistence;

/// <summary>全局控制和手动触发回执均只允许 Host 访问。</summary>
internal static class JobControlSql
{
    private const string Read = "SELECT DispatchMode, Version FROM fn_jobs_control";
    internal static readonly SqlStatement Current = new("jobs.read_control", Read + " WHERE ControlKey = 1", SqlDataScope.HostOnly);
    internal static readonly SqlStatement LockSqlServer = new("jobs.lock_control.sql_server",
        Read + " WITH (UPDLOCK, ROWLOCK) WHERE ControlKey = 1", SqlDataScope.HostOnly);
    internal static readonly SqlStatement Lock = new("jobs.lock_control",
        Read + " WHERE ControlKey = 1 FOR UPDATE", SqlDataScope.HostOnly);
    internal static readonly SqlStatement Change = new("jobs.change_control",
        """
        UPDATE fn_jobs_control SET DispatchMode = @Mode, Version = Version + 1,
            UpdatedAtUtc = @Now, UpdatedByUserId = @ActorId
        WHERE ControlKey = 1 AND Version = @Version
        """, SqlDataScope.HostOnly);
    internal static readonly SqlStatement Receipt = new("jobs.read_trigger_receipt",
        "SELECT Id, JobSequence FROM fn_jobs_trigger_receipt WHERE ActorId = @ActorId AND RequestId = @RequestId",
        SqlDataScope.HostOnly);
    internal static readonly SqlStatement InsertReceipt = new("jobs.insert_trigger_receipt",
        """
        INSERT INTO fn_jobs_trigger_receipt (Id, ActorId, RequestId, JobSequence, CreatedAtUtc)
        VALUES (@Id, @ActorId, @RequestId, @JobSequence, @Now)
        """, SqlDataScope.HostOnly);
}

internal sealed class JobControlRow
{
    public string DispatchMode { get; set; } = "";
    public int Version { get; set; }
}

internal sealed class JobTriggerReceipt
{
    public Guid Id { get; set; }
    public string JobSequence { get; set; } = "";
}
