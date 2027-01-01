using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>由实际发布的 API 接收用户操作，由独立的原生 Worker 推进耐久父子调用。</summary>
[TestClass]
[DoNotParallelize]
public sealed partial class NativeWorkflowMultiInstanceE2ETests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task SqlServer_native_api_and_worker_run_parallel_subprocess_and_apply_results() =>
        VerifyAsync(DatabaseProvider.SqlServer);

    [TestMethod]
    public Task MySql_native_api_and_worker_run_parallel_subprocess_and_apply_results() =>
        VerifyAsync(DatabaseProvider.MySql);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public Task Native_worker_resumes_parallel_subprocess_after_restart(DatabaseProvider provider) =>
        VerifyAsync(provider, WorkerInterruption.GracefulStop);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public Task Native_worker_resumes_parallel_subprocess_after_crash(DatabaseProvider provider) =>
        VerifyAsync(provider, WorkerInterruption.Crash);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public Task Native_worker_resumes_parallel_subprocess_after_crash_during_writeback(DatabaseProvider provider) =>
        VerifyAsync(provider, WorkerInterruption.DuringWriteback);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public Task Native_worker_resumes_parallel_subprocess_after_crash_after_writeback(DatabaseProvider provider) =>
        VerifyAsync(provider, WorkerInterruption.AfterWriteback);

    private async Task VerifyAsync(DatabaseProvider provider, WorkerInterruption interruption = WorkerInterruption.None)
    {
        var restartWorker = interruption != WorkerInterruption.None;
        var apiArtifact = NativeApiArtifactLocator.RequireArtifact();
        if (!NativeWorkerArtifactLocator.TryResolve(out var workerArtifact, out var skipReason))
            Assert.Inconclusive(skipReason ?? "Native Worker artifact unavailable.");

        var token = TestContext.CancellationToken;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await NativeApiDatabaseBootstrap.BootstrapAsync(provider, connection, token);
        await using var api = await NativeApiProcessHost.StartAsync(apiArtifact, provider, connection,
            new Dictionary<string, string?>(), NativeAotTestTimeouts.ProcessStartup, token);
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await NativeApiE2EAssertions.LoginAsync(client, api.LogFilePath, token));

        async Task<JsonElement> SendAsync(HttpMethod method, string path, HttpStatusCode expected, object? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Add("Origin", "http://localhost");
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request, token);
            await NativeApiE2EAssertions.AssertStatusAsync(response, expected, path, token, api.LogFilePath);
            return await response.Content.ReadFromJsonAsync<JsonElement>(token);
        }

        async Task<Guid> CreateUserAsync()
        {
            var user = await SendAsync(HttpMethod.Post, "/api/v1/identity/users", HttpStatusCode.Created,
                new CreateHostUserRequest($"native-wf-{Guid.NewGuid():N}", "原生子流程发起人", NativeApiE2EAssertions.AdminPassword));
            return user.GetProperty("id").GetGuid();
        }

        var reviewer = (await SendAsync(HttpMethod.Get, "/api/v1/me", HttpStatusCode.OK)).GetProperty("id").GetGuid();
        var first = await CreateUserAsync();
        var second = await CreateUserAsync();
        // 输入顺序与表单选项目录相反，用来检验发起人和参数按序配对。
        var users = new[] { second, first };
        var labels = new[] { "blue", "green" };
        var userChoices = new { options = new[] { first, second } };
        var childForm = await PublishFormAsync([Field("subject", "text"), Field("score", "integer")]);
        var childVersion = await PublishDefinitionAsync(childForm, "approval", "review", "human.approval", new
        {
            nextNodeKeys = new[] { "end" },
            fieldPolicies = new { subject = "readOnly", score = "editable" },
            assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { reviewer } } } },
        });
        var parentForm = await PublishFormAsync([
            Field("people", "checkbox", userChoices), Field("labels", "checkbox", new { options = new[] { "green", "blue" } }),
            Field("actors", "checkbox", userChoices), Field("total", "integer"), Field("accepted", "switch"),
        ]);
        var parentVersion = await PublishDefinitionAsync(parentForm, "automation", "children", "process.subprocess", new
        {
            nextNodeKeys = new[] { "end" },
            fieldPolicies = new { people = "readOnly", labels = "readOnly", actors = "editable", total = "editable", accepted = "editable" },
            subprocessPolicy = new { definitionVersionId = childVersion, inputFields = new { }, outputFields = new { total = "score" } },
            multiInstancePolicy = new
            {
                modeKey = "parallel",
                source = new
                {
                    kindKey = "collection_field", itemTypeKey = "user", fieldKey = "people", maximumCount = 2,
                    itemSourceFieldKey = "labels", itemFieldKey = "subject",
                },
                requiredPercentage = 100, emptyModeKey = "reject", outputReducers = new { total = "sum" },
            },
            starterPolicy = new { source = new { kindKey = "item_user" }, resultFieldKey = "actors" },
            resultCallbackFieldKey = "accepted",
        });
        var started = await SendAsync(HttpMethod.Post, "/api/v1/workflow/instances", HttpStatusCode.Created, new
        {
            definitionVersionId = parentVersion,
            businessType = "native.workflow.multi",
            businessId = Guid.NewGuid().ToString("N"),
            initialValues = new { people = users, labels, actors = Array.Empty<Guid>(), total = 0, accepted = false },
            idempotencyKey = Guid.NewGuid().ToString("N"),
        });
        var root = started.GetProperty("id").GetGuid();

        await using DbConnection db = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connection)
            : new MySqlConnection(MySqlConnectionStringPolicy.Create(
                connection, MySqlGuidStorageMode.Binary16, allowUserVariables: false));
        var startSet = await db.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT StatusKey FROM fn_workflow_subprocess_set WHERE InstanceId = @root", new { root }, cancellationToken: token));
        Assert.AreEqual("preparing", startSet, "API 发起后应留下等待 Worker 推进的耐久集合。");

        await using var worker = await StartWorkerAsync();
        var workerLogPath = worker.LogFilePath;
        var active = await WaitForAsync(ReadActiveChildrenAsync, children => children.Length == 2, "两个子流程应同时待办");
        CollectionAssert.AreEqual(users, active.Select(child => child.StarterId).ToArray());
        CollectionAssert.AreEqual(labels, active.Select(child =>
        {
            using var input = JsonDocument.Parse(child.InputJson);
            return input.RootElement.GetProperty("subject").GetString();
        }).ToArray());
        Assert.AreNotEqual(active[0].ChildId, active[1].ChildId);

        var frozenSource = restartWorker ? await ReadSourceHashAsync() : null;
        if (restartWorker) Assert.IsFalse(string.IsNullOrWhiteSpace(frozenSource));

        if (interruption == WorkerInterruption.Crash)
        {
            // 两个子流程均已持久化，强制终止 Worker 后才提交两项审批。
            await worker.CrashAsync(token);
        }

        // 倒序批准，确认回填顺序由固化项序号决定，首个成功不会提前写回。
        await ApproveAsync(active[1].TodoId, 7);
        var acceptedBeforeRestart = interruption == WorkerInterruption.Crash ? 0 : 1;
        if (interruption != WorkerInterruption.Crash)
        {
            await WaitForAsync(ReadSucceededCountAsync, count => count == 1, "Worker 应先接纳一个成功项");
        }
        Assert.AreEqual(acceptedBeforeRestart, await ReadSucceededCountAsync());
        Assert.AreEqual("active", await ReadParentStatusAsync());
        var parentBefore = await ReadParentValuesAsync();
        Assert.AreEqual(0, parentBefore.GetProperty("total").GetInt32());
        Assert.IsFalse(parentBefore.GetProperty("accepted").GetBoolean());
        Assert.AreEqual(0, parentBefore.GetProperty("actors").GetArrayLength());
        Assert.AreEqual(active[0].TodoId, (await ReadActiveChildrenAsync()).Single().TodoId);

        if (interruption == WorkerInterruption.GracefulStop)
        {
            await worker.StopGracefullyAsync(TimeSpan.FromSeconds(30), token);
        }

        long? revisionBeforeWriteback = interruption is WorkerInterruption.DuringWriteback or WorkerInterruption.AfterWriteback
            ? await ReadFormRevisionAsync(db, root, token)
            : null;
        Guid? interruptedEndWorkId = null;
        if (interruption == WorkerInterruption.DuringWriteback && revisionBeforeWriteback is long originalRevision)
        {
            await InterruptWritebackAsync(provider, connection, root, originalRevision,
                () => ApproveAsync(active[0].TodoId, 5), worker, token);
            Assert.AreEqual("active", await ReadParentStatusAsync());
            Assert.AreEqual(2, await ReadSucceededCountAsync(), "回填中断不能撤销已提交的子项结果。");
            Assert.AreEqual(originalRevision, await ReadFormRevisionAsync(db, root, token), "中断的回填必须回滚表单版本。");
            Assert.IsTrue(JsonElement.DeepEquals(parentBefore, await ReadParentValuesAsync()), "中断的回填必须回滚父表单。");
            Assert.AreEqual(0, await CountWritebackAuditsAsync(db, root, token), "回滚不得留下成功回填审计。");
        }
        else if (interruption == WorkerInterruption.AfterWriteback && revisionBeforeWriteback is long originalRevisionAfterCrash)
        {
            var appliedRevision = originalRevisionAfterCrash + 1;
            await InterruptAfterWritebackAsync(provider, connection, root, appliedRevision,
                () => ApproveAsync(active[0].TodoId, 5), AssertCommittedBeforeEndAsync, worker, token);
            await AssertCommittedBeforeEndAsync();
            var unfinished = await ReadEndWorkAsync(db, root, token);
            Assert.IsTrue(unfinished.StatusKey is "pending" or "leased",
                $"强制终止后必须保留原结束节点续办，实际状态 {unfinished.StatusKey}。");
            Assert.AreEqual(appliedRevision, unfinished.InputFormRevision);
            interruptedEndWorkId = unfinished.Id;

            async Task AssertCommittedBeforeEndAsync()
            {
                // 独立的常规读取连接验证回填已提交，并且结束节点还没有执行。
                Assert.AreEqual("active", await ReadParentStatusAsync());
                Assert.AreEqual(2, await ReadSucceededCountAsync());
                Assert.AreEqual(appliedRevision, await ReadFormRevisionAsync(db, root, token));
                AssertFinalValues(await ReadParentValuesAsync());
                Assert.AreEqual(1, await CountWritebackAuditsAsync(db, root, token));
                Assert.AreEqual(0, await CountEndStepsAsync(db, root, token));
                Assert.AreEqual(0, await CountEndTransitionsAsync(db, root, token));
            }
        }
        else
        {
            await ApproveAsync(active[0].TodoId, 5);
        }

        if (interruption is WorkerInterruption.Crash or WorkerInterruption.GracefulStop)
        {
            // Worker 离线时 API 仍接纳审批，父流程要等下一进程消费子流程终态后才完成。
            Assert.AreEqual("active", await ReadParentStatusAsync());
            Assert.AreEqual(acceptedBeforeRestart, await ReadSucceededCountAsync());
            var offlineValues = await ReadParentValuesAsync();
            Assert.AreEqual(0, offlineValues.GetProperty("total").GetInt32());
            Assert.IsFalse(offlineValues.GetProperty("accepted").GetBoolean());
            Assert.AreEqual(0, offlineValues.GetProperty("actors").GetArrayLength());
        }

        await using var recoveredWorker = restartWorker ? await StartWorkerAsync() : null;
        if (recoveredWorker is not null) workerLogPath = recoveredWorker.LogFilePath;

        // 轮询只读取父流程状态。等回填事务提交后，再读取表单以免持续 JOIN 干扰并发写入。
        await WaitForAsync(ReadParentStatusAsync, status => status == "completed", "Worker 应归约结果并完成父流程");
        AssertFinalValues(await ReadParentValuesAsync());
        Assert.AreEqual(2, await ReadSucceededCountAsync());
        var completed = await SendAsync(HttpMethod.Get, $"/api/v1/workflow/instances/{root:D}", HttpStatusCode.OK);
        Assert.AreEqual("completed", completed.GetProperty("statusKey").GetString());

        await (recoveredWorker ?? worker).StopGracefullyAsync(TimeSpan.FromSeconds(30), token);
        if (revisionBeforeWriteback is long originalFormRevision)
        {
            Assert.AreEqual(originalFormRevision + 1, await ReadFormRevisionAsync(db, root, token), "恢复只能提交一次表单回填。");
            Assert.AreEqual(1, await CountWritebackAuditsAsync(db, root, token), "恢复只能留下一个成功回填审计。");
        }
        if (interruption == WorkerInterruption.DuringWriteback)
        {
            TestContext.WriteLine($"{provider} 原生 Worker 在已写入未提交的回填事务中被终止，回滚后只提交一次回填。");
        }
        if (interruptedEndWorkId is Guid workId)
        {
            var finished = await ReadEndWorkAsync(db, root, token);
            Assert.AreEqual(workId, finished.Id, "重启必须续办原结束节点工作项。");
            Assert.AreEqual("completed", finished.StatusKey);
            Assert.AreEqual(1, await CountEndTransitionsAsync(db, root, token), "结束节点只能写入一条执行轨迹。");
            TestContext.WriteLine($"{provider} 原生 Worker 在回填提交后、结束节点执行前被终止，重启后沿用原工作项且只执行一次结束节点。");
        }

        if (restartWorker)
        {
            Assert.AreEqual(frozenSource, await ReadSourceHashAsync(), "恢复必须使用初次固化的来源快照。");
            var links = (await db.QueryAsync<(Guid ItemId, Guid ChildId)>(new CommandDefinition("""
                SELECT Id, ChildInstanceId FROM fn_workflow_subprocess_item
                WHERE InstanceId = @root ORDER BY SequenceNo
                """, new { root }, cancellationToken: token))).ToArray();
            var childIds = active.Select(item => item.ChildId).ToArray();
            CollectionAssert.AreEqual(childIds, links.Select(link => link.ChildId).ToArray());
            var actualChildren = (await db.QueryAsync<Guid>(new CommandDefinition("""
                SELECT Id FROM fn_workflow_instance
                WHERE TenantScopeKey = 'host' AND BusinessType = @businessType AND BusinessId IN @businessIds
                """, new
            {
                businessType = WorkflowChildStartContext.BusinessType,
                businessIds = links.Select(link => link.ItemId.ToString("D")).ToArray(),
            }, cancellationToken: token))).ToArray();
            CollectionAssert.AreEquivalent(childIds, actualChildren, "恢复不得为现有调用项建立新的子实例。");
            Assert.AreEqual(1, await CountEndStepsAsync(db, root, token), "恢复后父流程只能执行一次结束节点。");
            TestContext.WriteLine($"{provider} 原生 Worker 以 {interruption} 模式中断后重启，父流程 {root:D} 回填 12，沿用原先创建的两个子流程实例。");
        }
        else
        {
            TestContext.WriteLine($"{provider} Native Workflow 完成 {root:D}，两个子流程成功，父流程回填分数 12 及按项排序的发起人。");
        }

        await api.StopGracefullyAsync(token);
        worker.AssertNoFatalMarkersInLogs();
        recoveredWorker?.AssertNoFatalMarkersInLogs();
        api.AssertNoFatalMarkersInLogs();

        void AssertFinalValues(JsonElement result)
        {
            Assert.AreEqual(12, result.GetProperty("total").GetInt32());
            Assert.IsTrue(result.GetProperty("accepted").GetBoolean());
            CollectionAssert.AreEqual(users, result.GetProperty("actors").EnumerateArray().Select(value => value.GetGuid()).ToArray());
        }

        Task<NativeWorkerProcessHost> StartWorkerAsync()
        {
            var settings = new Dictionary<string, string?> { ["Workflow:RecoveryWorker:PollMilliseconds"] = "250" };
            if (interruption == WorkerInterruption.AfterWriteback)
            {
                // 连接断开时数据库可能已提交领取语句，缩短测试租约以验证自然重领。
                settings["Workflow:RecoveryWorker:LeaseSeconds"] = "30";
                settings["Workflow:RecoveryWorker:RenewWhenRemainingSeconds"] = "10";
            }
            return NativeWorkerProcessHost.StartAsync(workerArtifact!, provider, connection,
                NativeAotTestTimeouts.ProcessStartup, token, additionalSettings: settings);
        }

        async Task<Guid> PublishFormAsync(object[] fields)
        {
            var form = await SendAsync(HttpMethod.Post, "/api/v1/workflow/forms", HttpStatusCode.Created, new
            {
                formKey = "native.multi." + Guid.NewGuid().ToString("N"),
                draft = new { schemaVersion = 1, adapterVersion = 1, sections = new[] { new { sectionKey = "main", fields } } },
            });
            var published = await SendAsync(HttpMethod.Post, $"/api/v1/workflow/forms/{form.GetProperty("id").GetGuid():D}/publish",
                HttpStatusCode.OK, new { expectedRevision = 1 });
            return published.GetProperty("id").GetGuid();
        }

        async Task<Guid> PublishDefinitionAsync(Guid form, string kind, string node, string type, object configuration)
        {
            var definition = await SendAsync(HttpMethod.Post, "/api/v1/workflow/definitions", HttpStatusCode.Created, new
            {
                definitionKey = "native.multi." + Guid.NewGuid().ToString("N"),
                draft = new
                {
                    schemaVersion = 1,
                    workflowKindKey = kind,
                    nodes = new[] { Node("start", "start", new { nextNodeKeys = new[] { node } }), Node(node, type, configuration), Node("end", "end", new { }) },
                },
            });
            var published = await SendAsync(HttpMethod.Post, $"/api/v1/workflow/definitions/{definition.GetProperty("id").GetGuid():D}/publish",
                HttpStatusCode.OK, new { expectedRevision = 1, formVersionId = form });
            return published.GetProperty("id").GetGuid();
        }

        async Task ApproveAsync(Guid todo, int score)
        {
            var path = $"/api/v1/workflow/todos/{todo:D}";
            var detail = await SendAsync(HttpMethod.Get, path, HttpStatusCode.OK);
            await SendAsync(HttpMethod.Post, path + "/approve", HttpStatusCode.OK, new
            {
                expectedRevision = detail.GetProperty("revision").GetInt64(),
                expectedFormRevision = detail.GetProperty("submissionRevision").GetInt64(),
                fieldPatch = new { score },
                idempotencyKey = Guid.NewGuid().ToString("N"),
            });
        }

        async Task<(Guid ChildId, Guid StarterId, Guid TodoId, string InputJson)[]> ReadActiveChildrenAsync()
        {
            // 分开读取已提交的调用项、子流程和待办，避免观察并行启动时跨表持有读锁。
            var items = await db.QueryAsync<(Guid ChildId, string InputJson)>(new CommandDefinition("""
                SELECT ChildInstanceId, InputJson
                FROM fn_workflow_subprocess_item
                WHERE InstanceId = @root AND ChildInstanceId IS NOT NULL AND StatusKey = 'running'
                ORDER BY SequenceNo
                """, new { root }, cancellationToken: token));
            var activeItems = new List<(Guid ChildId, Guid StarterId, Guid TodoId, string InputJson)>();
            foreach (var (childId, inputJson) in items)
            {
                var starter = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
                    "SELECT StartedById FROM fn_workflow_instance WHERE Id = @childId AND StatusKey = 'active'",
                    new { childId }, cancellationToken: token));
                if (starter is null) continue;

                var todo = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
                    "SELECT Id FROM fn_workflow_todo WHERE InstanceId = @childId AND StatusKey = 'active'",
                    new { childId }, cancellationToken: token));
                if (todo is not null) activeItems.Add((childId, starter.Value, todo.Value, inputJson));
            }

            return activeItems.ToArray();
        }

        Task<int> ReadSucceededCountAsync() => db.QuerySingleAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM fn_workflow_subprocess_item WHERE InstanceId = @root AND StatusKey = 'succeeded'",
            new { root }, cancellationToken: token));

        Task<string?> ReadSourceHashAsync() => db.QuerySingleAsync<string?>(new CommandDefinition(
            "SELECT SourceHash FROM fn_workflow_subprocess_set WHERE InstanceId = @root", new { root }, cancellationToken: token));

        Task<string> ReadParentStatusAsync() => db.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT StatusKey FROM fn_workflow_instance WHERE Id = @root", new { root }, cancellationToken: token));

        async Task<JsonElement> ReadParentValuesAsync()
        {
            var json = await db.QuerySingleAsync<string>(new CommandDefinition(
                "SELECT SubmissionJson FROM fn_workflow_form_submission WHERE InstanceId = @root",
                new { root }, cancellationToken: token));
            using var values = JsonDocument.Parse(json);
            return values.RootElement.Clone();
        }

        async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> done, string expectation)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (limit.Elapsed < TimeSpan.FromSeconds(75))
            {
                var value = await read();
                if (done(value)) return value;
                await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            }

            var state = await db.QuerySingleAsync<(string, string, string?)>(new CommandDefinition("""
                SELECT parent.StatusKey, execution.StatusKey, subprocess.ErrorCode
                FROM fn_workflow_instance parent
                JOIN fn_workflow_subprocess_set execution ON execution.InstanceId = parent.Id
                JOIN fn_workflow_subprocess_call subprocess ON subprocess.InstanceId = parent.Id
                WHERE parent.Id = @root
                """, new { root }, cancellationToken: token));
            throw new AssertFailedException($"{expectation}。父流程状态 {state.Item1}，集合状态 {state.Item2}，调用错误 {state.Item3}。API 日志 {api.LogFilePath}，Worker 日志 {workerLogPath}。");
        }
    }

    private static object Node(string key, string type, object config) => new { nodeKey = key, nodeTypeKey = type, nodeSchemaVersion = 1, config };
    private static object Field(string key, string type, object? constraints = null) =>
        new { fieldKey = key, fieldTypeKey = type, required = false, constraints = constraints ?? new { } };

    private enum WorkerInterruption
    {
        None,
        GracefulStop,
        Crash,
        DuringWriteback,
        AfterWriteback,
    }
}
