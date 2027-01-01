using System.Reflection;
using System.Collections.Concurrent;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.IntentAttachments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Full.NET.UnitTests.Notifications;

/// <summary>失去有效租约的旧 Worker 不得继续读取待发送内容或进入提供程序。</summary>
[TestClass]
public sealed class NotificationDeliveryLeaseTests
{
    /// <summary>并行队列中的取消或失租不得进入载荷读取和提供程序外发。</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Parallel_queued_deliveries_stop_before_payload_on_cancellation_or_lost_lease(bool cancel)
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>(); clock.UtcNow.Returns(now);
        var claimed = Enumerable.Range(0, 8).Select(_ => new NotificationDeliveryRecord(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "email", Guid.NewGuid(), null,
            "accepted", 1, "worker", now.AddMinutes(1), 1, null, now, null, null, null, null, null)).ToArray();
        var queries = new LeaseQueries(claimed);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renewals = 0;
        var contexts = new ConcurrentBag<CurrentTenantAccessor>();
        var executors = new ConcurrentBag<ICommandExecutor>();
        async Task<int> RenewAsync(CancellationToken token)
        {
            if (Interlocked.Increment(ref renewals) == 2) entered.TrySetResult();
            if (cancel) await Task.Delay(Timeout.Infinite, token);
            await Task.Yield();
            return 0;
        }
        var services = new ServiceCollection();
        services.AddScoped<ICurrentTenantContextWriter>(_ =>
        {
            var tenant = new CurrentTenantAccessor(); contexts.Add(tenant); return tenant;
        });
        services.AddScoped<NotificationDeliveryBatchProcessor>(sp =>
        {
            var commands = Substitute.For<ICommandExecutor>(); executors.Add(commands);
            commands.ExecuteAsync(NotificationPlatformSql.RenewDeliveryLease, Arg.Any<object?>(), Arg.Any<CancellationToken>())
                .Returns(call => RenewAsync(call.ArgAt<CancellationToken>(2)));
            return new NotificationDeliveryBatchProcessor(queries, commands, Substitute.For<ICommandTransaction>(), [],
                null!, null!, clock, Substitute.For<IIdGenerator>(),
                Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
                Options.Create(new NotificationDeliveryWorkerOptions { MaxConcurrency = 2, BatchSize = 8 }),
                new NotificationRecipientEndpointProtector(new EphemeralDataProtectionProvider()),
                null!,
                NullLogger<NotificationDeliveryBatchProcessor>.Instance, sp.GetRequiredService<IServiceScopeFactory>(),
                Substitute.For<ITenantActivityReadPort>(), Substitute.For<IDatabaseAdmissionPriorityScope>(),
            Substitute.For<Microsoft.Extensions.Configuration.IConfiguration>());
        });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        using var cancellation = new CancellationTokenSource();
        var pending = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>().ProcessPendingAsync(cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (cancel)
        {
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        }
        else Assert.AreEqual(8, await pending);
        Assert.AreEqual(cancel ? 2 : 8, renewals, "取消后不能启动排队项；失租项须各自核验后退出。");
        Assert.AreEqual(cancel ? 2 : 8, contexts.Count);
        Assert.IsTrue(contexts.All(tenant => !tenant.IsHost && tenant.Id is null), "独立作用域退出时必须清理租户上下文。");
        Assert.AreEqual(contexts.Count + 1, executors.Distinct().Count(), "领取与每条执行不得共享命令执行器。");
        Assert.AreEqual(cancel ? 1 : 4, queries.Calls, "只按两个可执行槽位领取，不能读取发送载荷。");
    }

    /// <summary>显式领取替身避免动态代理内部行类型，并在任何载荷读取时立即失败。</summary>
    private sealed class LeaseQueries(IReadOnlyList<NotificationDeliveryRecord> claimed) : IQueryExecutor
    {
        internal int Calls;

        public Task<IReadOnlyList<T>> QueryAsync<T>(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            if (typeof(T) == typeof(NotificationDeliveryRecord) && statement == NotificationPlatformSql.ClaimDeliveriesSqlServer)
            {
                var take = (int)((IReadOnlyDictionary<string, object?>)parameters!)["BatchSize"]!;
                Assert.IsLessThanOrEqualTo(2, take);
                var offset = (Calls - 1) * take;
                return Task.FromResult((IReadOnlyList<T>)(object)claimed.Skip(offset).Take(take).ToArray());
            }
            throw new InvalidOperationException("取消或失租后不得读取发送载荷。");
        }

        public Task<T?> QuerySingleOrDefaultAsync<T>(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            throw new InvalidOperationException("取消或失租后不得读取发送载荷。");
        }
    }

