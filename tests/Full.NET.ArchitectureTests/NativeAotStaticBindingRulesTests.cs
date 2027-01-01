using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Full.NET.ArchitectureTests;

/// <summary>
/// 防止 Hosting/Caching/Messaging 在 API 闭包中回退到不可静态分析的配置绑定与 JSON 序列化路径。
/// </summary>
[TestClass]
public sealed class NativeAotStaticBindingRulesTests
{
    [TestMethod]
    [DataRow("Workflow", "WorkflowInstanceListRecord", "Features/ManageInstances/WorkflowInstanceQueryService.cs")]
    [DataRow("Workflow", "WorkflowTodoListRecord", "Features/ManageMyTodos/WorkflowTodoQueryService.cs")]
    [DataRow("Settings", "SettingsDomainAuditDiffRecord", "Auditing/SettingsDomainAuditChangeDiffReader.cs")]
    [DataRow("Identity", "WorkflowRoleListRow", "Workflow/WorkflowRoleMemberDirectory.cs")]
    [DataRow("Identity", "WorkflowRoleMemberRow", "Workflow/WorkflowRoleMemberDirectory.cs")]
    [DataRow("Organization", "WorkflowOrganizationUnitListRow", "TenantUnits/WorkflowOrganizationAssigneeDirectory.cs")]
    [DataRow("Organization", "WorkflowOrganizationAssigneeMemberRow", "TenantUnits/WorkflowOrganizationAssigneeDirectory.cs")]
    [DataRow("Organization", "OrganizationMembershipRecord", "HostDashboard/TenantOrganizationUserMembershipReader.cs")]
    [DataRow("Organization", "OrganizationUserUnitListRow", "Features/HostUserManagementReference/HostUserManagementReferenceService.cs")]
    [DataRow("Notifications", "DingTalkApprovalSyncRecord", "Features/ManageDingTalkApprovalSync/DingTalkApprovalSyncService.cs")]
    [DataRow("Notifications", "WeChatMiniProgramBindingRecord", "Features/ManageWeChatMiniProgramBindings/WeChatMiniProgramBindingService.cs")]
    [DataRow("Notifications", "WeChatMiniProgramSubscriptionRecord", "Features/ManageWeChatMiniProgramBindings/WeChatMiniProgramBindingService.cs")]
    [DataRow("Tenancy", "OutstandingReservationRow", "Features/ReconcileQuotaReservationMetricIds/TenantQuotaMetricIdReconciliationService.cs")]
    [DataRow("Tenancy", "TenantQuotaUsageBaselineRecord", "Features/ReconcileQuotaUsageBaseline/TenantQuotaUsageBaselineService.cs")]
    public void ManagementReadProjection_HasStaticMaterializer(string module, string row, string query)
    {
        var directory = Path.Combine(ArchitectureRepositoryRoot.Find(), "src", "Modules", $"Full.NET.Modules.{module}");
        var source = File.ReadAllText(Path.Combine(directory, query.Replace('/', Path.DirectorySeparatorChar)));
        // 单结果查询走 QueryAsync；QueryMultiple 同一往返用 ReadAsync 物化当前页，二者都是真实可达路径。
        Assert.IsTrue(
            source.Contains($"QueryAsync<{row}>", StringComparison.Ordinal)
            || source.Contains($"ReadAsync<{row}>", StringComparison.Ordinal),
            "回归必须对应真实可达查询，不能以未使用的类型通过。");
        var contributor = File.ReadAllText(Path.Combine(directory, "Persistence", $"{module}DapperAotMaterializerContributor.cs"));
        StringAssert.Contains(contributor, $"registrar.Register<{row}>", $"原生管理查询必须静态注册：{module}.{row}");
    }

