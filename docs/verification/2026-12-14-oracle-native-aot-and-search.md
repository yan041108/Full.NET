# 2026-12-14 Oracle 选装 Native AOT 发布门禁与企业申请示例 Oracle 搜索验证

## 验证范围

本次验证关闭实施计划 `docs/superpowers/plans/2026-12-12-postgresql-oracle.md` 剩余的两项开发工作：

1. **Oracle 正式 Native AOT 发布门禁**：在不污染默认发布（零 ODP.NET 告警、失败关闭）的前提下，为 `FullNetOracleNative` 选装发布建立独立产物目录、精确告警登记与双向治理门禁，并完成真实容器发布与原生冒烟。
2. **企业申请示例的 Oracle 搜索方括号转义**：把手写搜索入口与已生成代码对齐主代码生成器的 Provider 感知约定，并在真实 PostgreSQL/Oracle Testcontainers 库上回归含 `[` 的查询。

环境：Windows 11 11.0.26100.8038、.NET SDK 11.0.100、Docker Engine 29.9.1（Docker Desktop 4.96.0，WSL2）、Node.js 24.20.0、ODP.NET `Oracle.ManagedDataAccess.Core` 23.26.401（截至验证日 NuGet 上的最新版本，升级无法消除告警）。

---

## 一、Oracle 选装 Native AOT 发布门禁

### 1.1 关键事实：包名、程序集名与 ILC 前缀

首次按历史最小程序复现登记门禁后，真实完整发布暴露出三处日志格式差异，本次以实测 publish.log 为准修正：

- NuGet **包名**是 `Oracle.ManagedDataAccess.Core`，但实际**程序集文件名**是 `Oracle.ManagedDataAccess.dll`（IL2104/IL3053 的 origin）。
- 5 条 IL3000 不以程序集路径报告，而是 `ILC : warning IL3000: <成员名>...` 前缀行，成员全部位于 `OracleInternal.*` 或 `Oracle.ManagedDataAccess.*`。
- 因此门禁对 `ILC/IL3000` 额外施加成员名谓词 `/IL3000:.*(OracleInternal\.|Oracle\.ManagedDataAccess\.)/`，其他程序集的同码 `Assembly.Location` 告警不会被选装门禁放行。

### 1.2 门禁与契约改造（失败关闭 + 独立目录）

| 文件 | 改造内容 |
|---|---|
| `scripts/testing/api-native-aot-publish-warnings.mjs` | 新增选装映射 `Oracle.ManagedDataAccess.dll → {IL2104, IL3053}`、`ILC → {IL3000}`（仅 `options.oracleNative` 合并）；IL3000 必须命中 ODP.NET 成员谓词 |
| `scripts/testing/api-native-aot-publish-contract.mjs` | 新增 `withOracleNative(contract)`：独立目录 `artifacts/native-aot/linux-x64-oracle/`，MSBuild 追加 `FullNetOracleNative:'true'` |
| `scripts/testing/run-api-aot-publish-linux.mjs` | 新增 `--oracle-native`（仅允许 `--host api`），透传选装契约与门禁，输出标记 `[oracle-native opt-in]` |
| `package.json` | 新增 `test:aot:publish:linux:oracle` |
| `tests/governance/native-aot-publish.test.mjs` | 双向门禁：默认发布拒绝 ODP.NET 告警；选装接受真实格式 4 条代表行；误用包名 `.Core.dll` 登记、非 Oracle 成员的 ILC/IL3000、未知 IL3050 均被拒绝；契约目录与 MSBuild 属性隔离断言 |
| `docs/development/native-aot-development-guide.md` | 9.3 节选装发布说明与命名差异提示 |
| `docs/architecture/adr/ADR-0016-oracle-native-aot-opt-in-boundary.md` | 选装边界、告警登记表（含实测条数）、未验证动态面清单 |

治理测试结果：`node --test tests/governance/native-aot-publish.test.mjs` → **16/16 通过**。

### 1.3 真实发布结果（同 SDK 镜像、同机两次发布对照）

