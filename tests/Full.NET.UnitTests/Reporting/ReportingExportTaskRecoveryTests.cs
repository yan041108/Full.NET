using Full.NET.UnitTests.TestInfrastructure;
using System.Security.Claims;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Reporting.Configuration;
using Full.NET.Modules.Reporting.Contracts;
using Full.NET.Modules.Reporting.Features.ManageExportTasks;
using Full.NET.Modules.Reporting.Persistence;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Reporting;

/// <summary>报表导出必须按租约恢复，上传成功后崩溃要绑定已有文件，取消不得写成失败。</summary>
[TestClass]
public sealed class ReportingExportTaskRecoveryTests
{
    /// <summary>上传已成功但任务仍 processing 时，恢复必须完成且不再生成工作簿。</summary>
    [TestMethod]
    public async Task Crash_after_upload_completes_from_existing_file_async()
    {
        var fixture = CreateFixture();
        var task = SeedProcessing(fixture, leaseExpired: true);
        var fileId = Guid.NewGuid();
        fixture.Files.ReadyFiles.Add(new TenantResourceFileReadyItem(fileId,
            ReportingExportOutputIdentity.BuildStorageFileName("report.xlsx", 1), fixture.Clock.UtcNow));

        var processed = await fixture.Runner.ProcessPendingAsync(CancellationToken.None);

        Assert.AreEqual(1, processed);
        Assert.AreEqual(0, fixture.GenerateCount);
        var stored = fixture.Store.Tasks[task.Id];
        Assert.AreEqual(ReportingExportTaskStatusKeys.Succeeded, stored.StatusKey);
        Assert.AreEqual(fileId, stored.OutputFileId);
        Assert.AreEqual(1, stored.RowCount);
        Assert.AreEqual("report.xlsx", stored.OutputFileName);
        Assert.IsNull(stored.LeaseId);
    }

    /// <summary>企业文件暂不可读取时保留任务，恢复后重新绑定原文件。</summary>
    [TestMethod]
    public async Task Unavailable_file_list_preserves_task_and_rebinds_existing_output_after_lease()
    {
        var fixture = CreateFixture();
        var task = SeedProcessing(fixture, leaseExpired: true);
        var fileId = Guid.NewGuid();
        fixture.Files.ReadyFiles.Add(new TenantResourceFileReadyItem(fileId,
            ReportingExportOutputIdentity.BuildStorageFileName("report.xlsx", 1), fixture.Clock.UtcNow));
        fixture.Files.ListUnavailable = true;

        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(1, fixture.Files.ListAttempts);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.IsNull(task.OutputFileId);
        Assert.IsNull(task.ErrorCode);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);
        Assert.IsNotNull(task.LeaseId);