    /// <summary>SMTP 外发前必须成功持久化停放状态；丢失所有权时禁止调用外部服务。</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Smtp_send_requires_durable_inflight_marker(bool markerAccepted)
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var queries = new PreparedSmtpQueries(now);
        var commands = Substitute.For<ICommandExecutor>();
        var marked = false;
        commands.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                if (call.Arg<SqlStatement>() != NotificationLifecycleSql.EnterSendBoundary) return 1;
                marked = markerAccepted;
                return markerAccepted ? 1 : 0;
            });
        var delivery = new NotificationDeliveryRecord(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "email", Guid.NewGuid(), null, "accepted", 1, "worker", now.AddMinutes(1), 1, null, now, null, null, null, null, null);
        var adapter = new ObservedSmtpAdapter(_ =>
        {
            Assert.IsTrue(marked, "外部发送必须发生在持久化标记成功之后。");
            return ValueTask.FromResult(new NotificationProviderResult(false, NotificationDeliveryRetry.Unknown, null, null));
        });
        var processor = CreateSmtpProcessor(queries, commands, clock, adapter, NullLogger<NotificationDeliveryBatchProcessor>.Instance);
        var task = (Task)typeof(NotificationDeliveryBatchProcessor)
            .GetMethod("ProcessOneAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(processor, [delivery, CancellationToken.None])!;
        await task;
        Assert.AreEqual(markerAccepted ? 1 : 0, adapter.SendCount);
        Assert.AreEqual(markerAccepted, marked);
    }

    /// <summary>真正进入 Worker 外发路径，覆盖结果停放、已知退避、宿主取消、崩溃与标记耗尽租约。</summary>
    [TestMethod]
    [DataRow("unknown")]
    [DataRow("transient")]
    [DataRow("host_cancel")]
    [DataRow("provider_timeout")]
    [DataRow("crash")]
    [DataRow("lease_expired")]
    public async Task Smtp_worker_preserves_uncertain_delivery_and_lease_budget(string scenario)
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var queries = new PreparedSmtpQueries(now);
        var commands = Substitute.For<ICommandExecutor>();
        var marked = false;
        Dictionary<string, object?>? completion = null;
        commands.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (call.Arg<SqlStatement>() == NotificationLifecycleSql.EnterSendBoundary)
            {
                // 模拟数据库在写标记时发现租约已过期。
                marked = scenario != "lease_expired";
                return marked ? 1 : 0;
            }
            if (call.Arg<SqlStatement>() == NotificationPlatformSql.CompleteDelivery)
                completion = (Dictionary<string, object?>)call.ArgAt<object>(1)!;
            return 1;
        });
        using var cancellation = new CancellationTokenSource();
        var log = new ObservedLogger();
        var adapter = new ObservedSmtpAdapter(_ =>
        {
            Assert.IsTrue(marked);
            if (scenario == "host_cancel") { cancellation.Cancel(); throw new OperationCanceledException(cancellation.Token); }
            if (scenario == "provider_timeout") throw new OperationCanceledException();
            if (scenario == "crash") throw new IOException("private-provider-error");
            return ValueTask.FromResult(new NotificationProviderResult(false, scenario, null, null));
        });
        var processor = CreateSmtpProcessor(queries, commands, clock, adapter, log);
        var delivery = new NotificationDeliveryRecord(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "email",
            Guid.NewGuid(), null, "accepted", 7, "worker", now.AddMinutes(1), 3, null, now, null, null, null, null, null);
        var task = (Task)typeof(NotificationDeliveryBatchProcessor).GetMethod("ProcessOneAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(processor, [delivery, cancellation.Token])!;
        if (scenario == "host_cancel") await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
        else await task;
        Assert.AreEqual(scenario != "lease_expired", marked);
        Assert.AreEqual(scenario == "lease_expired" ? 0 : 1, adapter.SendCount);
        if (scenario is "unknown" or "transient" or "provider_timeout" or "crash")
        {
            Assert.IsNotNull(completion);
            Assert.AreEqual(7L, completion["Revision"]);
            Assert.AreEqual(scenario == "transient" ? "accepted" : "unknown", completion["StatusKey"]);
            Assert.AreEqual(scenario != "transient", completion["NextAttemptAtUtc"] is null);
        }
        else Assert.IsNull(completion);
        if (scenario == "crash")
        {
            Assert.IsNull(log.Exception);
            Assert.IsNotNull(log.Message);
            Assert.IsTrue(log.Message.Contains(nameof(IOException), StringComparison.Ordinal));
            Assert.IsFalse(log.Message.Contains("private-provider-error", StringComparison.Ordinal));
        }
    }

    private static NotificationDeliveryBatchProcessor CreateSmtpProcessor(PreparedSmtpQueries queries,
        ICommandExecutor commands, IClock clock, INotificationProviderAdapter adapter, ILogger<NotificationDeliveryBatchProcessor> logger)
    {
        var transaction = new ImmediateTransaction();
        var database = Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer });
        var ids = Substitute.For<IIdGenerator>();
        return new NotificationDeliveryBatchProcessor(queries, commands, transaction, [adapter],
            new NotificationAttachmentLoader(queries, null!),
            new NotificationIntentAttachmentCoordinator(null!, null!, queries, commands, clock, ids),
            clock, ids, database, Options.Create(new NotificationDeliveryWorkerOptions()),
            new NotificationRecipientEndpointProtector(new EphemeralDataProtectionProvider()),
            new NotificationQuotaGovernor(queries, commands, transaction, clock, ids, database), logger, null!,
            Substitute.For<ITenantActivityReadPort>(), Substitute.For<IDatabaseAdmissionPriorityScope>(),
            Substitute.For<Microsoft.Extensions.Configuration.IConfiguration>());
    }

    /// <summary>运行事务委托并保留准入前取消语义，真实锁和提交由双库测试覆盖。</summary>
    private sealed class ImmediateTransaction : ICommandTransaction
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return action(cancellationToken);
        }

        public Task ExecuteAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return action(cancellationToken);
        }

        public Task<Result<T>> ExecuteResultAsync<T>(Func<CancellationToken, Task<Result<T>>> action, CancellationToken cancellationToken = default) =>
            ExecuteAsync(action, cancellationToken);
    }

    /// <summary>显式类型投影避免测试代理内部泛型集合时绕过真实外发路径。</summary>
    private sealed class PreparedSmtpQueries(DateTimeOffset now) : IQueryExecutor
    {
        private readonly Guid _id = Guid.CreateVersion7();
        public Task<T?> QuerySingleOrDefaultAsync<T>(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            object? row = typeof(T) == typeof(NotificationProviderProfileVersionRecord)
                ? new NotificationProviderProfileVersionRecord(Guid.NewGuid(), Guid.NewGuid(), 1, "email.smtp", "1.0.0", "{}", null, "hash", Guid.NewGuid(), now)
                : typeof(T) == typeof(NotificationIntentRecord)
                    ? new NotificationIntentRecord(Guid.NewGuid(), null, "host", "host", "test", "test", "key", Guid.NewGuid(), null, "transactional", "immediate", "{}", "{}", "accepted", Guid.NewGuid(), now, 1)
                    : typeof(T) == typeof(NotificationRecipientRecord)
                        ? new NotificationRecipientRecord(Guid.NewGuid(), Guid.NewGuid(), "email", "receiver@example.test", null, null, "resolved", now)
                        : typeof(T) == typeof(NotificationTemplateVersionRecord)
                            ? new NotificationTemplateVersionRecord(Guid.NewGuid(), Guid.NewGuid(), "en", 1, 1, "test", "{}", "{}", "transactional", "hash", Guid.NewGuid(), now)
                            : typeof(T) == typeof(NotificationProducerSceneRecord)
                                ? new NotificationProducerSceneRecord(_id, null, "host", "host", "test", "test", "transactional", """["email"]""", false, true, _id, now, now, 1)
                                : typeof(T) == typeof(Guid) ? _id : typeof(T) == typeof(long) ? 1L : typeof(T) == typeof(int) ? (object)1 : null;
            return Task.FromResult(row is null ? default : (T?)row);
        }
        public Task<IReadOnlyList<T>> QueryAsync<T>(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
            => statement == NotificationPlatformSql.ListReservedQuotaReservations && typeof(T) == typeof(NotificationQuotaReservationRecord)
                ? Task.FromResult<IReadOnlyList<T>>([(T)(object)new NotificationQuotaReservationRecord(_id, _id, "provider", now)])
                : Task.FromResult<IReadOnlyList<T>>([]);
    }

    /// <summary>只观察外发调用次数和先后顺序，不实现生产状态机。</summary>
    private sealed class ObservedSmtpAdapter(Func<CancellationToken, ValueTask<NotificationProviderResult>> send) : INotificationProviderAdapter
    {
        public NotificationProviderTypeDescriptor Descriptor { get; } = new("email.smtp", "1.0.0", ["email"], [], [], true, NotificationReceiptModeKeys.None);
        public string? RecipientEndpointKindKey => null;
        public bool AllowsAutomaticRetryAfterUnknownResult => false;
        public int SendCount { get; private set; }
        public ValueTask<NotificationProviderResult> SendAsync(NotificationProviderRequest request, CancellationToken cancellationToken)
        { SendCount++; return send(cancellationToken); }
    }

    /// <summary>捕获最终日志载荷，确保提供程序原始异常不会进入诊断输出。</summary>
    private sealed class ObservedLogger : ILogger<NotificationDeliveryBatchProcessor>
    {
        public string? Message { get; private set; }
        public Exception? Exception { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { Exception = exception; Message = formatter(state, exception); }
    }

    /// <summary>内部取消必须进入尝试计数路径，不能无限等租约到期重新发送。</summary>
    [TestMethod]
    public async Task Internal_cancellation_reaches_attempt_budget()
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var queries = Substitute.For<IQueryExecutor>();
        var commands = Substitute.For<ICommandExecutor>();
        commands.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(1);
        queries.QuerySingleOrDefaultAsync<NotificationProviderProfileVersionRecord>(
            Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns<NotificationProviderProfileVersionRecord?>(_ => throw new OperationCanceledException());
        queries.QuerySingleOrDefaultAsync<int>(NotificationPlatformSql.FindLastAttemptNumber,
            Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns<int>(_ => throw new AttemptBudgetReachedException());
        var processor = new NotificationDeliveryBatchProcessor(queries, commands,
            new ImmediateTransaction(), [], null!, null!, clock, Substitute.For<IIdGenerator>(),
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            Options.Create(new NotificationDeliveryWorkerOptions()),
            new NotificationRecipientEndpointProtector(new EphemeralDataProtectionProvider()),
            null!,
            NullLogger<NotificationDeliveryBatchProcessor>.Instance, null!, Substitute.For<ITenantActivityReadPort>(), Substitute.For<IDatabaseAdmissionPriorityScope>(),
            Substitute.For<Microsoft.Extensions.Configuration.IConfiguration>());
        var delivery = new NotificationDeliveryRecord(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "email", Guid.NewGuid(), null, "accepted", 1, "worker", now.AddMinutes(1), 1, null, now, null, null, null, null, null);

        var task = (Task)typeof(NotificationDeliveryBatchProcessor)
            .GetMethod("ProcessOneAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(processor, [delivery, CancellationToken.None])!;
        await Assert.ThrowsExactlyAsync<AttemptBudgetReachedException>(() => task);
    }

    /// <summary>标记控制流已进入持久化尝试预算，避免测试依赖数据库或附件生命周期。</summary>
    private sealed class AttemptBudgetReachedException : Exception;

    /// <summary>覆盖本地已过期以及数据库拒绝当前所有权两种情形。</summary>
    /// <param name="secondsUntilExpiry">领取快照中的剩余租约秒数。</param>
    [TestMethod]
    [DataRow(-1)]
    [DataRow(60)]
    public async Task Lost_lease_stops_before_preparing_delivery(int secondsUntilExpiry)
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var queries = Substitute.For<IQueryExecutor>();
        queries.QuerySingleOrDefaultAsync<NotificationProviderProfileVersionRecord>(
                Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns<NotificationProviderProfileVersionRecord?>(_ => throw new InvalidOperationException("失去租约后仍读取发送载荷。"));
        var processor = new NotificationDeliveryBatchProcessor(
            queries, Substitute.For<ICommandExecutor>(), Substitute.For<ICommandTransaction>(), [],
            null!, null!, clock, Substitute.For<IIdGenerator>(),
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            Options.Create(new NotificationDeliveryWorkerOptions()),
            new NotificationRecipientEndpointProtector(new EphemeralDataProtectionProvider()),
            null!,
            NullLogger<NotificationDeliveryBatchProcessor>.Instance, null!, Substitute.For<ITenantActivityReadPort>(), Substitute.For<IDatabaseAdmissionPriorityScope>(),
            Substitute.For<Microsoft.Extensions.Configuration.IConfiguration>());
        var delivery = new NotificationDeliveryRecord(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "email", Guid.NewGuid(), null,
            "accepted", 1, "old-worker", now.AddSeconds(secondsUntilExpiry), 1, null, now, null, null, null, null, null);

        // 直接进入单条执行边界，模拟批次前项已耗尽后项租约，避免领取逻辑掩盖陈旧快照。
        var task = (Task)typeof(NotificationDeliveryBatchProcessor)
            .GetMethod("ProcessOneAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(processor, [delivery, CancellationToken.None])!;
        await task;

        Assert.AreEqual(0, queries.ReceivedCalls().Count(), "失去所有权时必须在载荷准备之前退出。");
    }
}