| 维度 | 默认发布 `linux-x64` | 选装发布 `linux-x64-oracle` |
|---|---|---|
| 命令 | `node scripts/testing/run-api-aot-publish-linux.mjs` | 同命令加 `--oracle-native` |
| 门禁结论 | `Publish warning gate: 7 allowed warning(s).` | `Publish warning gate: 14 allowed warning(s) [oracle-native opt-in].` |
| manifest | 存在，无 `fullNetOracleNative` | 存在，`"fullNetOracleNative": "true"` |
| ELF 大小 | 190,742,368 字节 | 201,550,528 字节（+10,808,160，约 +5.67%） |
| 发布耗时 | 954,629 ms | 997,211 ms |

选装 ELF 校验：文件头 `7f 45 4c 46`（Linux ELF）；SHA256 `038ec570b10c3af239c61f22494eac84d8c923f75c707ad9a261395a56c2f398`。

选装发布实际 14 条告警分布（逐条取自 `artifacts/native-aot/linux-x64-oracle/publish.log`）：

| 日志 origin | 告警码 | 条数 | 归属 |
|---|---|---|---|
| `MemoryPack.Core.dll` | IL2104 / IL3053 | 1 / 1 | 基线白名单 |
| `Confluent.Kafka.dll` | IL2104 | 1 | 基线白名单 |
| `Microsoft.Data.SqlClient.Internal.Logging.dll` | IL2104 | 1 | 基线白名单 |
| `System.Configuration.ConfigurationManager.dll` | IL2104 | 1 | 基线白名单 |
| `Microsoft.Data.SqlClient.dll` | IL2104 / IL3053 | 1 / 1 | 基线白名单 |
| `Oracle.ManagedDataAccess.dll` | IL2104 | 1 | **选装登记** |
| `Oracle.ManagedDataAccess.dll` | IL3053 | 1 | **选装登记** |
| `ILC`（消息成员为 `OracleInternal.Common.ProviderConfig.TraceConfigAndEnvParams` ×2、`Oracle.ManagedDataAccess.Types.OracleUdt.GetAllReferencedAssemblies` ×3） | IL3000 | 5 | **选装登记** |

双向行为均用真实日志复核：选装门禁接受全部 14 条；默认门禁对同一份日志精确拒绝其中 7 条 ODP.NET 告警并抛出错误，基线 7 条不受影响。首次使用旧登记键（包名）的真实发布在门禁处失败、未生成 manifest，ELF 与 publish.log 保留用于定位；修正后重跑取得上表完整证据，不存在绕过门禁产出的选装 manifest。

### 1.4 原生冒烟（消费选装 ELF）

构建可移植测试程序集（显式启用 Oracle 编译常量，含 JIT Migrator）：

```powershell
dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj -c Release -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:FullNetOracleNative=true
```

在 SDK 容器内经 docker.sock 拉起兄弟 Testcontainers，以环境变量把产物定位器钉到选装目录：

```powershell
docker run --rm --name fullnet-native-oracle-smoke `
  --mount "type=bind,source=E:\wwwroot\github\Full.NET,target=/src,readonly" `
  --mount "type=bind,source=C:\Users\dai27\.nuget\packages,target=/root/.nuget/packages" `
  --mount "type=bind,source=/var/run/docker.sock,target=/var/run/docker.sock" `
  --cpus 2 --memory 12g -w /src `
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal `
  -e FULLNET_NATIVE_AOT_PUBLISH_DIR=/src/artifacts/native-aot/linux-x64-oracle/publish `
  -e FULLNET_TEST_REPOSITORY_ROOT=/src -e TMPDIR=/tmp `
  fullnet-native-aot-publish-sdk:11.0.100 `
  dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll `
  --filter "FullyQualifiedName~NativeApiAdditionalDatabaseTests" --minimum-expected-tests 2 --timeout 15m --no-ansi --progress off
```

