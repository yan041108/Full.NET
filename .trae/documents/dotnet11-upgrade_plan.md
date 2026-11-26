# 升级到 .NET 11 实施计划

## 一、.NET 11 更新分析（调研结论）

> 来源均为微软官方（devblogs.microsoft.com / learn.microsoft.com / dotnet.microsoft.com / github.com/dotnet），交叉验证一致。

### 1. 发布与支持
- **GA 日期**：2026-11-10（与 .NET Conf 2026 同步），**SDK 11.0.100 / 运行时 11.0.0**。
- **支持类型**：STS（标准期限支持），免费支持 2 年，终止支持 **2028-11-14**。
- 同时 .NET 8（LTS）与 .NET 9（STS）于 2026-11-10 EOL；**.NET 10 仍为 LTS、受支持至 2028-11-14**，故本项目可选择稳妥留在 10，或跟进 11 获得新特性。

### 2. C# 15（net11.0 默认）
- 集合表达式参数（`with(...)`）、联合类型（`union`）、封闭层次结构（`closed`）、扩展索引器、带标签的 break/continue、内存安全（预览，需 `preview` + `updated-memory-safety-rules`）。
- 项目 `LangVersion=latest` 会自动切到 C# 15。

### 3. 运行时 / BCL
- **Runtime Async V2**：运行时原生异步，`<Features>runtime-async=on</Features>` 启用。
- JIT 多方面优化；**最低硬件基线提升到 x86-64-v2**（x86/x64）与 Arm64 LSE；ReadyToRun 升至 x86-64-v3 / armv8.2-a+RCPC —— 不满足的旧硬件无法运行。
- BCL 新 API：Zstandard 压缩、四个零拷贝内存流、`System.Text.Json` 支持 union/JSONL、LINQ `FullJoin`、`Decimal32/64/128`、异步数据注解验证、`X25519DiffieHellman`、AES Key Wrap、HTTP 请求体压缩、类型化 DNS 解析等。

### 4. ASP.NET Core
- Blazor 多项更新、**自动 CSRF 防护**（基于 Sec-Fetch-Site/Origin，默认保护表单绑定的 Minimal API 与 MVC antiforgery 操作；JSON 绑定不变）。
- Minimal API / MVC 的 body 支持 C# union。
- **`Microsoft.OpenApi` 从 2.x 升级到 3.x（对象模型破坏性变更）**，自定义 transformer 需迁移。

### 5. Native AOT
- 更快接口分发、SDK 默认启用 AOT CLI 入口、Runtime Async 支持 AOT/ReadyToRun。
- 破坏性：AOT 拒绝非 blittable 的 `UnmanagedCallersOnly` 签名；Unix 原生库输出加 `lib` 前缀。

### 6. 关键破坏性变更与过时
- 总览：https://learn.microsoft.com/en-us/dotnet/core/compatibility/11 （文档注明仍在完善）。
- **SYSLIB0064**：`RSACryptoServiceProvider.Encrypt(Byte[],Boolean)` / `Decrypt(...)` 过时（自定义诊断 ID，不能用 CS0618 抑制）。
- EF Core 11 移除 Newtonsoft.Json 依赖；VSTest 移除 Newtonsoft.Json 依赖。
- ASP.NET Core 专项迁移指南：https://learn.microsoft.com/en-us/aspnet/core/migration/100-to-110

---

## 二、仓库现状调研结论

