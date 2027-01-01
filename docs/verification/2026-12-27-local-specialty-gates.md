# AI、Workflow 和认证事件日志本地补验（2026-12-27）

工作区为 `E:\wwwroot\github\Full.NET` 的 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。Docker Desktop 的 Linux 引擎管道不可用。聚焦验证使用 Vue 组件测试、SQL Server Express LocalDB 和 Windows 免安装 MySQL 实例。

## Vue

在 `ui/admin` 下运行以下聚焦命令。

```powershell
pnpm exec vitest run src/components/AiAgentReconciliationPanel.test.ts src/workflow/workflow-business-command.test.ts src/workflow/WorkflowBusinessCommandEditor.test.ts --maxWorkers 2
```

3 个测试文件共 36 项通过。覆盖 AI 人工对账的独立操作权限、未知结果重试与陈旧响应，以及 Workflow 业务命令的固定动作、权威摘要和租户切换后禁止提交。组件测试使用受控客户端边界。

## SQL Server 应用验证

使用 SQL Server Express LocalDB `17.0.4025.3`。三个场景分别创建新的私有实例和测试库，实际传输为 Named pipe，使用当前 Windows 身份连接。Release 集成程序集构建零警告、零错误。临时驱动调用仓库原有测试工厂和完整断言，每个场景从空库执行迁移。 [SqlLocalDB 工具说明](https://learn.microsoft.com/en-us/sql/tools/sqllocaldb-utility?view=sql-server-ver17)

```powershell
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
& (Join-Path $run 'verify-ai-knowledge-source-localdb.ps1')
& (Join-Path $run 'verify-workflow-business-command-localdb.ps1')
& (Join-Path $run 'verify-authentication-events-localdb.ps1')
```

| 断言入口 | 结果与覆盖 |
| --- | --- |
| `AiKnowledgeFileVersionsApiAssertions.VerifyAsync` | 通过。覆盖 Host 和租户文件版本、来源下载权限、对象依赖不可用时拒读、恢复后读取原文。 |
| `WorkflowBusinessCommandApiTests.VerifyAsync` | 通过。覆盖所有者写入、回执事务故障后重投、重复回执、暂停与恢复、流程终态收敛。 |
| `AuthenticationEventAssertions.VerifyAsync` | 通过。覆盖查询权限、同时间戳游标、详情脱敏、CSV 公式转义、导出审计及审计故障时拒绝下载。 |

三个场景均完成测试库删除、私有实例停止和删除，临时对象文件及可重建构建产物也已清理。原始日志与执行脚本在系统临时目录 `fullnet-specialties-local-20261227`。

## MySQL 应用对照验证

使用 MySQL Community Server `8.0.46` Windows 免安装版，发布包通过 GnuPG 校验，签名密钥指纹与发布方文档一致。实例通过 `127.0.0.1:64118` 提供连接。三个场景各自创建空库，应用账号仅获该库权限，经原有测试工厂执行迁移和完整断言。 [Windows 免安装版说明](https://dev.mysql.com/doc/refman/8.0/en/windows-install-archive.html) · [MySQL 签名校验说明](https://dev.mysql.com/doc/refman/8.0/en/checking-gpg-signature.html)

```powershell
$run = Join-Path $env:TEMP 'fullnet-specialties-mysql-20261227'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
dotnet build (Join-Path $run 'harness/MySqlSpecialtyHarness.csproj') -c Release --nologo
& (Join-Path $run 'verify-specialties-mysql.ps1') -Repository 'E:\wwwroot\github\Full.NET' -MySqlRoot (Join-Path $run 'mysql-8.0.46-winx64')
```

Release 集成程序集和临时驱动均构建成功，零警告、零错误。驱动以集成程序集的运行时配置及依赖清单启动以下断言，每项均退出 0，覆盖范围与上表对应。

| 断言入口 | 结果 | 原始日志 |
| --- | --- | --- |
| `AiKnowledgeFileVersionsApiAssertions.VerifyAsync` | 通过 | `ai-knowledge-source.log` |
| `WorkflowBusinessCommandApiTests.VerifyAsync` | 通过 | `workflow-business-command.log` |
| `AuthenticationEventAssertions.VerifyAsync` | 通过 | `authentication-events.log` |

`mysql-cleanup.log` 记录剩余测试库为 0，服务正常退出。初次启动时，临时驱动按父进程识别监听者，因 Windows 版 MySQL 使用子进程监听而超时。修正监听者校验后重新初始化实例，三个场景均通过。原始日志、签名校验记录和临时驱动源码保存在系统临时目录 `fullnet-specialties-mysql-20261227`。

## FAQ 与知识发布续验

`docker --context desktop-linux info` 无法连接 Linux 引擎管道，`wsl.exe -l -v --all` 在 10 秒内未返回。Windows 上运行官方 `pnpm test:aot:publish:linux`，环境预检退出 1，未生成 `linux-x64` 原生产物，FAQ 和 publication 原生 E2E 未执行。

```powershell
$run = Join-Path $env:TEMP 'fullnet-native-faq-20261227'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:FullNetAotAnalysis=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
node --test tests/openapi/ai-knowledge-publication-contract.test.mjs
```

Host.Api AOT 静态分析构建零警告、零错误。OpenAPI 契约检查 2 项通过，覆盖发布与目录操作的保护元数据、发布请求的服务端字段边界。日志保存在系统临时目录 `fullnet-native-faq-20261227`。

在 SQL Server Express LocalDB `17.0.4025.3` 和 MySQL Community Server `8.0.46` 上续跑原有 JIT 场景。由临时驱动创建空库，测试工厂实际迁移，生产索引 Worker 连接独立的 Redis `5.0.14.1`。临时构建仅替换容器连接入口，使用原有业务断言和受控模型夹具。

```powershell
$fixtureTargets = Join-Path $run 'fixture/OwnedDatabase.targets'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/jit-build" "-p:CustomAfterMicrosoftCommonTargets=$fixtureTargets"
dotnet build (Join-Path $run 'harness/KnowledgeJitHarness.csproj') -c Release --nologo
& (Join-Path $run 'verify-knowledge-jit.ps1')
& (Join-Path $run 'verify-diagnose-faq.ps1')
```

| JIT 场景 | SQL Server | MySQL | 范围 |
| --- | --- | --- | --- |
| 人工修订、知识发布与 v4 历史 | 通过 | 通过 | Host 和租户的完整索引代次、发布及历史来源追溯 |
| FAQ 生命周期 | 复测通过 | 复测通过 | Host 和租户的修订、索引、审核、发布、撤回与来源保护，含真实根锁等待、任务行锁可用及取消后事务排空 |

首次运行在请求 Redis 容器时被环境阻断。接入单独的 Redis 后，SQL Server publication 和 MySQL publication 均通过。SQL Server FAQ 在应用连接池关闭时记录 `ai.knowledge.index_unavailable`，MySQL FAQ 的根锁观察器仍调用了容器路径。恢复原夹具默认的应用连接池，并把 MySQL 根锁观察器指向当次独立实例后，两个 FAQ 用例均退出 0，保留原断言与超时配置。`jit-run.log`、`faq-diagnostic-run.log`、四个场景日志和 FAQ 有界 SQL 跟踪均保留在同一系统临时目录。测试库均已删除，独立 SQL Server、MySQL 和 Redis 实例已停止。

MySQL 压测、开环、Soak、Oracle、真实邮件及支付渠道和现场 7 项仍未验证。

官方 SQL Server 2K 沿用 `LoadBudgetsMet`，应用在途峰值为 1,770，联合报告为 `TargetNotObserved`，容量状态为 `Capacity-not-verified`。CDC 切流关闭。

## 双库 2K 开环通过后的专项差集

SQL Server 和 MySQL 后续均取得 `SampledTargetAndLoadBudgetsMet`。容量仍为 `Capacity-not-verified`，CDC 切流关闭。见[双库 2K 开环记录](2026-12-27-dual-provider-open-loop-2k.md)。

沿用隔离 SQL Server Express LocalDB `17.0.4025.3` 和回环 MySQL `8.0.46`。临时驱动仅替换容器接线，每个用例创建独立空库并执行正常迁移和播种。Vue 浏览器用例使用真实 Kestrel、应用授权和数据库。AI 对账重放在人为丢失首个浏览器响应后重新提交同一对账请求，真实服务端账本、版本和终态事件由数据库查询确认。

| 聚焦场景 | SQL Server | MySQL |
| --- | --- | --- |
| AI 人工对账重放与账本刷新 | 浏览器通过 | 浏览器通过 |
| Workflow 双方协作授权 | 浏览器通过 | 该浏览器测试仅声明 SQL Server |
| 认证事件保留清理及分批边界 | 通过 | 通过 |
| 认证事件列表与详情、陈旧查询回包、只读与导出权限 | 修复后 3/3 通过 | 修复后 3/3 通过 |
| 旧审计目录修复与重复执行幂等 | 通过 | 通过 |

认证事件浏览器首轮有 2 项通过，1 项在只读账号打开菜单时失败。账号的认证事件列表 API 已返回 200，但持久化审计目录使用 `auditing.timeline.read`，导致有 `identity.authentication_events.read` 的角色看不到子页面。修复后框架审计目录使用 `identity.navigation.read` 分组，叶子页及 CSV 操作仍按各自精确权限授权。目录同步只修复使用旧时间线权限的框架 Host 审计目录，Baseline 菜单种子升至版本 8。双库复测均将同一目录恢复为旧状态后经真实菜单同步接口修复，并验证第二次同步不再递增版本。

```powershell
pnpm test:dotnet:unit -- --filter 'FullyQualifiedName~Full.NET.UnitTests.Identity.HostNavigationCatalogSyncServiceTests' --minimum-expected-tests 9
& (Join-Path $run 'verify-specialty-difference-localdb.ps1')
& (Join-Path $run 'verify-specialty-difference-mysql.ps1') -Repository 'E:\wwwroot\github\Full.NET' -MySqlRoot (Join-Path $run 'mysql-8.0.46-winx64')
& (Join-Path $run 'verify-auditing-navigation-fix-localdb.ps1')
& (Join-Path $run 'verify-auditing-navigation-fix-mysql.ps1') -Repository 'E:\wwwroot\github\Full.NET' -MySqlRoot (Join-Path $run 'mysql-8.0.46-winx64')
```

聚焦单测 9 项通过，零跳过。最终 Release 集成测试构建零警告、零错误。本地集成构建使用 `-p:NuGetAudit=false`，未覆盖包漏洞审计。原始失败、后续通过、浏览器 JSON 和数据库清理记录位于系统临时目录 `fullnet-specialties-difference-20261227`。

PostgreSQL 18.3 使用冻结基线中的 `fn_identity_navigation` 表定义，在独立的 Unix socket 实例中执行同一条修复 SQL 的参数化版本。首次更新命中 1 行，第二次命中 0 行；断言确认租户目录、自定义目录和使用其他权限的系统目录未被改动。这个结果覆盖 PostgreSQL SQL 执行与幂等性，Oracle 的对应修复未取得执行证据。

## WSL Linux Native AOT FAQ 和知识发布

Windows 上的 `pnpm test:aot:publish:linux` 再次因 Docker Linux 引擎管道缺失退出 1。随后 WSL Ubuntu 26.04.1 能运行，并可从 `/mnt/e/wwwroot/github/Full.NET` 读取本轮源码。使用隔离的 Microsoft .NET SDK 11.0.100、Ubuntu clang 21.1.8、ICU 78.2 和 zlib。以相同的 `linux-x64`、`SelfContained=true`、`FullNetPublishMode=NativeAot` 参数执行 Linux 宿主发布，退出 0。工具链和输出位于独立临时目录，未更改 WSL 系统包安装状态。[.NET 11.0.100 发布说明](https://github.com/dotnet/core/blob/main/release-notes/11.0/11.0.0/11.0.0.md)

```bash
dotnet restore src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj \
  -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=true -p:FullNetPublishMode=NativeAot \
  -p:UseArtifactsOutput=true -p:ArtifactsPath="$work/build"
dotnet publish src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj \
  -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=true -p:FullNetPublishMode=NativeAot \
  -p:UseArtifactsOutput=true -p:ArtifactsPath="$work/build" --no-restore -o "$work/publish"
python3 "$run/run-native-knowledge-linux.py" "$run"
```

`Full.NET.Host.Api` 是可执行的 x86-64 ELF，大小 190,930,048 字节，SHA-256 为 `71d3fcb601d9bb3796ca67967fb05592283bbbc59b5f2c12ce8b251006cbc067`。使用仓库 `validatePublishWarnings` 检查了发布日志，7 个第三方程序集级告警均命中既有白名单，无新增告警豁免。原生构建与测试构建分别使用同一工作区的产物；并行的 Oracle 相关工作区变更晚于 Host.Api 编译，本轮结果只覆盖实际执行的 MySQL 场景。

MySQL Community 8.4.8 与 Redis 8.0.5 由驱动在 WSL 独立环回端口启动。驱动把容器夹具的连接入口指向当轮隔离实例，直接调用仓库的原生测试方法。原生 Host.Api 从 ELF 外部进程启动并处理实际 HTTP；索引 Worker 使用测试中原有的 JIT 宿主。

| 原生外部进程场景 | 提供程序 | 结果 |
| --- | --- | --- |
| `NativeHumanKnowledgePublicationE2ETests.Native_human_generation_publication_and_v4_history_preserve_complete_provenance` | MySQL | 退出 0，Host 和租户文本发布及历史来源追溯通过 |
| `NativeKnowledgeFaqLifecycleE2ETests.Native_faq_revision_index_review_publish_and_revoke_preserve_provenance` | MySQL | 退出 0，FAQ 修订、真实索引、审核、发布、撤回及来源保护通过 |

两个用例的测试库均已删除，原生进程、MySQL 和 Redis 均已停止。系统临时目录 `fullnet-specialties-difference-20261227` 保留 `wsl-native-publish.log`、`wsl-native-warning-gate.log`、`wsl-native-knowledge-run.log`、两个场景日志及 `native-process-evidence/` 中的原生进程日志。SQL Server 对应原生用例仍未执行，本轮 SQL Server 环境为 Windows LocalDB 命名管道。完整 Native AOT 矩阵、Soak、现场 7 项和真实邮件及支付渠道保持未验证。

Windows 的私有 LocalDB 实例和 MySQL 测试库均已清理。Windows 与 WSL 的可重建构建、原生二进制和临时数据库已移除，保留 `wsl-native-artifact.txt` 中的文件类型、大小和 SHA-256。

## SQL Server Native AOT FAQ 和知识发布

使用当前工作区源码、WSL Ubuntu 26.04.1 和 .NET SDK 11.0.100 重建 `linux-x64` Release API，发布参数为 `SelfContained=true` 和 `FullNetPublishMode=NativeAot`。产物为 x86-64 ELF，大小 190,934,160 字节，SHA-256 为 `0d812304acb7024351aad6c86285e000ac01b9d37b3eb6fe6f529ec4ad889f16`。`validatePublishWarnings` 接受 7 个已登记的第三方告警。发布进程在 ELF 生成后仍未退出，后续停止了该进程。聚焦 Release 集成程序集在修复 WSL 测试目录挂载后重建成功，零警告、零错误。

```powershell
$run = Join-Path $env:TEMP 'fullnet-native-sqlserver-20261227'
$linuxRun = ('/home/dai27/.cache/fullnet-native-sqlserver-20261227/host-c' + $run.Substring(2)).Replace('\', '/')
wsl.exe -d Ubuntu --exec bash "$linuxRun/publish-native-sqlserver.sh"
wsl.exe -d Ubuntu --exec bash "$linuxRun/retry-native-test-consumer.sh"
dotnet build (Join-Path $run 'windows-pipe-relay/PrivateSqlPipeRelay.csproj') -c Release --nologo
& (Join-Path $run 'verify-localdb-interop.ps1') -LinuxRunner "$linuxRun/run-sqlserver-native-cases.sh"
```

`$linuxRun` 指向 WSL 内的任务专用挂载目录。测试使用私有 SQL Server Express LocalDB `17.0.4025.3` 和 WSL 环回 Redis `8.0.5`。临时转接从 WSL 环回 TCP 到 Windows 命名管道，连接只在本地开放。LocalDB 命名管道的探测会话报告 `encrypt_option=FALSE`。原始字节流转接在多包迁移时断开，按 TDS 包边界写入命名管道后，SqlClient 探测、真实库迁移和原有业务断言均通过。[TDS 传输规范](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-tds/fd30432f-71b2-488c-b30f-19737d76d970)

| SQL Server 原生外部进程场景 | 结果 |
| --- | --- |
| `NativeHumanKnowledgePublicationE2ETests.Native_human_generation_publication_and_v4_history_preserve_complete_provenance` | 退出 0，Host 和租户人工修订、发布与 v4 历史来源追溯通过 |
| `NativeKnowledgeFaqLifecycleE2ETests.Native_faq_revision_index_review_publish_and_revoke_preserve_provenance` | 退出 0，Host 和租户 FAQ 修订、索引、审核、发布、撤回通过，根锁等待、任务锁可用和取消后事务排空通过 |

测试库均已删除，私有 LocalDB、原生 API 和 Redis 已停止。任务专用挂载已卸载，可重建工具链、构建和下载文件已清理。`wsl-native-sqlserver-framed-transport.log`、`native-sqlserver-*.log`、`wsl-native-artifact.txt` 和 `native-sqlserver-process-evidence/` 位于该系统临时目录。

## Oracle 审计目录修复 SQL

Docker Linux 引擎恢复后，使用本地 `gvenzl/oracle-free:23-slim-faststart` 镜像启动独立容器，无宿主端口发布。Oracle 报告版本 `23.26.4.0.0`。临时夹具直接采用仓库 Oracle 基线的 `fn_identity_navigation` DDL，并执行 `RepairAuditingDirectoryPermission` 中的实际更新。首轮夹具在同一个 Host 范围重复插入相同路由，被基线唯一约束拒绝。复测在同一 Host 行上分别模拟框架、自定义和其他权限状态，租户行始终同时存在。

```powershell
& (Join-Path $run 'verify-oracle-desktop-isolated.ps1')
```

`sqlplus` 退出 0。首次更新命中 1 行，第二次命中 0 行。带其他权限的系统 Host 行和自定义 Host 行均命中 0 行，租户行的权限、版本和更新时间保持原值。容器、临时卷和内部网络均已清理，原始记录为 `oracle-navigation-desktop-counts.log`。本轮覆盖 Oracle 修复 SQL 执行及幂等性。

SQL Server 和 MySQL 继续沿用此前官方 10 分钟 2K 闭环、开环采样结果。本轮未重跑压测。持续 2,000 在途、Soak、完整容量清单、完整 Native AOT 矩阵、现场 7 项及真实邮件和支付渠道仍未验证。容量保持 `Capacity-not-verified`，CDC 切流关闭。