    [TestMethod]
    public void ReportingModule_RegistersEveryQueriedRowMaterializer()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(root, "src", "Modules", "Full.NET.Modules.Reporting");
        var contributor = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence",
            "ReportingDapperAotMaterializerContributor.cs"));
        var queriedRows = Directory.EnumerateFiles(Path.Combine(moduleDirectory, "Features"), "*.cs",
                SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file),
                @"Query(?:SingleOrDefault)?Async<(Reporting\w+Record)>", RegexOptions.CultureInvariant)
                .Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        Assert.IsTrue(queriedRows.Length > 0, "必须发现 Reporting 真实查询结果，不能以空扫描通过。");
        foreach (var row in queriedRows)
            StringAssert.Contains(contributor, $"registrar.Register<{row}>",
                $"Reporting 原生查询结果必须在请求前静态注册：{row}");
    }

    private static readonly string[] WatchedRelativePaths =
    [
        "src/BuildingBlocks/Full.NET.Hosting",
        "src/BuildingBlocks/Full.NET.Caching.Fusion",
        "src/BuildingBlocks/Full.NET.Messaging.Abstractions",
        "src/BuildingBlocks/Full.NET.Realtime.SignalR",
    ];

    private static readonly string[] ForbiddenBindingPatterns =
    [
        ".Bind(configuration.GetSection(",
        ".Bind(builder.Configuration.GetSection(",
        ").Bind(options)",
        ").Bind(cacheOptions)",
        ").Bind(loggingOptions)",
        "ConfigurationBinder.Bind(",
    ];

    [TestMethod]
    public void HostingCachingMessaging_AvoidDynamicConfigurationBinding()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var offenders = WatchedRelativePaths
            .SelectMany(relativePath => Directory.EnumerateFiles(
                Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)),
                "*.cs",
                SearchOption.AllDirectories))
            .Select(path => new
            {
                Path = Path.GetRelativePath(root, path),
                Content = File.ReadAllText(path),
            })
            .Where(file => ForbiddenBindingPatterns.Any(pattern =>
                file.Content.Contains(pattern, StringComparison.Ordinal)))
            .Select(file => file.Path)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Hosting/Caching/Messaging/Realtime 必须使用 BindConfiguration 或源生成 Get<T>，"
                + $"禁止动态 Bind：{string.Join(", ", offenders)}");
    }

    [TestMethod]
    public void CdcDeliveryPosition_UsesSourceGeneratedJsonContext()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var path = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Messaging.Abstractions",
            "CdcDeliveryPosition.cs");
        var source = File.ReadAllText(path);

        StringAssert.Contains(source, "MessagingJsonSerializerContext.Default");
        Assert.IsFalse(
            source.Contains("JsonSerializerOptions", StringComparison.Ordinal),
            "CDC 位点 JSON 不得保留运行期 JsonSerializerOptions。");
        Assert.IsFalse(
            source.Contains("JsonSerializer.Serialize<T>", StringComparison.Ordinal),
            "CDC 位点序列化必须显式传入 JsonTypeInfo。");
    }

    [TestMethod]
    public void FullNetNotificationHub_DoesNotUseTypedClientProxy()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var path = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Realtime.SignalR",
            "FullNetNotificationHub.cs");
        var source = File.ReadAllText(path);

        Assert.IsFalse(
            source.Contains("Hub<IFullNetNotificationClient>", StringComparison.Ordinal),
            "Native AOT 路径禁止 Hub<T> 动态代理。");
        StringAssert.Contains(source, ": Hub");
    }

    [TestMethod]
    public void RealtimeSignalR_UsesSourceGeneratedJsonContext()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var extensionsPath = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Realtime.SignalR",
            "ServiceCollectionExtensions.cs");
        var extensionsSource = File.ReadAllText(extensionsPath);

        StringAssert.Contains(
            extensionsSource,
            "RealtimeJsonSerializerContext.Default");
        StringAssert.Contains(
            extensionsSource,
            "ConfigureHttpJsonOptions");
        Assert.IsFalse(
            extensionsSource.Contains("AddMessagePackProtocol", StringComparison.Ordinal),
            "SignalR 已统一 JSON 协议，不得注册 MessagePack Hub 协议。");
    }

    [TestMethod]
    public void FusionCacheL2_UsesSourceGeneratedJsonContext()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var serializerPath = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Caching.Fusion",
            "Serialization",
            "FullNetFusionCacheJsonSerializer.cs");
        var settingsContextPath = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Settings",
            "Serialization",
            "SettingsJsonSerializerContext.cs");
        var tenancyContextPath = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Tenancy",
            "Serialization",
            "TenancyJsonSerializerContext.cs");
        var extensionsPath = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Caching.Fusion",
            "ServiceCollectionExtensions.cs");

        var serializerSource = File.ReadAllText(serializerPath);
        var settingsContextSource = File.ReadAllText(settingsContextPath);
        var tenancyContextSource = File.ReadAllText(tenancyContextPath);
        var extensionsSource = File.ReadAllText(extensionsPath);

        StringAssert.Contains(serializerSource, "ICacheJsonTypeInfoContributor");
        Assert.DoesNotContain("TenantResolutionCacheEntry", tenancyContextSource);
        StringAssert.Contains(settingsContextSource, "GridPreferenceResponse");
        StringAssert.Contains(settingsContextSource, "DiagnosticPolicyDocument");
        StringAssert.Contains(
            extensionsSource,
            "WithSerializer(serviceProvider =>");
        Assert.IsFalse(
            extensionsSource.Contains(
                "#if FULLNET_AOT_COMPILE",
                StringComparison.Ordinal)
                && extensionsSource.Contains(
                    ".AsHybridCache();",
                    StringComparison.Ordinal)
                && !extensionsSource.Contains(
                    "TryWithRegisteredDistributedCache()",
                    StringComparison.Ordinal),
            "Native AOT 缓存路径必须保留 Redis L2 与 Backplane 注册。");
    }

    [TestMethod]
    public void AccessSessionValidator_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var path = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Identity",
            "Security",
            "AccessSessionValidator.cs");
        var source = File.ReadAllText(path);

        Assert.IsFalse(
            source.Contains("new { SessionId", StringComparison.Ordinal),
            "JWT 验证发生在所有受保护 Endpoint 之前，会话查询参数必须使用 Native AOT 可静态执行的参数容器。");
        StringAssert.Contains(source, "IReadOnlyDictionary<string, object?>");
    }

    [TestMethod]
    public void ModuleValidationBehaviors_UseClosedGenericRegistrations()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleRoot = Path.Combine(root, "src", "Modules");
        var offenders = Directory.EnumerateFiles(
                moduleRoot,
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains(
                "AddFullNetFluentValidation();",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT 模块必须为有校验器的消息注册闭合 Behavior，避免 DI 在运行时创建未保留元数据的泛型数组："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void DomainAuditWriters_UseAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleRoot = Path.Combine(root, "src", "Modules");
        var offenders = Directory.EnumerateFiles(
                moduleRoot,
                "*DomainAuditWriter.cs",
                SearchOption.AllDirectories)
            .Where(path => !File.ReadAllText(path).Contains(
                "IReadOnlyDictionary<string, object?>",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT 域内审计写入必须使用静态 SQL 参数容器："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void HostFileServices_UseAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var path = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Files",
            "Features",
            "ManageHostFiles",
            "HostFileManagementService.cs");
        var source = File.ReadAllText(path);

        StringAssert.Contains(source, "IReadOnlyDictionary<string, object?>");
        Assert.IsFalse(
            source.Contains("HostFileSql.Insert,\n                                new", StringComparison.Ordinal)
            || source.Contains("HostFileSql.ClaimPublication,\n                                new", StringComparison.Ordinal)
            || source.Contains("HostFileSql.MarkReady,\n                                    new", StringComparison.Ordinal)
            || source.Contains("HostFileSql.SoftDelete,\n                new", StringComparison.Ordinal),
            "Native AOT 文件状态机 SQL 不得使用匿名参数。");

        var queryPath = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Files",
            "Features",
            "ManageHostFiles",
            "HostFileQueryService.cs");
        var querySource = File.ReadAllText(queryPath);

        StringAssert.Contains(querySource, "Dictionary<string, object?>");
        Assert.IsFalse(
            querySource.Contains("new {", StringComparison.Ordinal),
            "Native AOT 文件查询 SQL 不得使用匿名参数。");

        var filesSources = Directory
            .EnumerateFiles(
                Path.Combine(root, "src", "Modules", "Full.NET.Modules.Files"),
                "*.cs",
                SearchOption.AllDirectories)
            .Select(path => new
            {
                Path = Path.GetRelativePath(root, path),
                Source = File.ReadAllText(path),
            })
            .ToArray();
        var offenders = filesSources
            .Where(file => ContainsAnonymousSqlParameterObject(file.Source))
            .Select(file => file.Path)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        Assert.HasCount(
            0,
            offenders,
            "Native AOT Files 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void MessagingAuditSchema_AllowsRequestedReplayOutcome()
    {
        var root = ArchitectureRepositoryRoot.Find();
        foreach (var provider in new[] { "SqlServer", "MySql" })
        {
            var path = Path.Combine(
                root,
                "src",
                "BuildingBlocks",
                "Full.NET.Migrations.DbUp",
                "Migrations",
                provider,
                "100_MessagingDomainAuditRequestedOutcome.sql");
            var source = File.ReadAllText(path);

            StringAssert.Contains(
                source,
                "Outcome IN ('requested', 'success', 'failure')");
        }
    }

    [TestMethod]
    public void ApiNativeAot_PreservesConfluentKafkaLinuxNativeMethods()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var hostDirectory = Path.Combine(root, "src", "Hosts", "Full.NET.Host.Api");
        var projectSource = File.ReadAllText(Path.Combine(hostDirectory, "Full.NET.Host.Api.csproj"));
        var rootsSource = File.ReadAllText(Path.Combine(hostDirectory, "NativeAotRoots.xml"));

        StringAssert.Contains(projectSource, "<RdXmlFile Include=\"NativeAotRoots.xml\" />");
        foreach (var nativeMethodsType in new[]
                 {
                     "Confluent.Kafka.Impl.NativeMethods.NativeMethods",
                     "Confluent.Kafka.Impl.NativeMethods.NativeMethods_Centos8",
                     "Confluent.Kafka.Impl.NativeMethods.NativeMethods_Alpine",
                 })
        {
            StringAssert.Contains(rootsSource, $"<Type Name=\"{nativeMethodsType}\" Dynamic=\"Required All\" />");
        }
    }

    [TestMethod]
    public void FilesModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(root, "src", "Modules", "Full.NET.Modules.Files");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "FilesModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "FilesDapperAotMaterializerContributor.cs"));

        StringAssert.Contains(moduleSource, "FilesDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "TenantResourceFileRecord",
                     "TenantResourceFileReadyRecord",
                     "TenantResourceFileReconciliationRecord",
                     "HostFileListRecord",
                     "HostFileDetailRecord",
                     "HostFolderRecord",
                     "DeletedHostFileBlobRecord",
                     "PendingHostFileRecord",
                     "HostFileReferenceClaimRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }
    }

    [TestMethod]
    public void EventStreamOwnershipGate_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var source = File.ReadAllText(Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper",
            "Outbox",
            "DapperEventStreamOwnershipGate.cs"));

        StringAssert.Contains(source, "IReadOnlyDictionary<string, object?>");
        Assert.IsFalse(
            source.Contains("new {", StringComparison.Ordinal),
            "Native AOT 事件流所有权门禁不得使用匿名参数。");
    }

    [TestMethod]
    public void EventStreamOwnershipStore_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var source = File.ReadAllText(Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Messaging",
            "Persistence",
            "EventStreamOwnershipStore.cs"));

        Assert.IsFalse(
            source.Contains("new {", StringComparison.Ordinal),
            "Native AOT 事件流所有权存储不得使用匿名 SQL 参数。");
    }

    [TestMethod]
    public void HostUserDirectory_FindActiveHostUser_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var source = File.ReadAllText(Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Identity",
            "HostUsers",
            "HostUserDirectory.cs"));

        var findActiveIndex = source.IndexOf(
            "FindActiveHostUserAsync",
            StringComparison.Ordinal);
        Assert.IsTrue(findActiveIndex >= 0, "未找到 FindActiveHostUserAsync。");
        var methodOpen = source.IndexOf('{', findActiveIndex);
        Assert.IsTrue(methodOpen > findActiveIndex, "未找到 FindActiveHostUserAsync 方法体。");
        var methodClose = source.LastIndexOf('}');
        var findActiveBody = source[methodOpen..methodClose];
        Assert.IsFalse(
            findActiveBody.Contains("new {", StringComparison.Ordinal),
            "Native AOT Host 用户活动校验不得使用匿名 SQL 参数。");
        StringAssert.Contains(findActiveBody, "Dictionary<string, object?>");
        StringAssert.Contains(findActiveBody, "[\"UserId\"]");
    }

    [TestMethod]
    /// <summary>
    /// 验证 Native AOT 标量读取器同时闭包可空类型与跨数据库时间类型转换。
    /// </summary>
    public void DapperNativeAotScalarReader_SupportsNullableAndDatabaseTimeScalars()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var source = File.ReadAllText(Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper",
            "DapperAotSqlExecution.cs"));

        StringAssert.Contains(source, "Nullable.GetUnderlyingType(type) ?? type");
        StringAssert.Contains(source, "Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)");
        StringAssert.Contains(source, "targetType == typeof(Guid)");
        StringAssert.Contains(source, "reader.GetGuid(ordinal)");
        StringAssert.Contains(source, "scalarType == typeof(DateTimeOffset)");
        StringAssert.Contains(source, "scalarType == typeof(DateTime)");
        StringAssert.Contains(
            source,
            "AotDataReaderExtensions.ReadDateTimeOffset(reader, ordinal)");
    }

    [TestMethod]
    public void NotificationsModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Notifications");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Notifications 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void MessagingModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Messaging");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "MessagingModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "MessagingDapperAotMaterializerContributor.cs"));
        var ownershipSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "EventStreamOwnershipSql.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "MessagingDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "EventStreamOwnershipPersistenceRow",
                     "RollbackPreparationRecord",
                     "OutboxStreamCutoffRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }

        const string ownershipProjection =
            "MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, "
            + "CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, "
            + "Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, "
            + "RollbackState, RollbackGeneration, RollbackPreparedAtUtc, "
            + "CreatedAtUtc, UpdatedAtUtc, CdcKafkaBindingJson";
        StringAssert.Contains(contributorSource, "CdcKafkaBindingJson = AotDataReaderExtensions.ReadNullableString(reader, 17)");
        foreach (var statement in new[] { "FindByStream", "ListAll" })
        {
            Assert.AreEqual(
                ownershipProjection,
                ExtractSelectProjection(ownershipSqlSource, statement),
                $"Stream ownership SQL 投影顺序必须一致：{statement}");
        }

        const string rollbackProjection =
            "RollbackState, RollbackGeneration, RollbackPreparedAtUtc";
        Assert.AreEqual(
            rollbackProjection,
            ExtractSelectProjection(ownershipSqlSource, "FindRollbackPreparation"),
            "Rollback preparation SQL 投影顺序必须一致。");

        const string cutoffProjection = "Id AS CutoffEventId, OccurredAtUtc AS CutoffOccurredAtUtc";
        Assert.AreEqual(
            $"TOP 1 {cutoffProjection}",
            ExtractSelectProjection(
                ownershipSqlSource,
                "FindLastAppendOnlyOutboxEventByStreamSqlServer"),
            "Append-only cutoff SQL Server 投影顺序必须一致。");
        Assert.AreEqual(
            cutoffProjection,
            ExtractSelectProjection(
                ownershipSqlSource,
                "FindLastAppendOnlyOutboxEventByStreamMySql"),
            "Append-only cutoff MySQL 投影顺序必须一致。");
    }

    /// <summary>
    /// 验证 Notifications 模块的全部查询投影均具有 Native AOT 行物化器，且列顺序与读取器保持一致。
    /// </summary>
    [TestMethod]
    public void NotificationsModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Notifications");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "NotificationsModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "NotificationsDapperAotMaterializerContributor.cs"));
        var announcementSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "AnnouncementSql.cs"));
        var announcementTargetSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "AnnouncementTargetSql.cs"));
        var inboxSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "InboxMessageSql.cs"));
        var platformSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "NotificationPlatformSql.cs"));
        var endpointSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "NotificationRecipientEndpointSql.cs"));
        var challengeSqlSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "NotificationRecipientEndpointChallengeSql.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "NotificationsDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "AnnouncementRecord",
                     "AnnouncementTargetUserRecord",
                     "AnnouncementTargetOrganizationRecord",
                     "InboxMessageRecord",
                     "NotificationTemplateRecord",
                     "NotificationTemplateListRecord",
                     "NotificationTemplateVersionRecord",
                     "NotificationIntentRecord",
                     "NotificationRecipientRecord",
                     "NotificationDeliveryRecord",
                     "NotificationPreferenceRecord",
                     "NotificationDeliverySummaryRecord",
                     "NotificationProducerSceneRecord",
                     "NotificationDeliveryAttemptRecord",
                     "NotificationReceiptRecord",
                     "NotificationRecipientEndpointRecord",
                     "NotificationRecipientEndpointProtectedRecord",
                     "NotificationRecipientEndpointChallengeRecord",
                     "NotificationProviderProfileRecord",
                     "NotificationProviderProfileVersionRecord",
                     "NotificationBindingRecord",
                     "NotificationBindingVersionRecord",
                     "NotificationQuotaPolicyRecord",
                     "NotificationQuotaResolutionRecord",
                     "NotificationQuotaCounterRecord",
                     "NotificationQuotaReservationRecord",
                     "NotificationQuotaAbandonedReservationRecord",
                     "NotificationQuotaOutstandingRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }

        Assert.AreEqual(
            "Id, AnnouncementId, UserId",
            ExtractSelectProjection(announcementTargetSqlSource, "ListUsersByAnnouncementIds"),
            "公告用户受众 SQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "Id, AnnouncementId, TenantId, OrganizationUnitId",
            ExtractSelectProjection(announcementTargetSqlSource, "ListOrganizationsByAnnouncementIds"),
            "公告机构受众 SQL 投影顺序必须与物化器一致。");

        const string announcementProjection =
            "Id, TenantId, Title, Content, Kind, AudienceKind, Status, "
            + "PublishedAtUtc, PublishedByUserId, RetractedAtUtc, RetractedByUserId, "
            + "CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version, ArchivedAtUtc";
        StringAssert.Contains(contributorSource, "ArchivedAtUtc = AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 16)");
        foreach (var statement in new[]
                 {
                     "ListHostSqlServer",
                     "ListHostMySql",
                     "FindHostById",
                 })
        {
            Assert.AreEqual(
                announcementProjection,
                ExtractSelectProjection(announcementSqlSource, statement),
                $"Announcement SQL 投影顺序必须一致：{statement}");
        }

        const string inboxProjection =
            "Id, TenantId, RecipientUserId, Title, Content, Status, "
            + "ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId, "
            + "ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey";
        foreach (var statement in new[]
                 {
                     "ListForRecipientSqlServer",
                     "ListForRecipientMySql",
                     "FindForRecipientById",
                 })
        {
            Assert.AreEqual(
                inboxProjection,
                ExtractSelectProjection(inboxSqlSource, statement),
                $"Inbox SQL 投影顺序必须一致：{statement}");
        }

        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, ProducerKey, SceneKey, IdempotencyKey, "
            + "TemplateVersionId, BindingVersionId, PolicyCategoryKey, DispatchModeKey, "
            + "RouteSnapshotJson, ParameterSnapshotJson, StatusKey, CreatedById, CreatedAtUtc, Revision",
            ExtractSelectProjection(platformSqlSource, "FindIntentById"),
            "Intent SQL 投影顺序必须与物化器一致。");
        const string templateProjection =
            "Id, TenantId, ScopeKey, TenantScopeKey, TemplateKey, LocaleTag, DefaultLocaleTag, ChannelKey, "
            + "ContentCategoryKey, DraftSubject, DraftBodyJson, DraftParameterSchemaJson, "
            + "DraftRevision, LatestPublishedVersionId, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "FindTemplateById",
                     "FindTemplateByKey",
                     "FindTemplateByKeyAndLocale",
                 })
        {
            Assert.AreEqual(
                templateProjection,
                ExtractSelectProjection(platformSqlSource, statement),
                $"Template SQL 投影顺序必须一致：{statement}");
        }

        const string templateListProjection =
            "t.Id, t.TenantId, t.ScopeKey, t.TenantScopeKey, t.TemplateKey, t.LocaleTag, t.DefaultLocaleTag, "
            + "t.ChannelKey, t.ContentCategoryKey, t.DraftSubject, t.DraftBodyJson, t.DraftParameterSchemaJson, "
            + "t.DraftRevision, t.LatestPublishedVersionId, "
            + "v.VersionNumber AS LatestPublishedVersionNumber, v.ContentHash AS LatestContentHash, "
            + "v.ContentClassificationKey AS LatestContentClassificationKey, "
            + "t.CreatedById, t.CreatedAtUtc, t.UpdatedAtUtc, t.Version";
        foreach (var statement in new[] { "ListForScopeSqlServer", "ListForScopeMySql" })
        {
            Assert.AreEqual(
                templateListProjection,
                ExtractSelectProjection(platformSqlSource, statement),
                $"Template 列表 SQL 投影顺序必须与列表物化器一致：{statement}");
        }

        const string templateVersionProjection =
            "Id, TemplateId, LocaleTag, VersionNumber, SchemaVersion, Subject, BodyJson, "
            + "ParameterSchemaJson, ContentClassificationKey, ContentHash, PublishedById, PublishedAtUtc";
        foreach (var statement in new[] { "FindTemplateVersionById", "FindTemplateVersionByHash" })
        {
            Assert.AreEqual(
                templateVersionProjection,
                ExtractSelectProjection(platformSqlSource, statement),
                $"TemplateVersion SQL 投影顺序必须一致：{statement}");
        }

        Assert.AreEqual(
            "Id, LocaleTag, DefaultLocaleTag, LatestPublishedVersionId",
            ExtractSelectProjection(platformSqlSource, "ListTemplateLocalesByKey"),
            "Template locale state 投影必须与物化器一致。");

        const string producerSceneProjection =
            "Id, TenantId, ScopeKey, TenantScopeKey, ProducerKey, SceneKey, PolicyCategoryKey, "
            + "AllowedChannelKeysJson, EmergencyOverrideAllowed, IsEnabled, CreatedById, "
            + "CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "FindProducerScene",
                     "FindProducerSceneById",
                     "ListProducerScenesSqlServer",
                     "ListProducerScenesMySql",
                 })
        {
            Assert.AreEqual(
                producerSceneProjection,
                ExtractSelectProjection(platformSqlSource, statement),
                $"ProducerScene 目录 SQL 投影顺序必须与物化器一致：{statement}");
        }

        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, ProducerKey, SceneKey, IdempotencyKey, "
            + "TemplateVersionId, BindingVersionId, PolicyCategoryKey, DispatchModeKey, "
            + "RouteSnapshotJson, ParameterSnapshotJson, StatusKey, CreatedById, CreatedAtUtc, Revision",
            ExtractSelectProjection(platformSqlSource, "FindIntentByIdempotency"),
            "Intent 幂等查询投影必须与物化器一致。");
        Assert.AreEqual(
            "Id, IntentId, RecipientTypeKey, RecipientKey, UserId, AddressDigest, "
            + "ResolutionStatusKey, CreatedAtUtc",
            ExtractSelectProjection(platformSqlSource, "ListRecipientsByIntent"),
            "Recipient 列表投影必须与物化器一致。");
        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, ProducerKey, SceneKey, IdempotencyKey, "
            + "TemplateVersionId, BindingVersionId, PolicyCategoryKey, DispatchModeKey, "
            + "RouteSnapshotJson, ParameterSnapshotJson, StatusKey, CreatedById, CreatedAtUtc, Revision",
            ExtractSelectProjection(platformSqlSource, "FindIntentByIdUnscoped"),
            "Worker 无作用域 Intent 查询投影必须与物化器一致。");
        Assert.AreEqual(
            "Id, IntentId, RecipientId, ChannelKey, ProviderProfileVersionId, BindingVersionId, "
            + "StatusKey, Revision, LeaseOwnerKey, LeaseExpiresAtUtc, LeaseGeneration, "
            + "NextAttemptAtUtc, CreatedAtUtc, UpdatedAtUtc, ContentSnapshotJson, "
            + "PreferenceVersion, PolicyDecisionKey, SuppressionReasonCode",
            ExtractSelectProjection(platformSqlSource, "FindDeliveryById"),
            "Delivery SQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "Id, IntentId, RecipientId, ChannelKey, ProviderProfileVersionId, BindingVersionId, "
            + "StatusKey, Revision, LeaseOwnerKey, LeaseExpiresAtUtc, LeaseGeneration, "
            + "NextAttemptAtUtc, CreatedAtUtc, UpdatedAtUtc, ContentSnapshotJson, "
            + "PreferenceVersion, PolicyDecisionKey, SuppressionReasonCode",
            ExtractSelectProjection(platformSqlSource, "SelectDeliveriesByLease"),
            "按租约回读 Delivery 投影必须与物化器一致。");
        Assert.AreEqual(
            "Id, DeliveryId, AttemptNumber, LeaseOwnerKey, LeaseGeneration, LeaseExpiresAtUtc, "
            + "ResultCategoryKey, StatusKey, ProviderMessageId, ErrorCode, ReceiptDigest, "
            + "StartedAtUtc, FinishedAtUtc",
            ExtractSelectProjection(platformSqlSource, "ListAttemptsByDelivery"),
            "Attempt 列表投影必须与物化器一致。");
        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, UserId, ProviderProfileVersionId, "
            + "EndpointKindKey, MaskedValue, VerificationStatusKey, CreatedAtUtc, UpdatedAtUtc",
            ExtractSelectProjection(endpointSqlSource, "ListMaskedByScopeUser"),
            "RecipientEndpoint 列表投影不得包含 ProtectedValue。");
        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, ProfileKey, ProviderTypeKey, "
            + "NonSecretConfigJson, SecretReference, IsEnabled, DraftRevision, "
            + "LatestPublishedVersionId, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version",
            ExtractSelectProjection(platformSqlSource, "FindProfileById"),
            "Profile SQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "Id, TenantId, ScopeKey, TenantScopeKey, BindingKey, DraftDispatchModeKey, "
            + "DraftJson, DraftRevision, LatestPublishedVersionId, CreatedById, CreatedAtUtc, "
            + "UpdatedAtUtc, Version",
            ExtractSelectProjection(platformSqlSource, "FindBindingById"),
            "Binding SQL 投影顺序必须与物化器一致。");
        Assert.IsFalse(
            ExtractSelectProjection(endpointSqlSource, "ListMaskedByScopeUser")
                .Contains("ProtectedValue", StringComparison.Ordinal),
            "查询投影禁止回显端点原值。");
        Assert.IsFalse(
            ExtractSelectProjection(endpointSqlSource, "FindMaskedById")
                .Contains("ProtectedValue", StringComparison.Ordinal),
            "按 Id 查询投影禁止回显端点原值。");
        Assert.AreEqual(
            "Id, UserId, ProviderProfileVersionId, EndpointKindKey, ProtectedValue, VerificationStatusKey",
            ExtractSelectProjection(endpointSqlSource, "FindOwnedPendingProtected"),
            "验证边界受保护端点投影必须与专用物化器一致。");
        const string challengeProjection =
            "Id, RecipientEndpointId, TenantScopeKey, UserId, CodeHash, "
            + "AttemptCount, MaxAttempts, ExpiresAtUtc, ConsumedAtUtc, CreatedAtUtc";
        Assert.AreEqual(
            challengeProjection,
            ExtractSelectProjection(challengeSqlSource, "FindActiveByEndpointMySql"),
            "Challenge MySQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            $"TOP (1) {challengeProjection}",
            ExtractSelectProjection(challengeSqlSource, "FindActiveByEndpoint"),
            "Challenge SQL Server 投影顺序必须与物化器一致。");

        // 配额治理：政策、窗口计数器与预留台账的投影顺序必须与各自物化器一致。
        const string quotaPolicyProjection =
            "Id, TenantId, ScopeKey, TenantScopeKey, DimensionKey, DimensionValue, "
            + "WindowSeconds, MaxCount, IsEnabled, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "FindQuotaPolicyById",
                     "ListQuotaPoliciesSqlServer",
                     "ListQuotaPoliciesMySql",
                 })
        {
            Assert.AreEqual(
                quotaPolicyProjection,
                ExtractSelectProjection(platformSqlSource, statement),
                $"QuotaPolicy SQL 投影顺序必须与物化器一致：{statement}");
        }

        // ResolveQuotaPolicies 使用 CTE，首个 SELECT 属于维度构造，最终投影需按字面量校验。
        StringAssert.Contains(
            Regex.Replace(platformSqlSource, @"\s+", " "),
            "SELECT DimensionKey, PolicyId, WindowSeconds, MaxCount FROM Ranked",
            "QuotaPolicy 解析最终投影必须与物化器一致。");

        Assert.AreEqual(
            "Id, ReservedCount, ConsumedCount, ReleasedCount",
            ExtractSelectProjection(platformSqlSource, "FindQuotaCounter"),
            "QuotaCounter SQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "Id, PolicyId, DimensionKey, WindowStartUtc",
            ExtractSelectProjection(platformSqlSource, "ListReservedQuotaReservations"),
            "QuotaReservation 预留列表投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "TOP (@MaxRows) Id, PolicyId, DimensionKey, WindowStartUtc, LeaseGeneration",
            ExtractSelectProjection(platformSqlSource, "ListAbandonedQuotaReservationsSqlServer"),
            "QuotaReservation 孤儿预留 SQL Server 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "Id, PolicyId, DimensionKey, WindowStartUtc, LeaseGeneration",
            ExtractSelectProjection(platformSqlSource, "ListAbandonedQuotaReservationsMySql"),
            "QuotaReservation 孤儿预留 MySQL 投影顺序必须与物化器一致。");
        Assert.AreEqual(
            "DimensionKey, StateKey, CAST(COUNT(*) AS SIGNED) AS ReservationCount",
            ExtractSelectProjection(platformSqlSource, "CountQuotaOutstandingByScope"),
            "QuotaOutstanding 聚合投影顺序必须与物化器一致。");
    }

    [TestMethod]
    public void SettingsModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Settings");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Settings 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void JobsModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Jobs");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Jobs 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void SerialNumbersModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.SerialNumbers");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT SerialNumbers 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void SerialNumbersModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.SerialNumbers");
        var moduleSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "SerialNumbersModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "SerialNumbersDapperAotMaterializerContributor.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(
            moduleSource,
            "SerialNumbersDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "SerialNumberRuleRecord",
                     "AllocatedCounterValue",
                     "SerialNumberAllocationRecord",
                 })
        {
            StringAssert.Contains(
                contributorSource,
                $"registrar.Register<{recordType}>");
        }
    }

    [TestMethod]
    public void DocumentModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Document");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Document 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void DocumentModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Document");
        var moduleSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "DocumentModule.cs"));
        var contributorPath = Path.Combine(
            moduleDirectory,
            "Persistence",
            "DocumentDapperAotMaterializerContributor.cs");

        Assert.IsTrue(File.Exists(contributorPath), "Document AOT 物化器 contributor 尚未建立。");
        var contributorSource = File.ReadAllText(contributorPath);
        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "DocumentDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "DocumentCategoryRecord",
                     "DocumentTagRecord",
                     "DocumentNameConflictRecord",
                     "DocumentItemRecord",
                     "DocumentItemDetailRecord",
                     "DocumentVersionRecord",
                     "DocumentPermissionRecord",
                     "DocumentShareRecord",
                     "DocumentPreviewTaskRecord",
                     "DocumentStatisticsSummaryRecord",
                     "DocumentStatisticsByTypeRecord",
                     "DocumentStatisticsByCategoryRecord",
                     "DocumentStatisticsShareCountRecord",
                 })
        {
            StringAssert.Contains(
                contributorSource,
                $"registrar.Register<{recordType}>");
        }

        StringAssert.Contains(
            contributorSource,
            "private static int RequiredOrdinal(DbDataReader reader, string name) => reader.GetOrdinal(name);");
        StringAssert.Contains(
            contributorSource,
            "DocumentNo = ReadOptionalNullableString(reader, \"DocumentNo\") ?? string.Empty");
        var previewReader = CSharpSyntaxTree.ParseText(contributorSource, CSharpParseOptions.Default.WithPreprocessorSymbols("FULLNET_AOT_COMPILE"))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "ReadPreviewTask").ToString();
        StringAssert.Contains(previewReader, "Version = ReadInt64(reader, \"Version\")");
        StringAssert.Contains(previewReader, "LeaseExpiresAtUtc = ReadNullableDateTimeOffset(reader, \"LeaseExpiresAtUtc\")");
        StringAssert.Contains(previewReader, "OutputReferenceId = ReadNullableGuid(reader, \"OutputReferenceId\")");
        StringAssert.Contains(previewReader, "AttemptCount = ReadInt32(reader, \"AttemptCount\")");
        StringAssert.Contains(
            contributorSource,
            "ChangeDescription = ReadOptionalNullableString(reader, \"ChangeDescription\")");
        Assert.IsFalse(
            contributorSource.Contains(
                "return ordinal < 0 ? Guid.Empty",
                StringComparison.Ordinal));
    }

    [TestMethod]
    public void AuditingModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Auditing");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Auditing 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void AuditingModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Auditing");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "AuditingModule.cs"));
        var contributorPath = Path.Combine(
            moduleDirectory,
            "Persistence",
            "AuditingDapperAotMaterializerContributor.cs");

        Assert.IsTrue(File.Exists(contributorPath), "Auditing AOT 物化器 contributor 尚未建立。");
        var contributorSource = File.ReadAllText(contributorPath);
        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "AuditingDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "HostAccessLogQueryService.AccessLogRecord",
                     "HostOperationLogQueryService.OperationLogRecord",
                     "HostExceptionLogQueryService.ExceptionLogRecord",
                     "OutboundCallLogRecord",
                     "HostDashboardAccessMetricsRecord",
                     "HostDashboardActivityRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }
    }

    [TestMethod]
    public void CodeGenerationModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.CodeGeneration");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT CodeGeneration 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void CodeGenerationModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.CodeGeneration");
        var contributorPath = Path.Combine(
            moduleDirectory,
            "Persistence",
            "CodeGenerationDapperAotMaterializerContributor.cs");
        var contributorSource = File.ReadAllText(contributorPath);

        foreach (var recordType in new[]
                 {
                     "CodeGenerationCatalogTableRow",
                     "CodeGenerationCatalogColumnRow",
                     "CodeGenerationTemplateRecord",
                     "CodeGenerationRunRecord",
                     "CodeGenerationCheckpointCleanupCandidate",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }
    }

    [TestMethod]
    public void MessagingModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(root, "src", "Modules", "Full.NET.Modules.Messaging");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Messaging 模块不得向 SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void MessagingOperations_RegistersNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var contributorPath = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Messaging",
            "Persistence",
            "MessagingDapperAotMaterializerContributor.cs");
        var contributorSource = File.ReadAllText(contributorPath);

        StringAssert.Contains(contributorSource, "registrar.Register<DeadLetterRecord>");
        StringAssert.Contains(contributorSource, "registrar.Register<OutboxEnvelopeRecord>");
    }

    [TestMethod]
    public void TenancyModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(root, "src", "Modules", "Full.NET.Modules.Tenancy");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Tenancy 模块不得向 Host.Api SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void TenancyModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var contributorPath = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Tenancy",
            "Persistence",
            "TenancyDapperAotMaterializerContributor.cs");
        var contributorSource = File.ReadAllText(contributorPath);

        StringAssert.Contains(contributorSource, "registrar.Register<HostTenantRecord>");
        StringAssert.Contains(contributorSource, "registrar.Register<TenantResolutionRecord>");
        StringAssert.Contains(contributorSource, "registrar.Register<TenantPackageRecord>");
        StringAssert.Contains(contributorSource, "registrar.Register<TenantPackageIdentityRecord>");
        StringAssert.Contains(contributorSource, "registrar.Register<LocalTenantSeedSummary>");
    }

    [TestMethod]
    public void OrganizationModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Organization");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Organization 模块不得向 Host.Api SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void OrganizationModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Organization");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "OrganizationModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "OrganizationDapperAotMaterializerContributor.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "OrganizationDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "OrganizationUnitRecord",
                     "OrganizationUnitListRow",
                     "OrganizationUnitParentLink",
                     "OrganizationUnitSnapshotRow",
                     "OrganizationUserUnitRecord",
                     "OrganizationUserUnitListRow",
                     "OrganizationUserPositionRecord",
                     "OrganizationUserPositionListRow",
                     "OrganizationPositionRecord",
                     "OrganizationPositionListRow",
                     "OrganizationPositionLevelRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }

        foreach (var parameterType in new[]
                 {
                     "InsertOrganizationUnit",
                     "InsertOrganizationPosition",
                     "InsertOrganizationPositionLevel",
                     "InsertOrganizationUserUnit",
                     "InsertOrganizationUserPosition",
                 })
        {
            StringAssert.Contains(
                contributorSource,
                $"DapperAotParameterRegistry.Register<{parameterType}>");
        }
    }

    [TestMethod]
    public void IdentityModule_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Identity");
        var offenders = Directory
            .EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Identity 模块不得向 Host.Api SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void IdentityModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Identity");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "IdentityModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "IdentityDapperAotMaterializerContributor.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "IdentityDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "IdentityUserRecord",
                     "IdentityAuthorizationRow",
                     "IdentityProfileRecord",
                     "RefreshSessionRecord",
                     "HostUserDirectoryRecord",
                     "HostUserListRow",
                     "HostUserPreferredLocaleRow",
                     "HostUserFailedLoginCountRow",
                     "HostUserLockoutEndUtcRow",
                     "HostUserProfileRecord",
                     "HostRoleListRow",
                     "IdentityRoleRecord",
                     "IdentityRolePermission",
                     "IdentityUserRoleDataScopeRow",
                     "IdentityNavigationRecord",
                     "HostMenuListRow",
                     "HostNavigationCatalogSyncService.HostMenuSyncRow",
                     "HostNavigationCatalogSyncService.HostMenuRouteNameRow",
                     "OnlineSessionListRow",
                     "OnlineSessionRevokeRow",
                     "ApiKeyListRow",
                     "ApiKeyAuthenticationRow",
                     "LdapConnectionRow",
                     "LdapConnectionRecord",
                     "OAuthProviderRow",
                     "OAuthProviderRecord",
                     "IdentityOidcClientSummaryRow",
                     "IdentityOidcAuthorizationDetailRow",
                     "Features.ManageOidcLogoutDeliveries.IdentityOidcLogoutDeliveryResponse",
                     "IdentityUserTotpRecord",
                     "OrganizationUnitProjectionRecord",
                     "UserFieldProjectionGrantRow",
                     "SuperAdministratorResponse",
                     "SuperAdministratorAuditResponse",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }
    }

    [TestMethod]
    public void SettingsModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Settings");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "SettingsModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "SettingsDapperAotMaterializerContributor.cs"));
        var dictTypeSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "DictTypeSql.cs"));
        var dictItemSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "DictItemSql.cs"));
        var tenantDictTypeSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "TenantDictTypeSql.cs"));
        var tenantDictItemSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "TenantDictItemSql.cs"));
        var configSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "ConfigEntrySql.cs"));
        var gridSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "GridPreferenceSql.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "SettingsDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "HostDictTypes.DictTypeRecord",
                     "TenantDictTypes.DictTypeRecord",
                     "HostDictTypes.DictTypeIdentityRecord",
                     "TenantDictTypes.DictTypeIdentityRecord",
                     "HostDictItems.DictItemRecord",
                     "TenantDictItems.DictItemRecord",
                     "HostDictItems.DictItemIdentityRecord",
                     "TenantDictItems.DictItemIdentityRecord",
                     "ConfigEntryRecord",
                     "ConfigEntryIdentityRecord",
                     "ConfigEntrySecretRecord",
                     "GridPreferenceRecord",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }

        const string dictTypeProjection =
            "Id, Code, Name, Description, DisplayOrder, IsActive, "
            + "CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "ListHostDictTypesSqlServer",
                     "ListHostDictTypesMySql",
                     "FindById",
                     "ListAllHostDictTypes",
                 })
        {
            Assert.AreEqual(
                dictTypeProjection,
                ExtractSelectProjection(dictTypeSql, statement),
                $"Host 字典类型 SQL 投影顺序必须一致：{statement}");
        }

        const string dictItemProjection =
            "Id, DictTypeId, Label, Value, Color, DisplayOrder, IsActive, "
            + "CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "ListByTypeIdSqlServer",
                     "ListByTypeIdMySql",
                     "FindById",
                 })
        {
            Assert.AreEqual(
                dictItemProjection,
                ExtractSelectProjection(dictItemSql, statement),
                $"Host 字典项 SQL 投影顺序必须一致：{statement}");
        }

        foreach (var statement in new[]
                 {
                     "ListTenantDictTypesSqlServer",
                     "ListTenantDictTypesMySql",
                     "FindById",
                 })
        {
            Assert.AreEqual(
                dictTypeProjection,
                ExtractSelectProjection(tenantDictTypeSql, statement),
                $"租户字典类型 SQL 投影顺序必须一致：{statement}");
        }

        const string tenantDictItemProjection =
            "item.Id, item.DictTypeId, item.Label, item.Value, item.Color, "
            + "item.DisplayOrder, item.IsActive, item.CreatedAtUtc, item.UpdatedAtUtc, item.Version";
        foreach (var statement in new[]
                 {
                     "ListByTypeIdSqlServer",
                     "ListByTypeIdMySql",
                     "FindById",
                 })
        {
            Assert.AreEqual(
                tenantDictItemProjection,
                ExtractSelectProjection(tenantDictItemSql, statement),
                $"租户字典项 SQL 投影顺序必须一致：{statement}");
        }

        const string configProjection =
            "Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, "
            + "DisplayOrder, IsActive, CreatedAtUtc, UpdatedAtUtc, Version";
        foreach (var statement in new[]
                 {
                     "ListHostConfigEntriesSqlServer",
                     "ListHostConfigEntriesMySql",
                     "FindById",
                     "FindByKey",
                     "ListAllHostConfigEntries",
                 })
        {
            Assert.AreEqual(
                configProjection,
                ExtractSelectProjection(configSql, statement),
                $"配置项 SQL 投影顺序必须一致：{statement}");
        }

        Assert.AreEqual(
            "Id, UserId, GridKey, SchemaVersion, ColumnsJson, CreatedAtUtc, UpdatedAtUtc, Version",
            ExtractSelectProjection(gridSql, "FindByUserAndGrid"),
            "网格偏好 SQL 投影顺序必须一致。");
        Assert.AreEqual(
            "ValueKind, Value, IsActive",
            ExtractSelectProjection(configSql, "FindSecretByKey"),
            "Secret 配置项最小投影顺序必须一致。");
    }

    [TestMethod]
    public void JobsModule_RegistersAllNativeAotRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var moduleDirectory = Path.Combine(
            root,
            "src",
            "Modules",
            "Full.NET.Modules.Jobs");
        var moduleSource = File.ReadAllText(Path.Combine(moduleDirectory, "JobsModule.cs"));
        var contributorSource = File.ReadAllText(Path.Combine(
            moduleDirectory,
            "Persistence",
            "JobsDapperAotMaterializerContributor.cs"));
        var jobSql = File.ReadAllText(Path.Combine(moduleDirectory, "Persistence", "JobSql.cs"));

        StringAssert.Contains(moduleSource, "#if FULLNET_AOT_COMPILE");
        StringAssert.Contains(moduleSource, "JobsDapperAotMaterializerContributor");
        foreach (var recordType in new[]
                 {
                     "JobDefinitionRecord",
                     "JobExecutionRecord",
                     "JobDefinitionOptionRecord",
                     "JobScheduleRecord",
                     "JobScheduleDetailRecord",
                     "JobWorkerInstanceRecord",
                     "JobsBacklogSqlServerRow",
                     "JobsBacklogMySqlRow",
                 })
        {
            StringAssert.Contains(contributorSource, $"registrar.Register<{recordType}>");
        }

        const string definitionProjection =
            "Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled, "
            + "AllowConcurrentExecutions, CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version, "
            + "RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions";
        StringAssert.Contains(contributorSource, "MaxConcurrentExecutions = reader.IsDBNull(18) ? null : reader.GetInt32(18)");
        foreach (var statement in new[]
                 {
                     "ListDefinitionsSqlServer",
                     "ListDefinitionsMySql",
                     "FindDefinitionById",
                     "FindDefinitionsByIds",
                     "FindDefinitionByJobKey",
                 })
        {
            Assert.AreEqual(
                definitionProjection,
                ExtractSelectProjection(jobSql, statement),
                $"任务定义 SQL 投影顺序必须一致：{statement}");
        }

        const string executionProjection =
            "e.Id, e.TenantId, e.JobDefinitionId, e.JobScheduleId, "
            + "e.Status, e.TriggerKind, e.ScheduledForUtc, "
            + "e.ErrorMessage, e.StartedAtUtc, e.FinishedAtUtc, "
            + "e.LeaseId, e.LeaseExpiresAtUtc, e.NextAttemptAtUtc, "
            + "e.AttemptCount, e.CreatedAtUtc, d.JobKey, e.ChainJson, e.RunOptionsJson, e.AttemptLogJson, e.RestartExecutionId";
        foreach (var statement in new[]
                 {
                     "ListExecutionsSqlServer",
                     "ListExecutionsMySql",
                     "SelectExecutionsByLeaseMySql",
                 })
        {
            Assert.AreEqual(
                executionProjection,
                ExtractSelectProjection(jobSql, statement),
                $"任务执行 SQL 投影顺序必须一致：{statement}");
        }

        // 详情与任务链按 ID 查询拼接同一个 SELECT，不能跨过字段读取后面计划的投影。
        var detailSql = ExtractRawStringConst(jobSql, "ExecutionDetailProjection");
        var executionColumns = Regex.Match(detailSql, @"SELECT\s+(.*?)\s+FROM\s+", RegexOptions.Singleline);
        Assert.IsTrue(executionColumns.Success);
        Assert.AreEqual(executionProjection, Regex.Replace(executionColumns.Groups[1].Value, @"\s+", " "));
        StringAssert.Contains(jobSql, "ExecutionDetailProjection + \" AND e.Id = @Id\"");
        StringAssert.Contains(jobSql, "ExecutionDetailProjection + \" AND e.Id IN @Ids\"");

        StringAssert.Contains(
            jobSql,
            "inserted.JobScheduleId, inserted.Status, inserted.TriggerKind");
        StringAssert.Contains(jobSql, "inserted.ScheduledForUtc");
        StringAssert.Contains(jobSql, "CAST(NULL AS varchar(64)) AS JobKey");

        const string scheduleCore =
            "s.Id, s.TenantId, s.JobDefinitionId, s.TriggerKind, s.CronExpression, "
            + "s.TimeZoneId, s.OneTimeAtUtc, s.MisfirePolicy, s.IsEnabled, "
            + "s.NextExecutionAtUtc, s.LastExecutionAtUtc, s.CompletedAtUtc, "
            + "s.NumberOfRuns, s.NumberOfErrors, s.StartTime, s.EndTime, s.Args, "
            + "s.CreatedAtUtc, s.CreatedByUserId, s.UpdatedAtUtc, s.UpdatedByUserId, "
            + "s.Version, ";
        const string schedulePolicy = "s.SuccessorIdsJson, s.SchedulePolicyJson, s.FailureStreak, s.StartupGeneration";
        const string scheduleProjection = scheduleCore + "d.AllowConcurrentExecutions, " + schedulePolicy
            + ", d.MaxConcurrentExecutions";
        StringAssert.Contains(contributorSource, "record.MaxConcurrentExecutions = reader.IsDBNull(27) ? null : reader.GetInt32(27)");
        const string detailProjection = scheduleCore
            + "d.JobKey AS JobDefinitionJobKey, d.DisplayName AS JobDefinitionDisplayName, "
            + schedulePolicy + ", s.Description";
        Assert.AreEqual(detailProjection,
            Regex.Replace(ExtractRawStringConst(jobSql, "ScheduleDetailProjection"), @"\s+", " ").Trim());
        StringAssert.Contains(contributorSource, "Description = AotDataReaderExtensions.ReadNullableString(reader, 28)");
        foreach (var statement in new[] { "FindScheduleDetailById", "ListSchedulesSqlServer", "ListSchedulesMySql" })
        {
            Assert.AreEqual("{{ScheduleDetailProjection}}", ExtractSelectProjection(jobSql, statement),
                $"计划列表和详情必须共用含说明的投影：{statement}");
        }
        Assert.AreEqual(
            scheduleProjection,
            ExtractSelectProjection(jobSql, "FindScheduleById"),
            "按 Id 查找计划必须与到期领取共用 JobScheduleRecord 序数，含 AllowConcurrentExecutions。");
        Assert.AreEqual(
            "TOP (@BatchSize) " + scheduleProjection,
            ExtractSelectProjection(jobSql, "SelectDueSchedulesSqlServer"),
            "SQL Server 到期计划投影必须与 FindScheduleById 一致。");
        var dueScheduleMySql = ExtractRawStringConst(jobSql, "DueScheduleQueryMySql");
        var dueScheduleColumns = Regex.Match(dueScheduleMySql, @"SELECT\s+(.*?)\s+FROM\s+", RegexOptions.Singleline);
        Assert.IsTrue(dueScheduleColumns.Success);
        StringAssert.Contains(jobSql, "DueScheduleQueryMySql + \"\\nORDER BY s.NextExecutionAtUtc, s.Id LIMIT @BatchSize FOR UPDATE SKIP LOCKED\"");
        Assert.AreEqual(
            scheduleProjection,
            Regex.Replace(dueScheduleColumns.Groups[1].Value, @"\s+", " "),
            "MySQL 到期计划投影必须与 FindScheduleById 一致。");
        Assert.AreEqual(
            "InstanceId, HostProfile, StartedAtUtc, LastHeartbeatAtUtc, WorkerVersion",
            ExtractSelectProjection(jobSql, "ListWorkerInstances"),
            "Worker 心跳列表投影顺序必须一致。");
    }

    [TestMethod]
    public void DapperInbox_RegistersAotMaterializersAndUsesSafeParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var dapperDirectory = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper");
        var inboxSource = File.ReadAllText(Path.Combine(
            dapperDirectory,
            "Inbox",
            "DapperIntegrationEventInbox.cs"));
        var registrationSource = File.ReadAllText(Path.Combine(
            dapperDirectory,
            "DapperAotInfrastructureRegistration.cs"));

        Assert.IsFalse(
            inboxSource.Contains("new {", StringComparison.Ordinal),
            "Native AOT Inbox 不得使用匿名 SQL 参数。");
        StringAssert.Contains(registrationSource, "Register<InboxClaimRow>");
        StringAssert.Contains(registrationSource, "Register<InboxBatchPrecheckRow>");
    }

    [TestMethod]
    public void DapperOutbox_RegistersFixedCommandPlansAndAppendParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var dapperDirectory = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper");
        var registrationSource = File.ReadAllText(Path.Combine(
            dapperDirectory,
            "DapperAotInfrastructureRegistration.cs"));
        var executionSource = File.ReadAllText(Path.Combine(
            dapperDirectory,
            "DapperAotSqlExecution.cs"));

        StringAssert.Contains(
            registrationSource,
            "Register<AppendOnlyOutboxMessage>");
        StringAssert.Contains(registrationSource, "\"outbox.insert\"");
        StringAssert.Contains(registrationSource, "\"messaging.outbox.append\"");
        StringAssert.Contains(
            executionSource,
            "DapperAotStaticCommandPlanRegistry.TryGetFactory");
        StringAssert.Contains(
            executionSource,
            "ReferenceEquals(expandedParameters, parameters)");
    }

    [TestMethod]
    public void DapperInfrastructure_UsesAotSafeSqlParameters()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var dapperDirectory = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper");
        var offenders = new[]
            {
                Path.Combine(dapperDirectory, "Outbox", "DapperOutboxStore.cs"),
                Path.Combine(dapperDirectory, "DapperDatabaseSessionLock.cs"),
                Path.Combine(
                    dapperDirectory,
                    "Outbox",
                    "DapperEventDeliveryProducerFencePositionReader.cs"),
            }
            .Where(path => ContainsAnonymousSqlParameterObject(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Dapper 基础设施不得向 Host.Api SQL 执行器传递匿名参数："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void DapperInfrastructure_RegistersHostApiRowMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var registrationSource = File.ReadAllText(Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.Dapper",
            "DapperAotInfrastructureRegistration.cs"));

        foreach (var recordType in new[]
                 {
                     "OutboxStreamCutoffSnapshot",
                     "DapperOutboxStore.OutboxRow",
                     "DapperOutboxStore.SqlServerBacklogRow",
                     "DapperOutboxStore.MySqlBacklogRow",
                     "DapperOutboxStore.SqlServerVersionRetirementRow",
                     "DapperOutboxStore.MySqlVersionRetirementRow",
                     "DapperOutboxStore.MySqlOutboxRow",
                     "DapperEventDeliveryProducerFencePositionReader.RollbackPreparationRow",
                     "DapperEventDeliveryProducerFencePositionReader.LastOutboxEventRow",
                     "DapperEventDeliveryProducerFencePositionReader.MySqlMasterStatusRow",
                     "DapperEventDeliveryProducerFencePositionReader.SqlServerMaxLsnRow",
                 })
        {
            StringAssert.Contains(
                registrationSource,
                $"Register<{recordType}>");
        }

        StringAssert.Contains(
            registrationSource,
            "Register<DapperOutboxStore.OutboxAcquireParameters>");
    }

    [TestMethod]
    public void WorkerNativeAot_UsesStaticSqlAndSourceGeneratedJson()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var workerDirectory = Path.Combine(
            root,
            "src",
            "Hosts",
            "Full.NET.Host.Worker");
        var shadowSource = File.ReadAllText(Path.Combine(
            workerDirectory,
            "ShadowEventComparisonProcessor.cs"));
        var programSource = File.ReadAllText(Path.Combine(workerDirectory, "Program.cs"));
        var jsonContextPath = Path.Combine(
            workerDirectory,
            "WorkerJsonSerializerContext.cs");
        var registrationPath = Path.Combine(
            workerDirectory,
            "WorkerDapperAotRegistration.cs");

        Assert.IsFalse(
            ContainsAnonymousSqlParameterObject(shadowSource),
            "Native AOT Worker Shadow 比对不得向 SQL 执行器传递匿名参数。");
        Assert.IsFalse(
            programSource.Contains("new JsonSerializerOptions", StringComparison.Ordinal),
            "Native AOT Worker 机器输出不得回退到反射式 JSON options。");
        Assert.IsTrue(
            File.Exists(jsonContextPath),
            "Native AOT Worker 必须提供独立的源生成 JSON context。");
        StringAssert.Contains(programSource, "WorkerJsonSerializerContext.Default");
        Assert.IsTrue(
            File.Exists(registrationPath),
            "Native AOT Worker 必须提供宿主自身的 Dapper 物化器注册。");
        var registrationSource = File.ReadAllText(registrationPath);
        StringAssert.Contains(
            registrationSource,
            "DapperAotMaterializerRegistry.Register<");
        StringAssert.Contains(
            registrationSource,
            "ShadowEventComparisonProcessor.OutboxFingerprintRow");
        var registrationIndex = programSource.IndexOf(
            "WorkerDapperAotRegistration.Register();",
            StringComparison.Ordinal);
        var moduleBuildIndex = programSource.IndexOf(
            "AddFullNetApplicationModules",
            StringComparison.Ordinal);
        Assert.IsTrue(
            registrationIndex >= 0 && registrationIndex < moduleBuildIndex,
            "Worker 自身物化器必须在模块装配及任何后台数据库访问前同步注册。");
        StringAssert.Contains(
            shadowSource,
            "SELECT Id, MessageType, SchemaVersion, PartitionKey, Payload, OccurredAtUtc");
    }

    [TestMethod]
    public void WorkerNativeAot_BackgroundModulesRegisterDapperMaterializers()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var modulesRoot = Path.Combine(root, "src", "Modules");
        var contributorPaths = Directory.GetFiles(
            modulesRoot,
            "*DapperAotMaterializerContributor.cs",
            SearchOption.AllDirectories);
        var offenders = contributorPaths
            .Select(path => new
            {
                ModuleDirectory = Directory.GetParent(
                    Directory.GetParent(path)!.FullName)!.FullName,
                ContributorName = Path.GetFileNameWithoutExtension(path),
            })
            .Select(item => new
            {
                ModuleName = Path.GetFileName(item.ModuleDirectory)
                    ["Full.NET.Modules.".Length..],
                item.ContributorName,
                ModulePath = Path.Combine(
                    item.ModuleDirectory,
                    Path.GetFileName(item.ModuleDirectory)
                        ["Full.NET.Modules.".Length..] + "Module.cs"),
            })
            .Where(item => File.Exists(item.ModulePath))
            .Where(item => FindsWorkerMaterializerRegistration(File.ReadAllText(item.ModulePath),
                item.ModuleName + "Module", item.ContributorName) == false)
            .Select(item => item.ModuleName)
            .OrderBy(module => module, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "Native AOT Worker 后台模块必须在 AddBackgroundServices 同步注册 Dapper 物化器："
                + string.Join(", ", offenders));
    }

    [TestMethod]
    public void WorkerNativeAot_HasDedicatedAnalyzerEntryPoint()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var scriptPath = Path.Combine(
            root,
            "scripts",
            "testing",
            "run-worker-aot-analyzers.mjs");
        var packageSource = File.ReadAllText(Path.Combine(root, "package.json"));

        Assert.IsTrue(
            File.Exists(scriptPath),
            "Worker Native AOT 必须有独立 analyzer 入口，不能借用 Host.Api 构建冒充闭包。");
        StringAssert.Contains(
            packageSource,
            "\"test:aot:worker:analyzers\": \"node scripts/testing/run-worker-aot-analyzers.mjs\"");
        var scriptSource = File.ReadAllText(scriptPath);
        StringAssert.Contains(scriptSource, "Full.NET.Host.Worker.csproj");
        StringAssert.Contains(scriptSource, "-p:FullNetAotAnalysis=true");
        StringAssert.Contains(
            scriptSource,
            "-t:Rebuild",
            "Worker analyzer 完成后必须强制重建默认 JIT 产物，不能只 restore 后遗留 AOT 条件编译 DLL。");
    }

    private static bool ContainsAnonymousSqlParameterObject(string source) =>
        source.Contains("new {", StringComparison.Ordinal)
        || Regex.IsMatch(source, @"new\s*\{", RegexOptions.CultureInvariant);

    private static bool? FindsWorkerMaterializerRegistration(string source, string moduleType, string contributor)
    {
        var aotOptions = CSharpParseOptions.Default.WithPreprocessorSymbols("FULLNET_AOT_COMPILE");
        var aotMethods = ReadModuleMethods(source, moduleType, aotOptions);
        var entry = aotMethods.SingleOrDefault(method => method.Identifier.ValueText == "AddBackgroundServices");
        if (entry is null)
        {
            return null;
        }
        // Printing 的 Worker 入口只注册纯表单渲染器；入口形状变化后重新要求物化注册。
        if (moduleType == "PrintingModule" && entry.ExpressionBody is { Expression: var renderer }
            && SyntaxFactory.AreEquivalent(renderer, SyntaxFactory.ParseExpression(
                "services.TryAddSingleton<IPrintingFormRenderer, Features.RenderForms.PrintingFormRenderer>()")))
        {
            return null;
        }

        var jitMethods = ReadModuleMethods(source, moduleType, CSharpParseOptions.Default);
        var jitEntry = jitMethods.SingleOrDefault(method => method.Identifier.ValueText == "AddBackgroundServices");
        return RegistersFromWorkerEntry(entry, aotMethods, contributor)
            && (jitEntry is null || !RegistersFromWorkerEntry(jitEntry, jitMethods, contributor));
    }

    private static MethodDeclarationSyntax[] ReadModuleMethods(string source, string moduleType, CSharpParseOptions options) =>
        CSharpSyntaxTree.ParseText(source, options).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(type => type.Identifier.ValueText == moduleType)
            .SelectMany(type => type.Members.OfType<MethodDeclarationSyntax>()).ToArray();

    private static bool RegistersFromWorkerEntry(MethodDeclarationSyntax entry, MethodDeclarationSyntax[] methods, string contributor)
    {
        // 只沿入口直接执行的调用检查一层同步共享注册方法，后台委托和条件分支不能提供启动保证。
        foreach (var invocation in DirectInvocations(entry))
        {
            if (IsMaterializerRegistration(invocation, contributor)) return true;
            if (invocation.Expression is not IdentifierNameSyntax called) continue;
            var candidates = methods.Where(method => method.Identifier.ValueText == called.Identifier.ValueText
                && method.Modifiers.Any(token => token.RawKind == (int)SyntaxKind.PrivateKeyword)
                && method.Modifiers.Any(token => token.RawKind == (int)SyntaxKind.StaticKeyword)
                && !method.Modifiers.Any(token => token.RawKind == (int)SyntaxKind.AsyncKeyword)
                && method.ReturnType is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword }
                && method.ParameterList.Parameters.Count == invocation.ArgumentList.Arguments.Count).Take(2).ToArray();
            if (candidates.Length == 1 && DirectInvocations(candidates[0]).Any(call => IsMaterializerRegistration(call, contributor)))
            {
                return true;
            }
        }
        return false;
    }

    private static IEnumerable<InvocationExpressionSyntax> DirectInvocations(MethodDeclarationSyntax method) =>
        method.ExpressionBody?.Expression is InvocationExpressionSyntax expression
            ? [expression]
            : method.Body?.Statements.OfType<ExpressionStatementSyntax>().Select(statement => statement.Expression)
                .OfType<InvocationExpressionSyntax>() ?? [];

    private static bool IsMaterializerRegistration(InvocationExpressionSyntax invocation, string contributor) =>
        invocation.Expression is MemberAccessExpressionSyntax
        {
            Name.Identifier.ValueText: "RegisterMaterializers",
            Expression: ObjectCreationExpressionSyntax creation,
        }
        && creation.Type.GetLastToken().ValueText == contributor;

    private static string ExtractSelectProjection(string source, string statementField)
    {
        var fieldIndex = source.IndexOf(
            $"SqlStatement {statementField}",
            StringComparison.Ordinal);
        Assert.IsTrue(fieldIndex >= 0, $"未找到 SQL 语句字段：{statementField}");

        var selectIndex = source.IndexOf("SELECT", fieldIndex, StringComparison.Ordinal);
        var fromIndex = source.IndexOf("FROM", selectIndex, StringComparison.Ordinal);
        Assert.IsTrue(selectIndex >= 0 && fromIndex > selectIndex, $"未找到 SELECT 投影：{statementField}");

        var projection = Regex.Replace(
            source[(selectIndex + "SELECT".Length)..fromIndex],
            @"\s+",
            " ").Trim();
        var constReference = Regex.Match(projection, @"^\{(\w+)\}$");
        if (constReference.Success)
        {
            projection = Regex.Replace(
                ExtractRawStringConst(source, constReference.Groups[1].Value),
                @"\s+",
                " ").Trim();
        }

        return projection;
    }

    private static string ExtractRawStringConst(string source, string constName)
    {
        var declaration = $"const string {constName} =";
        var start = source.IndexOf(declaration, StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        var quoteStart = source.IndexOf("\"\"\"", start, StringComparison.Ordinal);
        if (quoteStart < 0)
        {
            return string.Empty;
        }

        quoteStart += 3;
        var quoteEnd = source.IndexOf("\"\"\"", quoteStart, StringComparison.Ordinal);
        return quoteEnd < 0 ? string.Empty : source[quoteStart..quoteEnd];
    }
}
