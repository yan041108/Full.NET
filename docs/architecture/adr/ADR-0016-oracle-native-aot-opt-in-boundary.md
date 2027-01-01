# ADR-0016：Oracle（ODP.NET）Native AOT 选装边界

- 状态：已批准
- 决策日期：2026-12-14
- 适用范围：`Full.NET.Host.Api` linux-x64 Native AOT 的 **Oracle 选装发布**（`FullNetOracleNative=true`）；不覆盖 Worker、Migrator、LogConsumer，也不覆盖 ODP.NET 全部高级特性
- 关联文档：[`ADR-0008`](ADR-0008-api-native-aot-runtime-boundary.md)、[`ADR-0009`](ADR-0009-host-api-native-aot-provider-runtime-boundary.md)、[实施计划与逐项验收记录](../../superpowers/plans/2026-12-12-postgresql-oracle.md)

## 1. 上下文

PostgreSQL 与 Oracle 的 JIT 主库支持已通过定向验收。Oracle 的 linux-x64 Native AOT 验证包此前已通过真实 ELF 的登录与业务写入，但发布门禁拒绝 7 条来自 ODP.NET 的程序集级告警（`IL2104` ×1、`IL3053` ×1、`IL3000` ×5），因此 Oracle 原生包不能作为正式交付物。

现状约束：

1. NuGet 上 `Oracle.ManagedDataAccess.Core` 最新版本为 23.26.401（2026-11-17 发布），本仓库已锁定该版本；上游尚未提供裁剪/AOT 标注，无法通过升级消除告警。
2. 7 条告警全部位于第三方程序集内部，本仓库无法用属性或源码修改修复；`NoWarn=IL*`、通配 suppression 被 ADR-0008/0009 禁止。
3. 默认 Native AOT 发布通过 `FullNetOracleNative` 条件排除 ODP.NET，默认闭包与门禁保持零 Oracle 告警。

## 2. 决策

### 2.1 选装而非默认闭包

1. Oracle 驱动继续默认排除在 Native AOT 闭包之外；需要 Oracle 原生包时显式传入 `-p:FullNetOracleNative=true`。
2. 选装发布使用独立证据目录 `artifacts/native-aot/linux-x64-oracle/`（产物、manifest、日志），不得覆盖默认 `linux-x64` 证明。
3. 发布入口固定为 `pnpm test:aot:publish:linux:oracle`；`--oracle-native` 当前仅允许 `--host api`，其余宿主须另行立项并取得独立 ADR。

### 2.2 告警精确登记

发布门禁新增**选装范围**（`validatePublishWarnings(..., { oracleNative: true })`），仅在该范围内接受下表登记项；默认发布出现任一 Oracle 告警仍失败关闭。

登记键以真实 publish.log 的 origin 为准：NuGet 包名是 `Oracle.ManagedDataAccess.Core`，实际程序集文件名是 `Oracle.ManagedDataAccess.dll`；`IL3000` 由 ILC 以前缀行报告（origin 为 `ILC`），门禁额外校验消息成员必须属于 `OracleInternal.*` 或 `Oracle.ManagedDataAccess.*`，不接受其他程序集的同码告警。

| 日志 origin | 告警码 | 实测条数 | 根因 | 缓解与边界 |
|---|---|---|---|---|
| `Oracle.ManagedDataAccess.dll` | `IL2104` | 1 | UDT、配置与读取器类型元数据的反射路径产生裁剪告警 | Full.NET 仅使用内置关系类型与 Dapper 行物化，不使用 UDT；原生 ELF 真实登录与业务写入已通过 |
| `Oracle.ManagedDataAccess.dll` | `IL3053` | 1 | 向量/游标 JSON 转换、通知、TCPS 客户端证书处理中的 `Enum.GetValues(Type)` 动态代码 | Oracle 选装发布为文件钱包精确保留 `X509KeyStorageFlags[]`，已验证显式文件钱包双向 TLS。证书自动发现、向量和游标 JSON 转换及通知路径仍待验证 |
| `ILC`（消息成员位于 ODP.NET） | `IL3000` | 5 | `ProviderConfig.TraceConfigAndEnvParams` 与 `OracleUdt.GetAllReferencedAssemblies` 访问 `Assembly.Location` | Native AOT 下 `Location` 返回空；仅 ODP.NET 跟踪与 UDT 程序集解析会触达，Full.NET 均不启用 |

