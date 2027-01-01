using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Data;

/// <summary>单元测试（数据访问）：Database Admission Gate。</summary>
[TestClass]
public sealed class DatabaseAdmissionGateTests
{
    [TestMethod]
    public async Task AcquireAsync_RejectsImmediatelyWhenZeroQueueIsFull()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 0);
        await using var first = await gate.AcquireAsync(CancellationToken.None);

        var exception = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireAsync(CancellationToken.None).AsTask());

        Assert.AreEqual(ServiceCapacityFailureKind.Rejected, exception.Kind);
        Assert.AreEqual(1, gate.InUseCount);
        Assert.AreEqual(0, gate.QueuedCount);
    }

    [TestMethod]
    public async Task AcquireAsync_QueuesOneWaiterAndRecoversAfterRelease()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 1);
        var first = await gate.AcquireAsync(CancellationToken.None);

        var waiting = gate.AcquireAsync(CancellationToken.None).AsTask();
        await WaitUntilAsync(() => gate.QueuedCount == 1);
        Assert.IsFalse(waiting.IsCompleted);

        await first.DisposeAsync();
        await using var second = await waiting;

        Assert.AreEqual(1, gate.InUseCount);
        Assert.AreEqual(0, gate.QueuedCount);
    }

    [TestMethod]
    public async Task AcquireAsync_RejectsWaitersBeyondQueueLimit()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 1);
        var first = await gate.AcquireAsync(CancellationToken.None);
        var queued = gate.AcquireAsync(CancellationToken.None).AsTask();
        await WaitUntilAsync(() => gate.QueuedCount == 1);

        var exception = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireAsync(CancellationToken.None).AsTask());

        Assert.AreEqual(ServiceCapacityFailureKind.Rejected, exception.Kind);
        await first.DisposeAsync();
        await (await queued).DisposeAsync();
    }

    [TestMethod]
    public async Task AcquireAsync_TimesOutAndAllowsLaterRecovery()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(
            telemetry,
            queueLimit: 1,
            acquireTimeoutMilliseconds: 30);
        await using var first = await gate.AcquireAsync(CancellationToken.None);

        var exception = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireAsync(CancellationToken.None).AsTask());

        Assert.AreEqual(ServiceCapacityFailureKind.Timeout, exception.Kind);
        Assert.AreEqual(0, gate.QueuedCount);
        await first.DisposeAsync();
        await using var recovered = await gate.AcquireAsync(CancellationToken.None);
        Assert.AreEqual(1, gate.InUseCount);
    }

    [TestMethod]
    public async Task AcquireAsync_PropagatesCallerCancellationWithoutCapacityException()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 1);
        await using var first = await gate.AcquireAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var waiting = gate.AcquireAsync(cancellation.Token).AsTask();
        await WaitUntilAsync(() => gate.QueuedCount == 1);

        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);
        Assert.AreEqual(0, gate.QueuedCount);
    }

    [TestMethod]
    public async Task AcquireAsync_DoesNotConsumeAvailablePermitWhenAlreadyCanceled()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 0);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => gate.AcquireAsync(cancellation.Token).AsTask());

        Assert.AreEqual(0, gate.InUseCount);
        await using var recovered = await gate.AcquireAsync(CancellationToken.None);
        Assert.AreEqual(1, gate.InUseCount);
    }

    [TestMethod]
    public async Task Lease_DisposeIsIdempotent()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreateGate(telemetry, queueLimit: 0);
        var lease = await gate.AcquireAsync(CancellationToken.None);

        await lease.DisposeAsync();
        await lease.DisposeAsync();
        await using var next = await gate.AcquireAsync(CancellationToken.None);

        Assert.AreEqual(1, gate.InUseCount);
    }

    [TestMethod]
    public async Task AcquireCriticalAsync_UsesReservedPermitWhenNormalAdmissionIsFull()
    {
        using var telemetry = CreateTelemetry();
        using var gate = new DatabaseAdmissionGate(
            Options.Create(new DatabaseCapacityOptions
            {
                Enabled = true,
                HostRole = DatabaseHostRole.Worker,
                PermitLimit = 1,
                CriticalWorkerReserve = 1,
                QueueLimit = 0,
                AcquireTimeoutMilliseconds = 100,
            }),
            telemetry);
        await using var normal = await gate.AcquireAsync(CancellationToken.None);

        await using var critical = await gate.AcquireCriticalAsync(
            CancellationToken.None);

        Assert.AreEqual(2, gate.InUseCount);
        await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireAsync(CancellationToken.None).AsTask());
    }

    [TestMethod]
    public async Task Partitions_bound_hot_tenants_and_bulk_without_consuming_reserved_capacity()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreatePartitioned(telemetry);
        var hot = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var first = await gate.AcquireOrdinaryAsync(hot, true, default);
        await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireOrdinaryAsync(other, true, default).AsTask());
        await using var second = await gate.AcquireOrdinaryAsync(hot, false, default);
        await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireOrdinaryAsync(hot, false, default).AsTask());
        await using var third = await gate.AcquireOrdinaryAsync(other, false, default);
        await using var auth = await gate.AcquireAuthorizationAsync(default);
        await using var renewal = await gate.AcquireCriticalAsync(default);
        Assert.AreEqual(5, gate.InUseCount);
        await first.DisposeAsync();
        await using var reused = await gate.AcquireOrdinaryAsync(other, true, default);
        await first.DisposeAsync();
        Assert.AreEqual(5, gate.InUseCount);
        Assert.AreEqual(2, gate.ActiveTenantCount);
    }

    [TestMethod]
    public async Task Partition_reservations_return_on_cancel_timeout_rejection_and_disposal()
    {
        using var telemetry = CreateTelemetry();
        using var gate = CreatePartitioned(telemetry);
        var anonymous = await gate.AcquireOrdinaryAsync(null, false, default);
        var host = await gate.AcquireOrdinaryAsync(null, false, default);
        var third = await gate.AcquireOrdinaryAsync(null, false, default);
        Assert.AreEqual(0, gate.ActiveTenantCount);
        using var cancellation = new CancellationTokenSource();
        var id = Guid.CreateVersion7();
        var queued = gate.AcquireOrdinaryAsync(id, true, cancellation.Token).AsTask();
        Assert.AreEqual(1, gate.QueuedCount);
        await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireOrdinaryAsync(Guid.CreateVersion7(), false, default).AsTask());
        Assert.AreEqual(1, gate.ActiveTenantCount);
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => queued);
        Assert.AreEqual(0, gate.ActiveTenantCount);
        var timeout = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => gate.AcquireOrdinaryAsync(id, true, default).AsTask());
        Assert.AreEqual(ServiceCapacityFailureKind.Timeout, timeout.Kind);
        Assert.AreEqual(0, gate.ActiveTenantCount);
        await anonymous.DisposeAsync();
        await host.DisposeAsync();
        await third.DisposeAsync();
        for (var i = 0; i < 1000; i++)
        {
            await using var permit = await gate.AcquireOrdinaryAsync(Guid.CreateVersion7(), true, default);
        }

        Assert.AreEqual(0, gate.ActiveTenantCount);
        Assert.AreEqual(0, gate.InUseCount);
        Assert.AreEqual(0, gate.QueuedCount);
    }

    [TestMethod]
    public void Bulk_scope_is_nested_and_cannot_obtain_a_critical_reserve()
    {
        var scope = new DatabaseAdmissionPriorityScope();
        var outer = scope.EnterBulk();
        var inner = scope.EnterBulk();
        outer.Dispose();
        outer.Dispose();
        Assert.IsTrue(scope.IsBulk);
        Assert.IsFalse(scope.IsCritical);
        inner.Dispose();
        Assert.IsFalse(scope.IsBulk);
    }

    private static DatabaseAdmissionGate CreatePartitioned(DatabaseConnectionTelemetry telemetry) =>
        new(Options.Create(new DatabaseCapacityOptions
        {
            Enabled = true, HostRole = DatabaseHostRole.Worker,
            PermitLimit = 3, TenantPermitLimit = 2, BulkPermitLimit = 1, QueueLimit = 1,
            AcquireTimeoutMilliseconds = 500, AuthorizationReadReserve = 1, CriticalWorkerReserve = 1,
        }), telemetry);

    private static DatabaseAdmissionGate CreateGate(
        DatabaseConnectionTelemetry telemetry,
        int queueLimit,
        int acquireTimeoutMilliseconds = 2_000) => new(
        Options.Create(new DatabaseCapacityOptions
        {
            Enabled = true,
            HostRole = DatabaseHostRole.Api,
            PermitLimit = 1,
            QueueLimit = queueLimit,
            AcquireTimeoutMilliseconds = acquireTimeoutMilliseconds,
        }),
        telemetry);

    private static DatabaseConnectionTelemetry CreateTelemetry() => new(
        Options.Create(new DatabaseOptions
        {
            Provider = DatabaseProvider.SqlServer,
        }),
        Options.Create(new DatabaseCapacityOptions
        {
            HostRole = DatabaseHostRole.Api,
        }));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }
}