结果：**total 2 / succeeded 2 / failed 0，duration 55s 600ms**，PostgreSql 与 Oracle 两个 DataRow 均通过；用例发现数为 2，证明 `FULLNET_TEST_ORACLE_NATIVE` 常量生效。定位器强制读取选装目录的 `publish-manifest.json` 与 ELF，任一缺失即启动失败，因此通过即证明冒烟消费的是选装产物。测试内容沿用 12-13 已建立的断言：原生 ELF 启动、JIT Migrator 迁移、重复登录与重复业务写入。

### 1.5 仍未取得 Native 证据的 ODP.NET 动态面

UDT、ODP.NET 跟踪、AQ/通知、Kerberos、TCPS 客户端证书发现、Azure/Oci/Aws/Gcp 密钥库与向量 JSON 转换。发布日志中可选云程序集（`Oracle.ManagedDataAccess.Azure/Oci/Aws/Gcp/Kerberos/ConfigFile`）的 "will always throw because: Failed to load assembly" 为 ILC 信息行而非告警，Full.NET 当前不触达这些路径，但不得声明已验证。生产仍可继续使用 JIT 部署。

---

## 二、企业申请示例 Oracle 搜索方括号转义

### 2.1 根因

`[` 仅在 SQL Server LIKE 中是通配符；在 `ESCAPE '~'` 语句里：

- Oracle 拒绝转义普通字符，旧逻辑无条件 `Replace("[", "~[")` 会触发 `OracleException` 并返回 500；
- PostgreSQL/MySQL 把 `[` 当字面量，旧逻辑不报错但属于依赖方言宽容的不规范行为。

主代码生成器的权威约定见 `src/BuildingBlocks/Full.NET.Data.CodeGeneration/Generation/CrudListQueryGenerator.cs`（`Pattern(value, DatabaseProvider provider)`：始终转义 `~ % _`，仅 `SqlServer` 分支追加 `[` 转义）。

### 2.2 修改文件（与生成器新输出逐字对齐）

| 文件 | 修改 |
|---|---|
| `samples/enterprise-request/src/Full.NET.Modules.EnterpriseRequest/Features/Search/Endpoint.cs` | 手写入口先转义 `~ % _`，仅 `database.Value.Provider == DatabaseProvider.SqlServer` 时追加 `[` 转义 |
| `Generated/EnterpriseRequest/EnterpriseRequestContracts.g.cs` | `Parameters(..., DatabaseProvider provider)` + 私有 Provider 感知 `Pattern` |
| `Generated/EnterpriseRequest/EnterpriseRequestDetailContracts.g.cs` | 同上 |
| `Generated/EnterpriseRequest/EnterpriseRequestFeature.g.cs` | 2 处调用透传 `databaseOptions.Value.Provider` |
| `Generated/EnterpriseRequest/EnterpriseRequestDetailFeature.g.cs` | 2 处调用透传 `databaseOptions.Value.Provider` |

测试基建：

- `tests/Full.NET.IntegrationTests/Migrations/SampleMigrationRecoverySupport.cs`：新增 internal `RunApplicationModule(DatabaseProvider, string connectionString)`，按嵌入资源名排序执行 `Migrations.PostgreSql.`/`Migrations.Oracle.` 下全部 .sql；PostgreSQL 用 Npgsql 单命令多语句，Oracle 用 OracleConnection 按 `";\n"` 分割逐条执行。
- `tests/Full.NET.IntegrationTests/Api/FullNetApiFactory.cs`：样例模块启用分支新增 PostgreSQL/Oracle 迁移路径，SqlServer/MySql 保持原 DbUp 路径。
- 新增 `tests/Full.NET.IntegrationTests/EnterpriseRequest/AdditionalDatabaseEnterpriseRequestSearchTests.cs`，`[DataRow(PostgreSql)] [DataRow(Oracle)]` 真实 Testcontainers 库三层断言：
  1. 手写 `GET /search?q=[Q1]` 命中播种数据、`q=[Q2]` 返回空页；
  2. 生成器主单列表 `filterTitle=[Q1]` 行为一致；
  3. 明细（样例未映射 HTTP 路由）在租户 DI 作用域内直接调用 `EnterpriseRequestDetailQueryService.ListAsync`，以 `FilterItemDescription="[机架A]"` 验证。

