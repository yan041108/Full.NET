using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Reporting.Contracts;
using Full.NET.Modules.Reporting.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

/// <summary>用真实 HTTP 管线限制接口往返数。监听只存在于隔离测试，避免在产品热路径上增加逐请求分配。</summary>
[TestClass]
[DoNotParallelize]
public sealed class RequestSqlBudgetTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Profile_inbox_and_report_have_bounded_database_cost(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var probe = new Probe();
        using var factory = new FullNetApiFactory(provider, connection,
            configureTestServices: services => services.AddSingleton<IStartupFilter>(probe));
        await factory.InitializeAsync();
        using var client = factory.CreateClientForHost("localhost");
        var token = await IntegrationTestAuthHelper.LoginAsHostUserAsync(client, "admin");
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var tenants = await client.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available");
        var acme = tenants!.Single(x => x.Identifier == "acme");
        var catalog = new Catalog(acme.Id);
        await CheckAsync(null);
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, token, acme.Id));
        await CheckAsync(acme.Id);

        async Task CheckAsync(Guid? tenant)
        {
            var role = tenant.HasValue ? "tenant" : "host";
            var profileBudget = tenant.HasValue ? 2 : 1;
            var listBudget = tenant.HasValue ? 4 : 2;
            var me = await client.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me");
            Assert.IsNotNull(me);
            Assert.AreEqual(tenant, me.TenantId);
            await probe.TakeAsync($"{provider} {role} me-first", profileBudget, tenant.HasValue, profile: true);
            var again = await client.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me");
            Assert.IsNotNull(again);
            Assert.AreEqual(me.Id, again.Id);
            Assert.AreEqual(tenant, again.TenantId);
            await probe.TakeAsync($"{provider} {role} me-repeat", profileBudget, tenant.HasValue, profile: true);

            // 先装载本人可见的真实记录。没有数据的空页无法揭示逐行读取。
            await using var scope = factory.Services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var context = sp.GetRequiredService<ICurrentTenantContextWriter>();
            if (tenant is { } tenantId) context.SetTenant(new(tenantId, "acme", "Acme"));
            else context.SetHost();
            var command = sp.GetRequiredService<ICommandExecutor>();
            for (var i = 0; i < 21; i++)
            {
                var args = new Dictionary<string, object?>
                {
                    ["Id"] = Guid.CreateVersion7(), ["RecipientUserId"] = me.Id, ["CreatedByUserId"] = me.Id,
                    ["Title"] = "分页预算", ["Content"] = "合成消息", ["Status"] = InboxMessageStatuses.Unread,
                    ["CreatedAtUtc"] = DateTime.UtcNow
                };
                if (tenant.HasValue) args["TenantScopeKey"] = NotificationInboxScope.FromTrustedTenantId(tenant).TenantScopeKey;
                Assert.AreEqual(1, await command.ExecuteAsync(tenant.HasValue ? InboxMessageSql.InsertTenant : InboxMessageSql.InsertHost, args));
            }
            const string inbox = "/api/v1/notifications/my-inbox-messages/cursor?pageSize=";
            var one = await client.GetFromJsonAsync<CursorPage<InboxMessageResponse>>(inbox + "1");
            Assert.IsNotNull(one);
            Assert.HasCount(1, one.Items);
            var small = await probe.TakeAsync($"{provider} {role} inbox-one", listBudget, tenant.HasValue);
            var full = await client.GetFromJsonAsync<CursorPage<InboxMessageResponse>>(inbox + "20");
            Assert.IsNotNull(full);
            Assert.HasCount(20, full.Items);
            Assert.AreEqual(one.Items[0].Id, full.Items[0].Id);
            var large = await probe.TakeAsync($"{provider} {role} inbox-full", listBudget, tenant.HasValue);
            Assert.IsTrue(large.Commands <= small.Commands && large.Acquisitions <= small.Acquisitions);
            Assert.AreEqual(1, large.Statements.Count(x => x.StartsWith("notifications.inbox.", StringComparison.Ordinal)));
            // 同一资源的首次变更与重复调用分别计量，时间戳及可靠事件只能推进一次。
            var message = full.Items.First(x => x.Status == InboxMessageStatuses.Unread);
            DateTimeOffset? firstRead = null;
            foreach (var replay in new[] { false, true })
            {
                using var response = await client.PostAsJsonAsync($"/api/v1/notifications/my-inbox-messages/{message.Id:D}/read", new { });
                response.EnsureSuccessStatusCode();
                var marked = await response.Content.ReadFromJsonAsync<InboxMessageResponse>();
                Assert.IsNotNull(marked);
                Assert.AreEqual(message.Id, marked.Id);
                Assert.AreEqual(InboxMessageStatuses.Read, marked.Status);
                Assert.IsNotNull(marked.ReadAtUtc);
                firstRead ??= marked.ReadAtUtc;
                Assert.AreEqual(firstRead, marked.ReadAtUtc);
                var write = await probe.TakeAsync($"{provider} {role} read-{(replay ? "repeat" : "first")}",
                    listBudget + (replay ? 1 : 4), tenant.HasValue, write: true);
                Assert.AreEqual(1, write.Statements.Count(x => x == InboxMessageSql.FindForRecipientById.Name));
                Assert.AreEqual(replay ? 0 : 1, write.Statements.Count(x => x == "outbox.insert"));
                Assert.AreEqual(replay ? 0 : 1, write.Statements.Count(x =>
                    x.StartsWith("messaging.stream_ownership_gate.producer.", StringComparison.Ordinal)));
                Assert.AreEqual(replay ? 0 : 1, write.Statements.Count(x => x == InboxMessageSql.CountUnreadForRecipient.Name));
            }
            await catalog.CompareAsync(factory, client, probe, provider, me.Id, tenant.HasValue, listBudget);
            // 同一消息同时提交，首读时间与 Outbox 数量必须只推进一次。
            var query = sp.GetRequiredService<IQueryExecutor>();
            var count = new SqlStatement("fixture.inbox.read_event_count",
                "SELECT COUNT(*) FROM fn_outbox_message WHERE MessageType = @MessageType", SqlDataScope.Global);
            var parameters = new { MessageType = NotificationRealtimeEventTypes.InboxReadStateChanged };
            foreach (var parallelism in new[] { 4, 16 })
            {
                var target = full.Items[parallelism].Id;
                var before = await query.QuerySingleOrDefaultAsync<long>(count, parameters);
                var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var requests = Enumerable.Range(0, parallelism).Select(async _ =>
                {
                    await start.Task;
                    using var response = await client.PostAsJsonAsync($"/api/v1/notifications/my-inbox-messages/{target:D}/read", new { });
                    response.EnsureSuccessStatusCode();
                    var body = await response.Content.ReadFromJsonAsync<InboxMessageResponse>();
                    Assert.IsNotNull(body);
                    Assert.AreEqual(target, body.Id);
                    Assert.AreEqual(InboxMessageStatuses.Read, body.Status);
                    Assert.IsNotNull(body.ReadAtUtc);
                    return body.ReadAtUtc;
                }).ToArray();
                start.SetResult();
                var times = await Task.WhenAll(requests);
                Assert.AreEqual(1, times.Distinct().Count());
                Assert.AreEqual(before + 1, await query.QuerySingleOrDefaultAsync<long>(count, parameters));
            }
        }
    }

    // 发布目录只读取元数据。该夹具不连接外部源，也不需要可用的外部凭据。
    private sealed class Catalog(Guid target)
    {
        private readonly Guid group = Guid.CreateVersion7();
        private readonly Guid source = Guid.CreateVersion7();
        private readonly List<Guid> definitions = [];
        private Guid actor;

        internal async Task CompareAsync(FullNetApiFactory factory, HttpClient client, Probe probe,
            DatabaseProvider provider, Guid caller, bool tenant, int budget)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var command = sp.GetRequiredService<ICommandExecutor>();
            var now = DateTimeOffset.UtcNow;
            if (!tenant)
            {
                actor = caller;
                await command.ExecuteAsync(ReportingGroupSql.Insert, new ReportingGroupRecord
                    { Id = group, Name = "请求成本", IsEnabled = true, CreatedAtUtc = now, Version = 1 });
                await command.ExecuteAsync(ReportingDataSourceSql.Insert, new ReportingDataSourceRecord
                {
                    Id = source, Name = "目录夹具", ProviderKey = "sql_server", ServerHost = "localhost",
                    Port = 1433, DatabaseName = "fixture", Username = "fixture", PasswordProtected = "fixture",
                    IsEnabled = true, CreatedAtUtc = now, Version = 1
                });
            }

            foreach (var size in new[] { 1, 20 })
            {
                var start = size == 1 ? 0 : 1;
                for (var i = start; i < size; i++)
                {
                    if (!tenant)
                    {
                        var id = Guid.CreateVersion7();
                        definitions.Add(id);
                        await command.ExecuteAsync(ReportingDefinitionSql.InsertDefinition, new ReportingDefinitionRecord
                        {
                            Id = id, GroupId = group, DataSourceId = source, DefinitionKey = $"cost-{i}",
                            Name = $"成本对照 {i}", QueryPortKey = "reporting.schema_inventory", IsEnabled = true,
                            LatestPublishedVersionNumber = 1, LayoutConfigJson = "{}", ParameterSchemaJson = "[]",
                            CreatedAtUtc = now, Version = 1
                        });
                        await command.ExecuteAsync(ReportingDefinitionSql.InsertVersion, new ReportingDefinitionVersionRecord
                        {
                            Id = Guid.CreateVersion7(), DefinitionId = id, VersionNumber = 1, DataSourceId = source,
                            QueryPortKey = "reporting.schema_inventory", LayoutConfigJson = "{}", ParameterSchemaJson = "[]",
                            PublishedByUserId = actor, PublishedAtUtc = now
                        });
                    }
                    else
                    {
                        await command.ExecuteAsync(ReportingTenantGrantSql.Grant(provider), new
                        {
                            Id = Guid.CreateVersion7(), TargetTenantId = target, DefinitionId = definitions[i],
                            VersionNumber = 1, GrantedByUserId = actor, CreatedAtUtc = now
                        });
                    }
                }

                if (tenant)
                {
                    var published = await client.GetFromJsonAsync<ReportingPublishedVersionResponse[]>(
                        "/api/v1/reporting/published-definition-versions");
                    Assert.IsNotNull(published);
                    CollectionAssert.AreEquivalent(definitions.Take(size).ToArray(), published.Select(x => x.DefinitionId).ToArray());
                }
                else
                {
                    var page = await client.GetFromJsonAsync<PagedResult<ReportingDefinitionSummaryResponse>>(
                        $"/api/v1/reporting/definitions?groupId={group:D}&pageSize=20");
                    Assert.IsNotNull(page);
                    Assert.AreEqual((long)size, page.Total);
                    CollectionAssert.AreEquivalent(definitions.ToArray(), page.Items.Select(x => x.Id).ToArray());
                }
                await probe.TakeAsync($"{provider} {(tenant ? "tenant" : "host")} report-{size}", budget, tenant);
            }
        }
    }

    private sealed class Cost
    {
        internal readonly ConcurrentQueue<string> Statements = new();
        internal int Commands => Statements.Count;
        internal long Acquisitions;
        internal readonly ConcurrentQueue<double> Hold = new();
        internal readonly ConcurrentQueue<double> Transactions = new();
    }

    // 只统计该工厂管线内的当前请求，不将同一进程的迁移、准备或其他请求归给被测路径。
    private sealed class Probe : IStartupFilter, IDisposable
    {
        private readonly MeterListener listener = new();
        private readonly AsyncLocal<Cost?> current = new();
        private TaskCompletionSource<Cost>? active;

        internal Probe()
        {
            listener.InstrumentPublished = (instrument, observer) =>
            {
                if (instrument.Meter.Name == "fullnet.data.dapper" && instrument.Name == "fullnet.data.sql.command.duration" ||
                    instrument.Meter.Name == "fullnet.data.connection_pool" &&
                    instrument.Name is "fullnet.db.connection.acquire" or "fullnet.db.connection.hold" or "fullnet.db.transaction.hold")
                    observer.EnableMeasurementEvents(instrument);
            };
            listener.SetMeasurementEventCallback<long>((_, count, _, _) =>
            {
                if (current.Value is { } cost) Interlocked.Add(ref cost.Acquisitions, count);
            });
            listener.SetMeasurementEventCallback<double>((instrument, seconds, tags, _) =>
            {
                if (current.Value is not { } cost) return;
                if (instrument.Name == "fullnet.db.connection.hold") cost.Hold.Enqueue(seconds);
                else if (instrument.Name == "fullnet.db.transaction.hold") cost.Transactions.Enqueue(seconds);
                else
                    foreach (var tag in tags)
                        if (tag is { Key: "statement_name", Value: string name }) cost.Statements.Enqueue(name);
            });
            listener.Start();
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (_, run) =>
            {
                var observed = new Cost();
                var completion = new TaskCompletionSource<Cost>(TaskCreationOptions.RunContinuationsAsynchronously);
                Interlocked.Exchange(ref active, completion);
                current.Value = observed;
                try { await run(); }
                finally
                {
                    current.Value = null;
                    completion.TrySetResult(observed);
                }
            });
            next(app);
        };

        internal async Task<Cost> TakeAsync(string label, int maximum, bool tenant, bool profile = false, bool write = false)
        {
            // TestServer 可先返回响应体再退出中间件，必须等本次请求实际结束。
            var request = Interlocked.Exchange(ref active, null);
            Assert.IsNotNull(request);
            var cost = await request.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Console.WriteLine($"COST {label} commands={cost.Commands} acquisitions={cost.Acquisitions} " +
                $"holds={cost.Hold.Count} holdMs={cost.Hold.Sum() * 1000:F2} " +
                $"transactions={cost.Transactions.Count} transactionMs={cost.Transactions.Sum() * 1000:F2} statements={string.Join(',', cost.Statements)}");
            Assert.IsTrue(cost.Commands > 0 && cost.Commands <= maximum, label);
            Assert.IsTrue(cost.Acquisitions > 0 && cost.Acquisitions <= maximum, label);
            Assert.AreEqual(cost.Acquisitions, (long)cost.Hold.Count, label);
            Assert.HasCount(write ? 1 : 0, cost.Transactions, label);
            if (write)
            {
                Assert.IsTrue(cost.Transactions.Single() > 0, label);
                Assert.IsTrue(cost.Transactions.Single() <= cost.Hold.Max(), label);
            }
            // 预算同时保护权威复核，不能通过跳过租户或会话检查来减少 SQL。
            var names = cost.Statements.ToArray();
            Assert.AreEqual(names.Length, names.Distinct(StringComparer.Ordinal).Count(), label);
            CollectionAssert.Contains(names, profile
                ? "identity.find_current_user_access_session_by_id"
                : "identity.find_access_session_validation_by_id", label);
            if (tenant)
            {
                CollectionAssert.Contains(names, "tenancy.find_by_explicit_id", label);
                if (!profile) CollectionAssert.Contains(names, "identity.tenant_resource.find_access", label);
            }
            return cost;
        }

        public void Dispose() => listener.Dispose();
    }
}