        fixture.Files.ListUnavailable = false;
        fixture.Clock.Advance(TimeSpan.FromSeconds(301));
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(2, fixture.Files.ListAttempts);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Succeeded, task.StatusKey);
        Assert.AreEqual(fileId, task.OutputFileId);
        Assert.AreEqual(1, task.RowCount);
        Assert.AreEqual("report.xlsx", task.OutputFileName);
        Assert.IsNull(task.LeaseId);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Recovery_defers_ambiguous_files_and_uses_the_remaining_files_row_count()
    {
        var fixture = CreateFixture();
        var task = SeedProcessing(fixture, leaseExpired: true);
        var latestId = Guid.NewGuid();
        task.RowCount = 99;
        var older = new TenantResourceFileReadyItem(Guid.NewGuid(),
            ReportingExportOutputIdentity.BuildStorageFileName("older.xlsx", 7), fixture.Clock.UtcNow.AddMinutes(-1));
        fixture.Files.ReadyFiles.Add(older);
        fixture.Files.ReadyFiles.Add(new(latestId,
            ReportingExportOutputIdentity.BuildStorageFileName("latest.xlsx", 0), fixture.Clock.UtcNow));

        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.IsNull(task.OutputFileId);
        Assert.AreEqual(99, task.RowCount);
        Assert.HasCount(2, fixture.Files.ReadyFiles);

        // 归属核对后只剩唯一就绪文件，恢复应使用该文件绑定的行数。
        fixture.Files.ReadyFiles.Remove(older);
        fixture.Clock.Advance(TimeSpan.FromSeconds(301));
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Succeeded, task.StatusKey);
        Assert.AreEqual(latestId, task.OutputFileId);
        Assert.AreEqual(0, task.RowCount);
        Assert.AreEqual("latest.xlsx", task.OutputFileName);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Unrecognized_output_identity_does_not_guess_count_or_reupload()
    {
        var fixture = CreateFixture();
        var task = SeedProcessing(fixture, leaseExpired: true);
        fixture.Files.ReadyFiles.Add(new(Guid.NewGuid(), "reporting-rows-5001-report.xlsx", fixture.Clock.UtcNow));

        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.IsNull(task.OutputFileId);
        Assert.IsNull(task.ErrorCode);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);
        Assert.IsNotNull(task.LeaseId);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Completion_conflict_does_not_regenerate_an_existing_workbook(bool alreadyBound)
    {
        var fixture = CreateFixture();
        var task = SeedProcessing(fixture, leaseExpired: true);
        var originalFileId = Guid.NewGuid();
        if (alreadyBound)
        {
            task.OutputFileId = originalFileId;
            task.OutputFileName = "original.xlsx";
        }
        else
        {
            fixture.Files.ReadyFiles.Add(new(originalFileId,
                ReportingExportOutputIdentity.BuildStorageFileName("original.xlsx", 3), fixture.Clock.UtcNow));
        }
        fixture.Store.RejectSuccessWrites = true;

        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.AreEqual(alreadyBound ? originalFileId : (Guid?)null, task.OutputFileId);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);

        // 下一次有效领取继续使用原文件，并能正常提交。
        fixture.Store.RejectSuccessWrites = false;
        fixture.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Succeeded, task.StatusKey);
        Assert.AreEqual(originalFileId, task.OutputFileId);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(0, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Upload_error_with_pending_intent_waits_and_binds_the_confirmed_file()
    {
        var fixture = CreateFixture();
        var task = SeedQueued(fixture);
        fixture.Files.LeavePendingOnUpload = true;
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.IsNull(task.ErrorCode);

        fixture.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, task.StatusKey);
        Assert.AreEqual(1, fixture.GenerateCount);
        Assert.AreEqual(1, fixture.Files.UploadCount);

        var originalId = Guid.NewGuid();
        fixture.Files.Pending = false;
        fixture.Files.ReadyFiles.Add(new(originalId,
            ReportingExportOutputIdentity.BuildStorageFileName("report.xlsx", 1), fixture.Clock.UtcNow));
        fixture.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Succeeded, task.StatusKey);
        Assert.AreEqual(originalId, task.OutputFileId);
        Assert.AreEqual(1, fixture.GenerateCount);
        Assert.AreEqual(1, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Definitive_upload_rejection_without_an_intent_still_marks_the_task_failed()
    {
        var fixture = CreateFixture();
        var task = SeedQueued(fixture);
        fixture.Files.RejectUpload = true;
        Assert.AreEqual(1, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(ReportingExportTaskStatusKeys.Failed, task.StatusKey);
        Assert.IsNull(task.OutputFileId);
        Assert.AreEqual(1, fixture.Files.UploadCount);
    }

    [TestMethod]
    public void Output_identity_rejects_invalid_names_and_counts()
    {
        foreach (var value in new[]
        {
            "report.xlsx", "reporting-rows--report.xlsx", "reporting-rows--1-report.xlsx",
            "reporting-rows-5001-report.xlsx", "reporting-rows-1-../report.xlsx",
            "reporting-rows-1- report.xlsx", "reporting-rows-1-",
        })
            Assert.IsFalse(ReportingExportOutputIdentity.TryRead(value, out _, out _), value);
        Assert.ThrowsExactly<InvalidDataException>(() => ReportingExportOutputIdentity.BuildStorageFileName("report.xlsx", -1));
        Assert.ThrowsExactly<InvalidDataException>(() => ReportingExportOutputIdentity.BuildStorageFileName("../report.xlsx", 1));
        Assert.ThrowsExactly<InvalidDataException>(() => ReportingExportOutputIdentity.BuildStorageFileName(new string('a', 255), 1));
        var name = ReportingExportOutputIdentity.BuildStorageFileName("report.xlsx", 5000);
        Assert.IsTrue(ReportingExportOutputIdentity.TryRead(name, out var fileName, out var rowCount));
        Assert.AreEqual("report.xlsx", fileName);
        Assert.AreEqual(5000, rowCount);
    }

    /// <summary>有效租约禁止第二个 Worker 领取。</summary>
    [TestMethod]
    public async Task Active_lease_rejects_overlapping_claim_async()
    {
        var fixture = CreateFixture();
        SeedProcessing(fixture, leaseExpired: false);

        var processed = await fixture.Runner.ProcessPendingAsync(CancellationToken.None);

        Assert.AreEqual(0, processed);
        Assert.AreEqual(0, fixture.GenerateCount);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, fixture.Store.Tasks.Values.Single().StatusKey);
    }

    /// <summary>请求取消必须保留 processing。</summary>
    [TestMethod]
    public async Task Cancel_does_not_mark_failed_async()
    {
        var fixture = CreateFixture();
        SeedQueued(fixture);
        using var cts = new CancellationTokenSource();
        fixture.Workbook.GenerateAsync(
                Arg.Any<ReportingExportTaskRecord>(),
                Arg.Any<ClaimsPrincipal>(),
                Arg.Any<CancellationToken>())
            .Returns<Result<ReportingExportGeneratedFile>>(_ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => fixture.Runner.ProcessPendingAsync(cts.Token));

        var stored = fixture.Store.Tasks.Values.Single();
        Assert.AreEqual(ReportingExportTaskStatusKeys.Processing, stored.StatusKey);
        Assert.IsNull(stored.ErrorCode);
    }

    /// <summary>已经成功的任务不能被过期租约重领后再次生成。</summary>
    [TestMethod]
    public async Task Succeeded_task_is_not_regenerated_async()
    {
        var fixture = CreateFixture();
        var taskId = Guid.NewGuid();
        fixture.Store.Tasks[taskId] = CreateTask(
            fixture,
            taskId,
            ReportingExportTaskStatusKeys.Succeeded,
            outputFileId: Guid.NewGuid(),
            leaseId: null,
            leaseExpiresAtUtc: null);

        var processed = await fixture.Runner.ProcessPendingAsync(CancellationToken.None);

        Assert.AreEqual(0, processed);
        Assert.AreEqual(0, fixture.GenerateCount);
    }

    [TestMethod]
    public async Task Inactive_candidate_page_does_not_starve_next_active_tenant()
    {
        var fixture = CreateFixture();
        for (var i = 1; i <= 20; i++)
        {
            var tenantId = Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}");
            var id = Guid.NewGuid();
            fixture.Store.Tasks[id] = CreateTask(fixture, id, ReportingExportTaskStatusKeys.Queued, null, null, null, tenantId);
        }
        var activeId = Guid.NewGuid(); fixture.Store.Tasks[activeId] = CreateTask(fixture, activeId, ReportingExportTaskStatusKeys.Queued, null, null, null);
        Assert.AreEqual(0, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.IsGreaterThan(0, await fixture.Runner.ProcessPendingAsync(CancellationToken.None));
        Assert.AreEqual(20, fixture.Store.Tasks.Values.Count(task => task.TenantId != fixture.TenantId));
    }

    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 0)]
    [DataRow(3, 1)]
    public async Task Revocation_before_query_upload_or_completion_never_exposes_ready_output(int denyAt, int expectedUploads)
    {
        var fixture = CreateFixture(new StageAuthority(denyAt)); var task = SeedQueued(fixture);
        await fixture.Runner.ProcessPendingAsync(CancellationToken.None);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Failed, task.StatusKey);
        Assert.AreEqual(ReportingErrorCodes.ExportAuthorityDenied, task.ErrorCode);
        Assert.IsNull(task.OutputFileId); Assert.AreEqual(expectedUploads, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Revocation_prevents_recovery_from_attaching_an_existing_uploaded_file()
    {
        var fixture = CreateFixture(new StageAuthority(2)); var task = SeedProcessing(fixture, true);
        fixture.Files.ReadyFiles.Add(new(Guid.NewGuid(),
            ReportingExportOutputIdentity.BuildStorageFileName("sensitive.xlsx", 1), fixture.Clock.UtcNow));
        await fixture.Runner.ProcessPendingAsync(CancellationToken.None);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Failed, task.StatusKey); Assert.IsNull(task.OutputFileId);
        Assert.AreEqual(0, fixture.GenerateCount); Assert.AreEqual(0, fixture.Files.UploadCount);
    }

    [TestMethod]
    public async Task Request_owned_execution_does_not_expand_frozen_column_permissions()
    {
        var fixture = CreateFixture(); var task = SeedQueued(fixture);
        fixture.CurrentTenant.SetTenant(new TenantContext(fixture.TenantId, "acme", "Acme"));
        var identity = new ClaimsIdentity("new-session"); identity.AddClaim(new("permission", ReportingExecutionPermissions.ColumnSchemaName));
        await fixture.Runner.RunOwnedAsync(task.Id, new(identity), CancellationToken.None);
        await fixture.Workbook.Received(1).GenerateAsync(task,
            Arg.Is<ClaimsPrincipal>(actor => actor != null && !actor.Claims.Any(claim => claim.Value == ReportingExecutionPermissions.ColumnSchemaName)), Arg.Any<CancellationToken>());
    }

    private sealed class StageAuthority(int denyAt) : IReportingExportTaskAuthority
    {
        private int calls;
        public Task<Error?> ValidateAsync(ReportingExportTaskRecord task, CancellationToken token) =>
            Task.FromResult(++calls >= denyAt ? ReportingExportTaskAuthority.Denied() : null);
    }

    private static Fixture CreateFixture(IReportingExportTaskAuthority? authority = null)
    {
        var tenantId = Guid.NewGuid();
        var tenant = new TenantContext(tenantId, "acme", "Acme");
        var currentTenant = new CurrentTenantAccessor();
        var store = new ExportTaskStore(currentTenant);
        var workbook = Substitute.For<IReportingExportWorkbookSource>();
        var generateCount = 0;
        workbook.GenerateAsync(Arg.Any<ReportingExportTaskRecord>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                generateCount++;
                return Result<ReportingExportGeneratedFile>.Success(
                    new ReportingExportGeneratedFile(1, "report.xlsx", [1, 2, 3]));
            });
        var resolver = Substitute.For<IActiveTenantContextResolver>();
        resolver.ResolveActiveByIdAsync(tenantId, Arg.Any<CancellationToken>()).Returns(tenant);
        var clock = new MutableClock(new DateTimeOffset(2026, 9, 7, 12, 0, 0, TimeSpan.Zero));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.NewGuid());
        var files = new FakeFileStore();
        var options = new ReportingExportOptions { ExecutionEnabled = true, BatchSize = 20, LeaseSeconds = 300, PollSeconds = 15 };
        var runner = new ReportingExportTaskRunner(
            store,
            store,
            new DapperCommandTransaction(new RecordingDbTransactionCoordinator()),
            files,
            files,
            workbook,
            authority ?? new LeaseOnlyAuthority(),
            resolver,
            currentTenant,
            clock,
            ids,
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            new OptionsMonitorStub<ReportingExportOptions>(options), new PendingTenantScanState(), new LeaseTestScopeFactory(resolver, store),
            new DatabaseAdmissionPriorityScope());
        return new Fixture(store, runner, workbook, files, clock, tenantId, () => generateCount, currentTenant);
    }

    private static ReportingExportTaskRecord SeedQueued(Fixture fixture) =>
        Seed(fixture, ReportingExportTaskStatusKeys.Queued, leaseExpired: true);

    // 这些用例只验证领取与租约；真实会话和发布授权由双库 API/Worker 场景验证。
    private sealed class LeaseOnlyAuthority : IReportingExportTaskAuthority
    {
        public Task<Error?> ValidateAsync(ReportingExportTaskRecord task, CancellationToken token) => Task.FromResult<Error?>(null);
    }

    private static ReportingExportTaskRecord SeedProcessing(Fixture fixture, bool leaseExpired) =>
        Seed(fixture, ReportingExportTaskStatusKeys.Processing, leaseExpired);

    private static ReportingExportTaskRecord Seed(Fixture fixture, string statusKey, bool leaseExpired)
    {
        var taskId = Guid.NewGuid();
        var record = CreateTask(
            fixture,
            taskId,
            statusKey,
            outputFileId: null,
            leaseId: statusKey == ReportingExportTaskStatusKeys.Queued ? null : Guid.NewGuid(),
            leaseExpiresAtUtc: statusKey == ReportingExportTaskStatusKeys.Queued
                ? null
                : (leaseExpired ? fixture.Clock.UtcNow.AddMinutes(-1) : fixture.Clock.UtcNow.AddMinutes(5)));
        fixture.Store.Tasks[taskId] = record;
        return record;
    }

    private static ReportingExportTaskRecord CreateTask(
        Fixture fixture,
        Guid taskId,
        string statusKey,
        Guid? outputFileId,
        Guid? leaseId,
        DateTimeOffset? leaseExpiresAtUtc, Guid? tenantId = null) =>
        new()
        {
            Id = taskId,
            TenantId = tenantId ?? fixture.TenantId,
            DefinitionId = Guid.NewGuid(),
            VersionNumber = 1,
            DefinitionKey = "demo",
            DefinitionName = "Demo",
            FormatKey = ReportingExportFormatKeys.Excel,
            ParametersJson = "[]",
            StatusKey = statusKey,
            OutputFileId = outputFileId,
            OutputFileName = outputFileId is null ? null : "report.xlsx",
            RequestedByUserId = Guid.NewGuid(),
            CreatedAtUtc = fixture.Clock.UtcNow.AddMinutes(-10),
            LeaseId = leaseId,
            LeaseExpiresAtUtc = leaseExpiresAtUtc,
            ActorPermissionCodesJson = """["reporting.executions.run"]""",
            Version = 1,
        };

    private sealed class Fixture(
        ExportTaskStore store,
        ReportingExportTaskRunner runner,
        IReportingExportWorkbookSource workbook,
        FakeFileStore files,
        MutableClock clock,
        Guid tenantId,
        Func<int> generateCount,
        CurrentTenantAccessor currentTenant)
    {
        public ExportTaskStore Store { get; } = store;
        public ReportingExportTaskRunner Runner { get; } = runner;
        public IReportingExportWorkbookSource Workbook { get; } = workbook;
        public FakeFileStore Files { get; } = files;
        public MutableClock Clock { get; } = clock;
        public Guid TenantId { get; } = tenantId;
        public int GenerateCount => generateCount();
        public CurrentTenantAccessor CurrentTenant => currentTenant;
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = utcNow;
        public void Advance(TimeSpan duration) => UtcNow += duration;
    }

    private sealed class OptionsMonitorStub<T>(T current) : IOptionsMonitor<T>
        where T : class
    {
        public T CurrentValue { get; } = current;
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class FakeFileStore : ITenantResourceFileStore, ITenantResourcePendingUploadReader
    {
        public int UploadCount { get; private set; }
        public int ListAttempts { get; private set; }
        public bool ListUnavailable { get; set; }
        public bool LeavePendingOnUpload { get; set; }
        public bool RejectUpload { get; set; }
        public bool Pending { get; set; }
        public List<TenantResourceFileReadyItem> ReadyFiles { get; } = [];

        public Task<Result<TenantResourceFileReference>> UploadAsync(
            string ownerModuleKey, Guid resourceId, Guid actorUserId, string originalFileName,
            string contentType, Stream content, long contentLength, CancellationToken cancellationToken = default)
        {
            UploadCount++;
            if (LeavePendingOnUpload || RejectUpload)
            {
                Pending = LeavePendingOnUpload;
                return Task.FromResult(Result<TenantResourceFileReference>.Failure(
                    new Error("files.storage_quota_exceeded", "Upload quota confirmation failed.", ErrorType.Conflict)));
            }
            return Task.FromResult(Result<TenantResourceFileReference>.Success(new(Guid.NewGuid(), contentLength, "hash")));
        }

        public Task<bool> HasPendingUploadAsync(string ownerModuleKey, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pending);

        public Task<Result<TenantResourceFileContent>> OpenReadyContentAsync(
            string ownerModuleKey, Guid resourceId, Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<TenantResourceFileContent>.Failure(
                new Error("files.not_found", "not found", ErrorType.NotFound)));

        public Task<IReadOnlyList<TenantResourceFileReadyItem>> ListReadyAsync(
            string ownerModuleKey, Guid resourceId, CancellationToken cancellationToken = default)
        {
            ListAttempts++;
            if (ListUnavailable) throw new TenantResourceFileUnavailableException();
            return Task.FromResult<IReadOnlyList<TenantResourceFileReadyItem>>(ReadyFiles);
        }

        public Task ReleaseAsync(string ownerModuleKey, Guid resourceId, Guid fileId,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ExportTaskStore(ICurrentTenant tenant) : IQueryExecutor, ICommandExecutor
    {
        public Dictionary<Guid, ReportingExportTaskRecord> Tasks { get; } = [];
        public bool RejectSuccessWrites { get; set; }

        public Task<T?> QuerySingleOrDefaultAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            SqlScopeGuard.Validate(statement, tenant);
            var values = Params(parameters);
            if ((statement.Name == ReportingExportTaskSql.FindById.Name
                    || statement.Name == ReportingExportTaskSql.FindByIdSqlServer.Name)
                && Tasks.TryGetValue((Guid)values["Id"]!, out var task))
            {
                return Task.FromResult((T?)(object)task);
            }

            return Task.FromResult(default(T));
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            SqlScopeGuard.Validate(statement, tenant);
            var values = Params(parameters);
            var now = values.TryGetValue("Now", out var nowValue) && nowValue is DateTimeOffset stamp
                ? stamp
                : DateTimeOffset.UtcNow;
            if (statement.Name == ReportingExportTaskSql.ListPendingTenantIdsSqlServer.Name)
            {
                var tenants = Tasks.Values.Where(task => IsClaimable(task, now))
                    .Select(task => task.TenantId).Distinct()
                    .OrderBy(id => new System.Data.SqlTypes.SqlGuid(id))
                    .Where(id => values.GetValueOrDefault("AfterTenantId") is not Guid after
                        || new System.Data.SqlTypes.SqlGuid(id).CompareTo(new System.Data.SqlTypes.SqlGuid(after)) > 0)
                    .Take((int)values["BatchSize"]!).Cast<T>().ToArray();
                return Task.FromResult<IReadOnlyList<T>>(tenants);
            }

            if (statement.Name is "reporting.export_task.claim.sqlserver"
                or "reporting.export_task.claim_by_id.sqlserver")
            {
                Guid? requiredId = values.TryGetValue("Id", out var idValue) && idValue is Guid guid ? guid : null;
                var claimed = ClaimOne(now, (Guid)values["LeaseId"]!, (DateTimeOffset)values["LeaseExpiresAtUtc"]!, requiredId);
                return Task.FromResult<IReadOnlyList<T>>(claimed is null ? [] : [(T)(object)claimed]);
            }

            return Task.FromResult<IReadOnlyList<T>>([]);
        }

        public Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            SqlScopeGuard.Validate(statement, tenant);
            var values = Params(parameters);
            if (!Tasks.TryGetValue((Guid)values["Id"]!, out var current))
            {
                return Task.FromResult(0);
            }

            if (current.LeaseId != (Guid?)values["LeaseId"]
                || !string.Equals(current.StatusKey, ReportingExportTaskStatusKeys.Processing, StringComparison.Ordinal))
            {
                return Task.FromResult(0);
            }

            if (current.LeaseExpiresAtUtc <= (DateTimeOffset)values["NowUtc"]!) return Task.FromResult(0);
            if (statement.Name == ReportingExportTaskSql.RenewExecutionLease.Name)
            {
                current.LeaseExpiresAtUtc = (DateTimeOffset)values["LeaseExpiresAtUtc"]!;
                return Task.FromResult(1);
            }

            if (statement.Name == ReportingExportTaskSql.CompleteSucceeded.Name
                || statement.Name == ReportingExportTaskSql.CompleteSucceededSqlServer.Name)
            {
                if (RejectSuccessWrites) return Task.FromResult(0);
                current.StatusKey = ReportingExportTaskStatusKeys.Succeeded;
                current.OutputFileId = (Guid)values["OutputFileId"]!;
                current.OutputFileName = values["OutputFileName"] as string;
                current.RowCount = (int)values["RowCount"]!;
                current.CompletedAtUtc = values["CompletedAtUtc"] as DateTimeOffset?;
                current.LeaseId = null;
                current.LeaseExpiresAtUtc = null;
                current.Version++;
                return Task.FromResult(1);
            }

            if (statement.Name == ReportingExportTaskSql.CompleteFailed.Name
                || statement.Name == ReportingExportTaskSql.CompleteFailedSqlServer.Name)
            {
                current.StatusKey = ReportingExportTaskStatusKeys.Failed;
                current.ErrorCode = values["ErrorCode"] as string;
                current.ErrorMessage = values["ErrorMessage"] as string;
                current.CompletedAtUtc = values["CompletedAtUtc"] as DateTimeOffset?;
                current.LeaseId = null;
                current.LeaseExpiresAtUtc = null;
                current.Version++;
                return Task.FromResult(1);
            }

            return Task.FromResult(0);
        }

        private ReportingExportTaskRecord? ClaimOne(
            DateTimeOffset now,
            Guid leaseId,
            DateTimeOffset leaseExpiresAtUtc,
            Guid? requiredId)
        {
            var candidate = Tasks.Values
                .Where(task => (requiredId is null || task.Id == requiredId) && IsClaimable(task, now))
                .OrderBy(task => task.CreatedAtUtc)
                .ThenBy(task => task.Id)
                .FirstOrDefault();
            if (candidate is null)
            {
                return null;
            }

            candidate.StatusKey = ReportingExportTaskStatusKeys.Processing;
            candidate.LeaseId = leaseId;
            candidate.LeaseExpiresAtUtc = leaseExpiresAtUtc;
            candidate.Version++;
            return candidate;
        }

        private static bool IsClaimable(ReportingExportTaskRecord task, DateTimeOffset now) =>
            task.StatusKey == ReportingExportTaskStatusKeys.Queued
            || (task.StatusKey == ReportingExportTaskStatusKeys.Processing
                && (task.LeaseExpiresAtUtc is null || task.LeaseExpiresAtUtc <= now));

        private static IReadOnlyDictionary<string, object?> Params(object? parameters) =>
            parameters as IReadOnlyDictionary<string, object?>
            ?? throw new InvalidOperationException("Named SQL parameters are required.");
    }
}