登记规则不变：只允许实际发布中观察到的「程序集名 + 告警码」组合；升级 ODP.NET 后必须重新发布核对，上游补齐标注后立即删除对应登记项。

### 2.3 精确状态声明

选装发布通过门禁与运行验证后，只允许声明：

- `Native-provider-verified: oracle-relational-opt-in`：真实 linux-x64 ELF + Oracle 23ai 隔离库的关系型 CRUD/登录/会话/租户切换等主库链路通过。

2026-12-28 在选装 ELF 上验证了单向 TCPS 的主库连接。`Wallet_Location=system` 使用系统信任 CA，并验证显式服务端 DN。正确 DN 时原生 API 通过就绪和会话读写，错误 DN 时拒绝就绪。显式 CA 信任钱包 `cwallet.sso` 在同一 ELF 上未通过。UDT、ODP.NET 跟踪、高级队列与通知 AQ、TCPS 客户端证书自动发现、双向 TLS、向量与游标 JSON 转换仍待验证。[Native AOT 主库 TLS 验收](../../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-主库-tls)

### 2.4 JIT 与原生的关系

JIT 部署仍是 Oracle 的完整功能基线；选装原生包面向与默认原生包一致的关系型工作负载。两条发布线长期并存，直到上游 ODP.NET 提供正式 AOT 兼容声明。

2026-12-29 使用同一份冻结源码发布 Oracle 选装 Linux x64 ELF 和 JIT Migrator，进一步验证双向 TLS。Oracle 的 JIT 自动登录钱包迁移通过，原生 API 的自动登录钱包、附加进程级服务端 CA 及 PKCS#12 钱包三个用例均因连接失败返回就绪 503。监听器记录 TLS 握手失败和 `ORA-28864`，PKCS#12 的 JIT 重跑对照也失败。Oracle 原生双向 TLS 保持待验证状态，生产基线仍为 JIT。[双向 TLS 验收记录](../../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-主库双向-tls)

2026-12-29 使用同版本 ODP.NET Core 的独立探针定位到文件钱包读取时的 `X509KeyStorageFlags[]` 原生元数据缺失。选装 Host.Api 通过 `OracleNativeAotRoots.xml` 精确保留该数组，描述文件只有 Oracle 选装原生发布才会加载。最小原生探针和选装 Linux x64 Host.Api 均通过文件钱包回归。Host.Api 的自动登录钱包和加进程级服务端 CA 的 PKCS#12 钱包各通过登录、业务读写和 3 类拒绝用例。原生客户端证书轮换及目标环境部署仍待验证。[文件钱包修复与验收](../../verification/2026-12-28-postgresql-oracle-primary-tls.md#oracle-native-aot-文件钱包修复)

## 3. 验证入口

- 发布门禁：`pnpm test:aot:publish:linux:oracle`
- 默认发布回归：`pnpm test:aot:publish:linux`（必须保持零 Oracle 告警）
- 治理锁定：`node --test tests/governance/native-aot-publish.test.mjs`
- 原生 Oracle 运行：`NativeApiAdditionalDatabaseTests` 的 Oracle DataRow（编译常量 `FULLNET_TEST_ORACLE_NATIVE`，指向选装发布目录）

## 4. 完成证据

### 2026-12-14 选装发布门禁闭合

- 选装发布命令与独立证据目录、manifest 由发布契约固定，manifest 记录 `FullNetOracleNative=true`。
- 选装门禁接受 7 条 ODP.NET 告警（与历史最小程序复现一致），默认门禁对同批告警保持拒绝；治理测试锁定该双向行为。
- 真实 Oracle 23ai 容器上的方括号搜索回归（手写搜索入口、生成器主单列表、明细查询）见 [2026-12-14 Oracle/PostgreSQL 原生与搜索验证](../../verification/2026-12-14-oracle-native-aot-and-search.md)。

### 2026-12-13 前置原生运行证据（选装开关引入当日）

- 真实 linux-x64 ELF（`FullNetOracleNative=true` 构建）在 Oracle 23ai 隔离库通过登录、会话、用户/角色、租户、套餐、代码生成目录与预览、流水号、审计、租户切换、组织操作、就绪探针与优雅停止。
- 该证据只覆盖关系型主库链路，不扩大第 2.3 节的未验证范围。
