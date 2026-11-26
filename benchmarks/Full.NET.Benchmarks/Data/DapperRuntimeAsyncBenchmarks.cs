using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using BenchmarkDotNet.Attributes;
using Full.NET.Data.Dapper;

namespace Full.NET.Benchmarks.Data;

/// <summary>对比同一 Dapper 标量执行边界的同步完成与真实挂起；不把微基准结果外推为数据库吞吐。</summary>
[MemoryDiagnoser]
public class DapperRuntimeAsyncBenchmarks
{
    private ScalarCommand command = null!;

    [Params(false, true)]
    public bool Suspends { get; set; }

    [GlobalSetup]
    public void Setup() => command = new ScalarCommand(Suspends);

    [GlobalCleanup]
    public void Cleanup() => command.Dispose();

    [Benchmark]
    public Task<int?> ReadScalar() => DapperDatabaseSessionLock.ReadLockResultAsync(command, CancellationToken.None);

    private sealed class ScalarCommand(bool suspends) : DbCommand
    {
        private static readonly Task<object?> Completed = Task.FromResult<object?>(42);
        [AllowNull]
        public override string CommandText { get; set; } = "SELECT 42;";
        public override int CommandTimeout { get; set; } = 30;
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();
        public override void Cancel() { }
        public override void Prepare() { }
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object ExecuteScalar() => 42;
        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
        public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) => suspends ? CompleteAsync(cancellationToken) : Completed;
        private static async Task<object?> CompleteAsync(CancellationToken token)
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return 42;
        }
    }
}