### 2.3 验证与反向对照

- 新测试在真实 PostgreSQL 与 Oracle 上 **2/2 通过**；连同 `EnterpriseRequestAccessMatrixTests` 共 10/10 通过。
- 反向验证：临时把 `Endpoint.cs` 还原为旧的无条件 `[` 转义后，Oracle 行稳定复现 500（`OracleException`，语句名 `enterprise_request.search.my_sql`，Provider=Oracle），PostgreSQL 行仍通过；确认守卫的必要性后已还原修复。
- 方言执行边界未变：MySQL 静态 SQL 仍由 `Full.NET.Data.Providers` 的 `ProviderSql`/`ProviderExpressions` 自动重写为 PostgreSQL/Oracle 方言，样例只维护 SqlServer/MySql 两套 SQL 资源。

---

## 三、回归记录与既有基线问题

与本次改动直接相关的回归全部通过：

- `node --test tests/governance/native-aot-publish.test.mjs`：16/16；
- 架构测试 `PostgreSql_and_Oracle_drivers_stay_in_infrastructure_and_diagnostics`：1/1；
- 新增 `AdditionalDatabaseEnterpriseRequestSearchTests`：PostgreSql/Oracle 真实库 2/2，连同 `EnterpriseRequestAccessMatrixTests` 共 10/10；
- 原生冒烟 `NativeApiAdditionalDatabaseTests`：2/2（见 1.4）。

另发现一处**与本轮改动无关的既有基线失败**，记录如下供全量回归阶段处理：

- 现象：`Full.NET.UnitTests` 的 `DiagnoseCommandTests` 在本机 401 个用例中 100 个失败；隔离复跑 `Database_options_respect_configuration_priority_and_redact_values` 12 个 DataRow 中恰好 4 个 Production 有效覆盖行失败，诊断输出含 `code_generation.cache.configuration.invalid error`（同时 `DIAG_SDK_OK ok`，排除 SDK 探测因素）。
- 根因：`Full.NET.Caching.Fusion` 的 Production/Staging 注册强制要求 `Cache:RedisConnectionString`（`ServiceCollectionExtensions.AddCachingCore`，缺失即抛 `OptionsValidationException`）；而 `DiagnoseWorkspace` 夹具只写 Database/ConnectionStrings，Production profile 的诊断仍会无条件执行缓存静态校验，最小工作区必然报错并把退出码从期望的 0 翻成 1。Development 行与期望退出码 1 的无效行不受影响，因此失败数与 Production 有效行精确对应。
- 边界佐证：专用的 `DiagnoseCachingConfigurationTests` 显式构造 Cache 配置，34/34 全部通过，证明缓存实现与 Production 约束本身正确；失败是诊断测试夹具未随 `fix(diagnose): validate declared cache configuration`（提交 759ec386f）同步补齐。本轮工作区改动不涉及缓存、诊断 CLI 与该测试项目依赖闭包，该失败在干净 HEAD 上同样成立。
- 处理建议：后续独立修复（为 Production 诊断夹具补 Cache/Realtime 配置或在该类用例中显式声明缓存预期），不纳入本次 PG/Oracle 交付范围。
- 环境备注：该测试类 56 处 CLI 调用各自派生 `dotnet --version` 探测，本机每次冷启动约 5-10 秒，整类串行耗时约 40 分钟且 CPU 占用极低，属进程启动吞吐特征而非死锁。

## 四、范围边界（本次未覆盖）

以下事项属于实施计划中的后续验收或独立实施，本次不做结论：

- 真实生产集群的 CDC 切流与回退、生产备份调度、对象桶与密钥恢复、外部回执对账、RPO/RTO 与容量压测；
- 全量回归与本批次变更的 git 提交（当前改动均未提交，提交需明确授权）；
- 现有 SQL Server/MySQL 业务数据向新库的跨库搬迁、对账与回退（当前仅支持初始化新库）；
- ODP.NET 未验证动态面（见 1.5）在 Native AOT 下的可用性；
- 第三章记录的 `DiagnoseCommandTests` 既有基线失败的修复。