- **规模**：112 个 `.csproj`；目标框架集中在 [Directory.Build.props](file:///e:/wwwroot/github/Full.NET/Directory.Build.props) 的 `<TargetFramework>net10.0</TargetFramework>`。
- **SDK 钉版本**：[global.json](file:///e:/wwwroot/github/Full.NET/global.json) 钉 `10.0.100`，`rollForward=latestFeature`，`allowPrerelease=true`。
- **集中包管理**：[Directory.Packages.props](file:///e:/wwwroot/github/Full.NET/Directory.Packages.props) 约 80 个包，其中微软系大量停在 `10.0.x`。
- **编译门禁严格**：`TreatWarningsAsErrors=true` + `AnalysisLevel=latest` + `LangVersion=latest` —— 升级后新分析器/警告可能直接让构建失败。
- **重 Native AOT 投入**：[Directory.Build.targets](file:///e:/wwwroot/github/Full.NET/Directory.Build.targets) 定义 `FULLNET_AOT_COMPILE` 条件；多条 AOT 专项 CI 工作流与治理契约测试。
- **本机已装 SDK**：9.0.319、10.0.402；**尚未安装 11.0.100**。

### 风险扫描结果（已核查）
| 风险项 | 结论 |
|---|---|
| `Microsoft.OpenApi` 2.x→3.x | ⚠️ **直接使用**但**大概率低破坏**：静态比对官方公共 API 清单（2.13.1 vs 3.11.1）后，[FullNetOpenApiExtensions.cs](file:///e:/wwwroot/github/Full.NET/src/BuildingBlocks/Full.NET.Hosting/OpenApi/FullNetOpenApiExtensions.cs) 所用的 `OpenApiInfo`/`OpenApiSecurityScheme`/`OpenApiSchema`(Required/Enum/Format/Pattern/Type)/`JsonSchemaType`/`SecuritySchemeType`/`ParameterLocation`/`OpenApiSecurityRequirement`/`OpenApiSecuritySchemeReference` **均未变更**，且代码用 `JsonNode`/`JsonValue.Create` 而非已移除的 `OpenApiString`；AspNetCore.OpenApi 11.0 的 Transformer 签名与上下文类型也不变。该文件很可能零改动；需编译验证并扫描 17 个测试文件是否用到已移除 API（`OpenApiAny`/`OpenApiString`、`OpenApiXml.Attribute/Wrapped`、`ParseNode`、把 `Content` 强转为 `OpenApiMediaType`）。 |
| SYSLIB0064 加密过时 | ✅ 未使用 `RSACryptoServiceProvider.Encrypt/Decrypt`（命中的均为 AesGcm/微信支付解密），不受影响。 |
| AOT 非 blittable `UnmanagedCallersOnly` | ✅ 全仓库无此用法，不受影响。 |
| Newtonsoft.Json 直接依赖 | ✅ 无任何 csproj 直接引用，EF Core/VSTest 移除该依赖影响低。 |
| 多目标 `<TargetFrameworks>` | ✅ 无多目标项目。 |
| 硬件基线 x86-64-v2 | ⚠️ 本机 i9-14900K / WSL2 满足；需确认生产服务器与 CI runner 满足。 |

---

## 三、待变更文件与模块清单

### A. 核心 TFM / SDK（一处生效，全局覆盖）
- [Directory.Build.props](file:///e:/wwwroot/github/Full.NET/Directory.Build.props)：`net10.0` → `net11.0`
- [global.json](file:///e:/wwwroot/github/Full.NET/global.json)：SDK `10.0.100` → `11.0.100`（保留 `rollForward`/`allowPrerelease`）
- 5 个显式覆盖 TFM 的测试/fixture csproj：`net10.0` → `net11.0`
  - `tests/Tools/Full.NET.CacheBackplaneProbe/Full.NET.CacheBackplaneProbe.csproj`
  - `tests/Tools/Full.NET.CodeGeneration.Fixtures/Full.NET.CodeGeneration.Fixtures.csproj`
  - `tests/deployment/fixtures/keyring-process/Full.NET.CandidateKeyRingProbe.csproj`
  - `tests/deployment/fixtures/oci-runtime/Full.NET.OciRuntimeFixture.csproj`
  - `tests/templates/support/created-app-outbox-probe/CreatedAppOutboxProbe.csproj`
- **保持不变**：`src/Generators/Full.NET.Messaging.Generators/Full.NET.Messaging.Generators.csproj` 必须留在 `netstandard2.0`（源码生成器/分析器在编译器进程内运行，不能升 TFM）。

### B. 中央包版本（Directory.Packages.props）—— 已查实精确版本

> 数据来源：nuget.org flatcontainer API + nupkg 内容解析（截至 2026-11-23）。"含 net11"指该版本 nupkg 的 `lib/` 或 `ref/` 下存在 `net11.0`。

**B1. 微软系：必须从 10.x 升到 11.x（均已含 net11.0 目标）**

| 包 | 当前版本 | 目标版本 | 含 net11 |
|---|---|---|---|
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.10 | 11.0.0 | ✅ |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.10 | 11.0.0 | ✅ |
| Microsoft.AspNetCore.OpenApi | 10.0.10 | 11.0.0 | ✅（传递依赖 Microsoft.OpenApi ≥3.11） |
| Microsoft.AspNetCore.SignalR.Client | 10.0.10 | 11.0.0 | ✅ |
| Microsoft.AspNetCore.SignalR.Common | 10.0.13 | 11.0.0 | ✅ |
| Microsoft.AspNetCore.SignalR.StackExchangeRedis | 10.0.15 | 11.0.0 | ✅ |
| Microsoft.AspNetCore.TestHost | 10.0.10 | 11.0.0 | ✅ |
| Microsoft.Extensions.AI.Abstractions | 10.9.0 | 11.0.1 | ✅ |
| Microsoft.Extensions.Caching.Hybrid | 10.8.0 | 11.0.1 | ✅ |
| Microsoft.Extensions.Caching.StackExchangeRedis | 10.0.10 | 11.0.0 | ✅ |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.Configuration.Binder | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.DependencyInjection | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.15 | 11.0.0 | ✅ |
| Microsoft.Extensions.Diagnostics.HealthChecks | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.Hosting.Abstractions | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.Http.Resilience | 10.8.0 | 11.0.1 | ✅ |
| Microsoft.Extensions.Logging.Abstractions | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.Options | 10.0.15 | 11.0.0 | ✅ |
| Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.Extensions.ServiceDiscovery | 10.8.0 | 11.0.1 | ✅ |
| System.DirectoryServices.Protocols | 10.0.0 | 11.0.0 | ✅ |
| System.Security.Cryptography.Pkcs | 10.0.14 | 11.0.0 | ✅ |
| Microsoft.OpenApi | 2.10.0 | **3.11.1** | 包本身无 net11（最高 net8），被 AspNetCore.OpenApi 11.0 引用；版本号独立于 .NET |

**B2. 第三方：已发布含 net11.0 的版本，建议同步升级**

| 包 | 当前版本 | 目标版本 | 备注 |
|---|---|---|---|
| Scalar.AspNetCore | 2.16.13 | **3.2.0** | ⚠️ 2→3 **大版本跳变**，需审阅 Scalar 3.x 破坏性变更（见风险） |
| Serilog.AspNetCore | 10.0.0 | 11.0.0 | 含 net11 |

**B3. 第三方：尚无 net11 目标，靠 net10→net11 向前兼容运行；可升到各自最新稳定版（仍为 net10 目标）或保留现状**

| 包 | 当前版本 | 最新稳定版 | 最高 lib TFM | 建议 |
|---|---|---|---|---|
| Dapper | 2.1.79 | 2.1.100 | net10.0 | 升到 2.1.100 |
| Dapper.AOT | 1.0.48 | 1.1.0 | net10.0 | 升到 1.1.0（AOT 关键依赖，建议跟进） |
| Confluent.Kafka | 2.15.0 | 2.16.0 | net10.0 | 升到 2.16.0（4.x alpha 线不建议生产用） |
| Microsoft.Data.SqlClient | 7.0.2 | 7.1.2 | net10.0 | 升到 7.1.2（8.0 仅 preview） |
| Microsoft.CodeAnalysis.CSharp | 5.0.0 | 5.12.0 | net10.0 | Roslyn 版本独立；升到 5.12.0 以匹配 .NET 11 SDK 自带编译器，确认源码生成器/分析器兼容 |
| ZiggyCreatures.FusionCache | 2.9.0 | 2.10.0 | net10.0 | 升到 2.10.0 |
| MemoryPack | 1.21.4 | 1.22.0 | 元包 | 升到 1.22.0 |
| Microsoft.Agents.AI | 1.20.0 | 1.28.0 | net10.0 | 升到 1.28.0 |
| ModelContextProtocol / AspNetCore | 2.2.0 | 2.4.0 | net10.0 | 升到 2.4.0 |
| MailKit | 4.17.0 | 5.0.0 | net10.0 | ⚠️ 4→5 大版本，需审阅破坏性变更；可先保留 4.17.0 验证通过后再升 |
| MQTTnet | 4.3.7.1207 | 5.2.0.1603 | net10.0 | ⚠️ 4→5 大版本，API 变动大；建议先保留 4.3.x，主升级稳定后单独推进 |
| OpenIddict.* | 7.7.0 | 7.9.0（稳定）/ 8.0.0-preview.6（含 net11） | net10.0 | **建议停在 7.9.0 稳定版**（向前兼容），不跳 8.0 preview；待 8.0 GA 后再升 |

> 原则：net10 程序集可在 net11 运行时上向前兼容运行，B3 类包不阻塞主升级。大版本跳变（Scalar / MailKit / MQTTnet）建议与主升级解耦，先验证主链路再单独推进。

### C. OpenApi 3.x 迁移（大概率零代码改动，以编译+测试验证为准）

> 静态核验依据：官方公共 API 清单 v2.13.1 vs 3.11.1 逐类型 diff（https://raw.githubusercontent.com/microsoft/OpenAPI.NET/main/src/Microsoft.OpenApi/PublicAPI.Shipped.txt 对比 v2.13.1 tag），以及 AspNetCore.OpenApi 10.0.15 与 11.0.0 的 Transformer 签名对比（结论：一致）。

- [FullNetOpenApiExtensions.cs](file:///e:/wwwroot/github/Full.NET/src/BuildingBlocks/Full.NET.Hosting/OpenApi/FullNetOpenApiExtensions.cs)：用到的对象模型 API 在 3.x **均未变更**，且 `ApplyStableStringEnumAsync` 已用 `JsonNode`/`JsonValue.Create`（3.x 推荐写法，不依赖已移除的 `OpenApiString`）。**全仓库 `.cs` 扫描已确认无任何代码使用 3.x 移除/变更的 API**（`OpenApiAny`/`OpenApiString`/`OpenApiXml`/`ParseNode`/`Content` 强转均无命中）；`IOpenApiSecurityScheme` 仅作字典值类型使用、未自定义实现，故 3.x 新增的 `Deprecated` 成员不影响。**编译层面确定零改动**；剩余仅行为验证——契约断言测试解析生成的 OpenAPI JSON，需确认 3.x 序列化输出未改变被断言的属性。
- ~~需扫描确认 17 个测试文件未使用 3.x 已移除 API~~ **已完成**：全仓库 `.cs` 扫描无 `OpenApiAny`/`OpenApiString`/`OpenApiXml`/`ParseNode`/`OpenApiMediaType` 强转命中，17 个测试文件在编译层面不受影响；仅需在升级后运行契约断言测试确认序列化行为一致。
- 17 个文件清单：`tests/Full.NET.IntegrationTests/Api/OpenApiDocument*`（11 个）、`tests/Full.NET.IntegrationTests/Document/Document*`（5 个）、`tests/Full.NET.ArchitectureTests/OpenApiOperationIdentityRulesTests.cs`。
- 参考：官方升级指南 https://github.com/microsoft/OpenAPI.NET/blob/main/docs/upgrade-guide-3.md ；破坏性变更说明 https://learn.microsoft.com/aspnet/core/breaking-changes/11/microsoft-openapi-3x 。

### D. Docker 镜像
- `eng/docker/Dockerfile`：`ARG DOTNET_VERSION=10.0` → `11.0`
- `eng/docker/Dockerfile.api-native-aot-linux-sdk`：`sdk:10.0.404` → `11.0.100`
- `deploy/containers/log-consumer.Dockerfile`：`10.0` → `11.0`
- 3 个 `runtime-deps@sha256:...` 摘要固定的 Dockerfile（AOT self-contained 运行时依赖）：`src/Tools/Full.NET.Ai.DocxParser/`、`src/Tools/Full.NET.Ai.PdfParser/`、`tests/ai-evaluation/pdf-sandbox/probe/` —— 刷新 digest 到 11.0 对应值。
- `eng/testing/test-matrix.json`：`sdk:10.0`（×2）→ `11.0`
- `scripts/testing/api-native-aot-publish-contract.mjs`、`tests/ai-parsing/run-native-generation.mjs`：`sdk:10.0.404` → `11.0.100`
- `tests/deployment/cache_cluster_runtime_test.py`：`RUNTIME_IMAGE aspnet:10.0` → `11.0`

### E. CI 工作流（14 个 yml，`dotnet-version: 10.0.x` → `11.0.x`）
- `.github/workflows/ci.yml`（7 处）
- 其余 13 个：`dotnet-unit-focused`、`helm-runtime-focused`、`jobs-capacity`、`kafka-capacity`、`linux-jit-candidate`、`linux-oci-import`、`sqlserver-cdc-nightly`、`api-native-aot-linux`、`dotnet-aot-focused`、`dotnet-integration-focused`、`native-notifications-focused`、`worker-native-aot-linux`、`workflow-calendar-native-focused`
- `api-native-aot-linux.yml` 另有 `docker pull sdk:10.0.404` 需同步。

### F. 测试契约与版本字面量（升级后会断言失败，需同步）
- `tests/governance/native-aot-sdk-security.test.mjs`：断言 `minimumSdkVersion='10.0.404'`、`sdkImage`、`publishSdkImage` → 更新为 11.x。
- `tests/governance/native-aot-publish.test.mjs`：AOT 警告路径断言含 `lib/net10.0/` → 更新。
- 约 25 处 `.mjs`/`.cs` 中硬编码 `bin/Release/net10.0/...` 输出路径 → `net11.0`（`tests/templates/**`、`tests/testing/**`、`tests/e2e/**`、`tests/Full.NET.IntegrationTests/**` 等）。
- `tests/dotnet-audit-policy.test.mjs`：`framework='net10.0'`（×3）。
- `tests/Full.NET.ArchitectureTests/NativeAotPublishingRulesTests.cs`：错误消息字符串含 `net10.0`（×2）。
- `tests/Full.NET.IntegrationTests/CodeGeneration/ModuleIntegrationCompilationTests.cs`：内嵌 csproj 字符串 `net10.0`（×2）。
- `tests/Full.NET.UnitTests/CodeGeneration/Diagnose*.cs`：大量 `10.0.100` 字面量（SDK 探测逻辑的测试数据）—— 审视：反映"当前项目 SDK"的断言改为 11.0.100；纯版本字符串解析的历史数据可保留。
- `tests/templates/diagnose-app.test.mjs`：已含 `['11.0.100', false]` 用例（断言 11.0.100 不被 10.x 规则接受），升级后该语义反转，需调整规则与断言。
- `packages.lock.json`（含 `net10.0`）：restore 时自动重新生成，无需手改。

### G. 文档（低优先级，可选同步）
- `code-wiki/hosts-and-deployment.md`：`ARG DOTNET_VERSION=10.0` → `11.0`。
- `docs/verification/**`：历史验证记录，**建议保留不改**（作为历史证据）。

---

## 四、实施步骤（依赖顺序）

> 前置：在本机 / WSL2 / CI runner 安装 .NET SDK **11.0.100**。本仓库工作区当前为非信任状态，不自动执行安装命令，由用户侧完成或授权后执行。

1. **环境准备**：确认 `dotnet --list-sdks` 含 11.0.100；确认生产/CI 硬件满足 x86-64-v2。
2. ~~**查版本表**~~ **已完成**：精确版本与 net11 兼容性见第三节 B 表（B1 微软系 11.x、B2 Scalar 3.2.0/Serilog 11.0.0、B3 第三方最新稳定版）。
3. **改 TFM 与 SDK**：更新 `Directory.Build.props`（`net11.0`）、`global.json`（`11.0.100`，保留 rollForward/allowPrerelease）、5 个覆盖 TFM 的测试 csproj；生成器保持 `netstandard2.0`。
4. **改中央包版本**（按 B 表精确替换 `Directory.Packages.props`）：
   - B1：微软系全部 10.x → 11.0.x（见 B1 表）；`Microsoft.OpenApi` 2.10.0 → 3.11.1。
   - B2：`Scalar.AspNetCore` 2.16.13 → 3.2.0（**先审阅 Scalar 3.x 破坏性变更**，见风险）；`Serilog.AspNetCore` 10.0.0 → 11.0.0。
   - B3 小版本跟进（不阻塞、向前兼容）：Dapper 2.1.100、Dapper.AOT 1.1.0、Confluent.Kafka 2.16.0、Microsoft.Data.SqlClient 7.1.2、Microsoft.CodeAnalysis.CSharp 5.12.0、FusionCache 2.10.0、MemoryPack 1.22.0、Microsoft.Agents.AI 1.28.0、ModelContextProtocol 2.4.0、OpenIddict.* → 7.9.0。
   - **暂不大版本升级**：MailKit 留 4.17.0、MQTTnet 留 4.3.x（与主升级解耦，主链路全绿后单独推进）。
5. **还原 + 首次构建**：`dotnet restore` + `dotnet build`（带 `TreatWarningsAsErrors`），收集并修复 C# 15 / 新分析器暴露的全部警告与过时错误。
6. **OpenApi 3.x 验证**：按第三节 C，预计 `FullNetOpenApiExtensions.cs` 零改动；编译后扫描 17 个测试文件是否用到 3.x 已移除 API（`OpenApiAny`/`OpenApiString`、`OpenApiXml.Attribute/Wrapped`、`ParseNode`、`Content` 强转）并局部修正；跑 OpenAPI 契约断言测试全绿；同步验证 Scalar 3.x 文档页渲染正常。
7. **同步基础设施字面量**：更新 Docker 镜像（含 digest 刷新）、CI workflow 的 `dotnet-version`、测试治理断言与 `net10.0` 路径字面量。
8. **全量验证**：单元测试 → 集成测试 → AOT 发布（API/Worker）→ AOT 治理契约测试 → 模板生成 e2e。
9. **文档同步**：更新 `code-wiki/hosts-and-deployment.md`；历史验证文档保留。
10. **回归与收尾**：确认无遗留 10.x 运行时引用；记录仍暂留 10.x 的第三方包待跟进项。

---

## 五、依赖与注意事项

- `LangVersion=latest` 会自动启用 C# 15；新语言特性不会强制改写现有代码，但新警告会因 `TreatWarningsAsErrors` 升级为错误。
- `AnalysisLevel=latest` 会引入 .NET 11 新分析器规则，需预留修复警告的工作量。
- 源码生成器（netstandard2.0）**不能**升 TFM，否则编译器加载失败。
- AOT 发布依赖 `Dapper.AOT` 拦截器命名空间等配置（见 Directory.Build.targets），升级后需确认仍正常生成。
- `Microsoft.OpenApi` 3.x 与 `Scalar.AspNetCore` 的兼容性是 OpenAPI 链路能否跑通的关键，必须先验证再合并。
- 第三方包若暂未提供 net11 目标，net10 程序集可在 net11 运行时向前兼容运行，不阻塞主升级，但需记录跟进。

---

## 六、验证

- `dotnet build`（解决方案全量，Release + AOT 分析配置）零错误零警告。
- `dotnet test` 单元测试全绿。
- 集成测试（含 OpenAPI 契约断言、AOT 发布探测）全绿。
- `FullNetAotAnalysis=true` / `FullNetPublishMode=NativeAot` 下 API 与 Worker 成功发布原生产物。
- 治理契约测试（`tests/governance/*.mjs`）全绿。
- 模板生成 e2e（`tests/templates/**`、`tests/e2e/**`）通过。
- 容器构建：`eng/docker/Dockerfile` 与 AOT SDK 镜像在 11.0 下构建成功。

---

## 七、风险与对策

| 风险 | 对策 |
|---|---|
| OpenApi 3.x 对象模型迁移 | **风险低**：静态核验确认本项目所用 API 未变、Transformer 签名不变；升级后以编译 + OpenAPI 契约断言测试验证为准，若个别测试用到已移除 API 则按指南局部修正。 |
| `TreatWarningsAsErrors` 下新警告大面积阻塞 | 先全量 build 收集清单，按分析器类别批量修复；必要时对个别无意义警告在 `.editorconfig` 中精确定级（不整体关闭门禁）。 |
| 生产硬件不满足 x86-64-v2 | 升级前核查生产服务器 CPU 指令集；不满足则暂缓部署或升级硬件。 |
| **Scalar.AspNetCore 2→3 大版本跳变** | 3.2.0 才含 net11；先审阅 Scalar 3.x 破坏性变更（UI 配置/端点 API），在分支验证 Scalar 文档页与 OpenAPI 渲染正常后再合并；若风险高可暂留 2.16.13 靠向前兼容，待验证后再升。 |
| **MailKit 4→5 / MQTTnet 4→5 大版本跳变** | 与主升级解耦：主升级阶段保留 4.x 稳定版（向前兼容运行），主链路全绿后再单独推进大版本升级并全量回归对应模块。 |
| 第三方包（OpenIddict / Dapper.AOT 等）无 net11 目标 | 保留 10.x 引用利用向前兼容；OpenIddict 停 7.9.0 稳定版不跳 preview；记录跟进清单；确认关键链路（认证、AOT）功能正常。 |
| CI runner 无 11.0 SDK | `setup-dotnet@v4` 支持 11.0.x；本机/自建 runner 需预装 11.0.100。 |
| 大量测试硬编码 `net10.0` 路径导致批量失败 | 用精确替换批量更新；治理断言同步改期望值；保留版本解析类历史测试数据。 |
