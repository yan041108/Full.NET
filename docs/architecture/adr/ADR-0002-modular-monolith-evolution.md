# ADR-0002：强化型模块化单体与按证据拆分

- 状态：已批准；跨模块读取部分于 2026-10-27 被 [ADR-0014](ADR-0014-controlled-cross-module-read-queries.md) 替代，其他边界继续有效
- 日期：2026-07-18
- 修订：2026-07-22，明确模块项目拓扑门禁；2026-07-26，增加表所有权与消费方 Port 门禁；2026-08-07，明确模块内/模块间数据关联与事务标准；2026-08-08，补充存量债务退役、本地投影和跨模块状态机验收标准；2026-08-16，背景更新为当时 12 官方模块，architecture 债务目录清零表述；2026-09-07，同步当前 28 个官方模块、运行时预设与已合并的 Tenancy 主项目拓扑
- 决策者：项目所有者在当前任务中明确确认
- 适用范围：Full.NET 1.0 总体架构、宿主职责和后续模块运行拓扑演进
- 来源评估：[Full.NET 综合架构方案评估](../../verification/architecture-assessment-2026-07-18.md)
- 正式规格：[Full.NET 总体架构设计规格](../../superpowers/specs/2026-07-17-fullnet-architecture-design.md)

## 背景

Full.NET 当前定位是面向管理系统、企业应用和中小型 SaaS 的快速开发底座。代码已经具备显式模块入口、集中 Composition、API/Worker/Migrator Host Profile、双数据库迁移、事务 Outbox、缓存和架构测试；[`FullNetModuleCatalog`](../../../src/Composition/Full.NET.Composition/FullNetModuleCatalog.cs) 与 [`FullNetModuleSelection.OfficialModuleNames`](../../../src/Composition/Full.NET.Composition/FullNetModuleSelection.cs) 已注册 **29 个官方业务模块**（Identity、Auditing、Files、Document、Notifications、Calendar、Platform、Regions、Jobs、Messaging、Tenancy、Organization、ImportExport、Reporting、Printing、Ai、Settings、CodeGeneration、SerialNumbers、DataApproval、ObservabilityAdmin、Workflow、Mqtt、Cryptography、Payments、GoView、K3Cloud、Ocr、Webhooks），各模块成熟度以 [`capability-status.md`](../../roadmap/capability-status.md) 为准。权威清单以代码为准，禁止在 ADR 中另维护一份可漂移的模块表。

需要在快速交付、模块生态和未来独立伸缩之间建立稳定边界。过早全面微服务化会放大双数据库、协议版本、可靠消息、部署和测试成本；只保留松散单体约定又会让模块随着业务增长直接共享内部代码和数据表。

## 候选方案

### 方案一：强化型模块化单体

业务模块默认同进程运行，通过公开 Contracts 通信并拥有自己的表；API、Worker、Migrator 按运行角色分离。用架构测试、数据所有权和可靠消息门禁保持可拆分性。

### 方案二：按模块多宿主或分布式单体

提前把部分业务模块放入独立进程。它能够提供局部伸缩和故障隔离，但如果数据、事务和契约尚未自治，就会同时承担网络复杂度和内部耦合。

### 方案三：全面微服务

每个模块成为独立服务和数据所有者。它提供最大的部署自治，但当前模块数量、可靠消息成熟度、运维需求和团队边界不足以证明其成本合理。

## 决策

采用方案一，并保留按证据向方案二演进的通道：

1. Full.NET 1.0 采用强化型模块化单体，不进行全面微服务化。
2. 模块内部实现默认 `internal`，跨模块只依赖公开 Contracts；模块拥有自己的表和写入权；后台列表、搜索、报表允许 ADR-0014 规定的受控只读关联，业务操作仍通过契约。
3. 每个内聚业务模块默认只有一个主项目，小功能作为项目内垂直切片；Contracts 和传输适配项目只能按真实消费者与隔离收益选择性增加，不能作为模板标配。
4. API、Worker、Migrator 按运行角色分离，AppHost 只负责编排。角色分离不等于业务服务拆分，也不自动要求每个模块拆出 `.Http` 或 `.Worker` 项目。
5. 同进程同步调用不序列化；可靠异步副作用通过事务 Outbox 和 Integration Event；gRPC 只在首次真实跨进程同步调用出现后引入。
6. 不为未来可能的扩容、团队增长或技术偏好预先引入服务发现、网关、服务网格或分布式事务。

## 模块项目拓扑门禁

模块项目采用“一个主项目＋按证据可选 Contracts/传输适配项目”：

1. CRUD、实体、菜单和用例只形成主项目内的目录与垂直切片，不得单独建立项目；
2. 独立 Contracts 项目必须存在真实跨模块或外部编译期消费者，并用于隔离稳定公开契约；
3. **isolation-only Contracts**（仅本模块 OpenAPI/序列化隔离、无其他业务模块 `.csproj` 消费者）允许保留，但必须在 ADR 或 wiki 登记豁免理由与退役条件；当前示例：`Payments.Contracts`、`Reporting.Contracts`、`Ai.Contracts`（仅本模块与 Composition 引用）。`GoView`、`K3Cloud`、`Ocr`、`SerialNumbers` 已将契约收回主项目内 `Contracts/` 目录；
4. **`Files.Contracts`** 已有真实跨模块消费者（Document、Identity、Tenancy、Notifications、ImportExport、Reporting、Workflow、Ocr），与 isolation-only 类别不同；`Organization.Contracts`（Notifications、Workflow）与 `Settings.Contracts`（Jobs）同样已有跨模块消费者，不再属于 isolation-only 豁免；
5. **`Identity.Contracts`** 作为平台 hub 允许跨模块引用，但禁止 owner-domain 写入/持久化类型进入 hub（Architecture `IdentityContractsHubBoundaryTests` + R-20260816）；
6. 独立 `.Http`、`.Worker` 或其他适配项目必须证明同一核心被非该传输宿主复用，并产生可验证的依赖、打包或安全收益；
7. 新增可选项目必须在已批准 Spec 或计划中记录消费者、依赖方向、收益和对应架构测试；
8. 缺少上述证据时保持一个主项目，通过 `internal`、命名空间、显式注册入口、Host Profile 和架构测试维持边界。

当前 `Identity.Contracts` 已被多个官方模块引用，作为平台 hub 保留。`Organization.Contracts`、`Settings.Contracts` 与 `Files.Contracts` 均已有真实跨模块消费者。`Tenancy.Http` 已于 2026-07-23 合并回 `Full.NET.Modules.Tenancy` 主项目并删除；Composition 只引用主项目，Architecture `Composition_uses_tenancy_core_project_instead_of_http_split_project` 锁定不得恢复该拆分。存量 `.Http` 拆分不得作为新模块模板。是否合并其余 isolation-only Contracts 必须单独评估引用图、宿主装配和回归成本，不在本次文档决策中静默执行。

## 编译闭包与运行时模块裁剪（2026-08-16）

1. **编译闭包**：[`FullNetModuleCatalog`](../../../src/Composition/Full.NET.Composition/FullNetModuleCatalog.cs) 的 Composition 项目引用全部官方模块实现，保证 Admin.NET 对标、集成测试与 Architecture 扫描的完整闭包；这不是“第二个精简解决方案”。官方键清单以 [`FullNetModuleSelection.OfficialModuleNames`](../../../src/Composition/Full.NET.Composition/FullNetModuleSelection.cs) 为准。
2. **运行时裁剪**：通过 `FullNet:Modules:Preset`（`Full` 默认 / `Minimal` 快速底座 / `Platform` 平台底座 / `Content` 内容底座）或 `FullNet:Modules:Enabled` 显式列表，控制 Api/Worker/Migrator **注册** 哪些模块；未启用模块不得暴露生产 HTTP Endpoint（Architecture 门禁验证）。
   - `Dependencies` 表示启用集必须闭合的运行时依赖；`OptionalContractDependencies` 只允许登记“生产者缺失时可安全退化为无事件输入”的事件消费或最小只读契约，不得用于同步服务解析、跨模块数据库访问或绕开运行时依赖校验。
3. **预设模块集**（与 `FullNetModuleSelection` 预设集合一致）：
   - `Minimal` = Identity + Tenancy + Settings + Organization
   - `Platform` = Minimal + Auditing + Files + Notifications + Calendar + Platform + Regions + Jobs + Messaging + ObservabilityAdmin + Mqtt + Cryptography
   - `Content` = Platform + Document
   - `Full` = `OfficialModuleNames` 全集
4. **快速底座**：`Minimal` 仍须满足模块依赖 DAG，且 **必须** 包含 Identity。
5. **禁止**：为裁剪而从 Composition 删除 `.csproj` 引用，或在宿主绕过 Catalog 手工 `AddModule`。

## 数据所有权与消费方 Port 门禁

1. 生产写 SQL 只能访问本模块拥有的表；后台组合查询允许精确登记的跨模块只读 SELECT/JOIN。架构测试按源位置放行受控查询，其他访问仍校验所有权。
2. 后台查询登记在 [`module-read-queries.json`](../../../contracts/architecture/module-read-queries.json)，字段规范见 [读取依赖目录](../../../contracts/architecture/module-read-queries.md)。既有历史债务保留在 [`module-table-access-debt.json`](../../../contracts/architecture/module-table-access-debt.json) 中按来源模块、表和文件精确登记；禁止通配符，登记项必须包含原因与移除里程碑，失效债务也会使门禁失败。
3. 模块 A 的用例需要模块 B 提供能力时，优先由消费方 A 在自身 Contracts 中定义最小 Port，由 B 实现适配；不得为了一个用例让 A 的实现项目反向依赖 B 的 Contracts。
4. 现有公共 Contracts 不因内部依赖调整而静默删除或改签名；迁移期可以让同一适配器同时实现旧契约与消费方 Port。

## 模块内/模块间数据关联与事务标准

Full.NET 以业务不变量而不是菜单、页面或物理表数量划分模块。共享数据库不扩大写入所有权或事务边界；后台查询按 ADR-0014 获得有限的只读关联许可。

| 场景 | 默认实现 | 事务边界 | 禁止事项 |
| --- | --- | --- | --- |
| 模块内读取关联 | 对本模块表使用参数化 `JOIN/LEFT JOIN`、批量查询或多结果集 | Query 默认无显式事务；需要一致快照时由用例显式声明本模块只读事务和隔离要求 | 为复用而建立跨模块 Repository，或用逐行查询制造 N+1 |
| 后台列表、搜索、报表 | 专用 Query + 精确登记的静态只读 JOIN，返回查询 DTO | 不参与命令事务，不使用锁定读；遵循数据库隔离级别 | 未登记访问、跨模块写表、业务规则判断和权限绕过 |
| 模块间业务读取 | 消费方最小只读 Port/对方公开 Contract Service；列表必须提供批量投影 | 不宣称跨模块快照一致；远程化后由适配器增加 Deadline、取消、认证和追踪 | 直接读取、JOIN、视图封装或存储过程访问对方表 |
| 有实际隔离、负载或传播延迟需求的读取 | 所有者发布版本化 Integration Event，消费方维护自己的本地投影 | 所有者数据与 Outbox 同事务；消费方独立幂等提交，属于最终一致 | 消费事件时逐条反查所有者、用旧版本覆盖新投影，或把缓存当权威状态 |
| 模块内写入 | 一个用例由一个 `ICommandTransaction` 原子维护本模块业务表、B0 Domain Audit 和必要 Outbox | 单连接、本地数据库事务；异常、取消和超时必须回滚 | 在事务内执行不可回滚 HTTP、gRPC、Broker、Redis 或文件副作用 |
| 模块间写入 | 将强不变量收敛到唯一所有者；其他模块通过 Outbox 事件和幂等消费者推进 | 每个模块只提交自己的本地事务；跨模块采用最终一致、补偿和对账 | 新流程依赖共享 `DbSession`、跨模块本地事务、分布式事务或跨模块写表 |

补充约束：

1. 模块内可直接关联；后台查询可以按 ADR-0014 登记跨模块只读关联。禁止通过数据库视图、同义词、存储过程、触发器或动态 SQL 隐藏未经登记的访问，禁止跨模块写表。
2. 跨模块同步读取只适合请求当下必须获得权威答案、调用频率和故障耦合可接受的场景；后台列表、报表、搜索在共享数据库下可采用受控 JOIN；投影按真实负载、存储拓扑和一致性需求引入，不因查询频繁就强制建设。
3. 同步 Port 在模块化单体中使用同进程实现，不序列化；首次真实跨进程消费者出现后，由 Composition/传输适配层替换为 gRPC 或 HTTP Adapter，消费方用例不得感知传输实现。
4. Contract Service 的返回值可能在调用结束后立即变旧。若某项校验必须与写入保持强不变量，该校验和写入必须归属同一模块；不能用“先读模块 B、再写模块 A”冒充原子性。
5. 新业务流程不得依赖跨模块本地事务。确有迁移期存量依赖时，必须按调用方、所有者、入口、事务范围、风险和移除里程碑精确登记，且不得把该债务作为新实现模板。
6. 跨模块引用只保存对方稳定标识和本模块所需快照，不建立跨模块数据库外键；引用有效性由所有者 Contract、事件投影、状态机或对账流程维护。
7. 领域参数属于执行业务不变量的模块。预约、支付、工作流等参数必须使用强类型、作用域、版本和生效时间表达；通用 Settings 只能承载平台级通用设置和管理入口，不得成为任意业务参数字符串仓库。
8. 小型领域参数变更事件默认携带完整强类型快照与单调版本，消费者按稳定 `MessageId` 或业务键幂等处理，并拒绝旧版本覆盖新状态；管理 API 返回成功只表示权威源与 Outbox 已提交，不表示所有消费者已经收敛。

### 存量债务退役与本地投影验收

存量跨模块调用不得只以“把调用移到事务前”机械关闭。事务前同步校验只能提供调用时点的权威答案，调用返回后仍可能发生 TOCTOU 竞态，因此必须按业务不变量选择下列退役模式：

| 债务类型 | 适用退役模式 | 完成条件 |
| --- | --- | --- |
| 提示性或可容忍陈旧的引用校验 | 事务外批量 Contract Port + 运行时失败关闭或定期对账 | 事务内不再调用外部模块；测试证明陈旧引用不会扩大权限、泄漏数据或破坏资金/库存等强不变量 |
| 有隔离/负载需求的读取，或本模块事务内需要的引用事实 | 所有者版本化事件 + 消费方本地投影 | 投影表由消费方拥有；消息携带完整必要快照与单调版本；消费幂等、拒绝旧版本、支持回填、重建、对账和双库验证 |
| 创建引用与删除资源之间存在竞态 | 所有者提供显式 claim/reserve/release 状态机 | 稳定幂等键、状态转换、超时补偿、对账、重复调用和进程崩溃场景均有验证；资源删除必须尊重未决和已生效 claim |
| 必须同时改变多个模块状态的长流程 | Saga/Process Manager + 各模块本地事务 + Outbox | 每一步有幂等命令、可观测状态、补偿或人工处置、重试上限和对账入口；不得以共享连接伪装原子性 |

消费方本地投影至少满足以下验收标准：

1. 事件由权威所有者在更新业务数据的同一事务中写入 Outbox；事件只暴露稳定标识、消费方所需快照、版本和生效信息。
2. 消费方在自己的本地事务中幂等更新投影，使用业务键与单调版本拒绝重复、乱序和旧消息覆盖。
3. 新消费者上线必须有首次回填或重建路径；回填只能调用所有者批量 Contract/导出能力，禁止读取所有者内部表。
4. 必须提供可重复执行的差异对账和修复路径，并暴露低基数积压、失败和最后收敛时间指标。
5. 消费事件时不得逐条同步回调所有者；确需补偿查询时必须批量、限速、可取消，并与正常消息消费解耦。
6. 从同步 Port 切换到投影必须采用 expand→backfill→dual-check→cutover→retire，未证明投影完整前不得删除旧路径或债务登记。

截至 2026-08-16，历史 `fn_identity_role_data_scope_unit.UnitId -> fn_organization_unit.Id` 跨模块外键已由成对可恢复迁移移除；跨模块表访问、外键与本地事务三份 architecture 债务目录均为空，`AllowedReverseContractDependencies` 无登记例外。该日期的清零是历史事实，当前状态以各目录为准。新后台查询使用正式读取依赖目录，不通过债务 JSON 隐式放行。

## 局部服务拆分门禁

局部模块只有同时满足以下条件，才可以提交拆分 ADR 和后续实施计划：

1. 存在可测量的独立伸缩、SLA、故障隔离或发布节奏需求；
2. 模块能够独占写入自己的数据，拟拆分边界上的直接读表依赖已按查询目录替换为契约或查询模型；
3. 目标业务流程不依赖跨模块本地事务；
4. Integration Event 或 RPC 契约已经版本化并具有兼容测试；
5. Outbox、重试、死信、重放和可观测性已经在生产等价拓扑验证；
6. ADR 证明独立部署收益高于新增运维、测试和故障处理成本。

缺少任一条件时，优先在模块化单体内部解决边界、性能或可靠性问题，不得用独立进程掩盖耦合。

## 后果

正面后果：

- 保留同进程调用、事务、调试和部署的低成本；
- 模块边界能够先在代码、数据和契约层得到验证；
- API、Worker、Migrator 可以按资源模型独立扩展；
- 未来局部拆分有明确证据门槛，不依赖主观偏好。

成本与限制：

- 共享数据库实例需要持续执行表所有权和跨模块访问审查；
- Composition、公开类型和模块依赖图必须随着模块增长保持自动化门禁；
- 项目边界不再机械等同于功能边界，团队需要在新增可选项目时提供可审查证据；
- 热点模块在满足拆分门禁前仍受主应用发布节奏约束；
- 独立服务不是 1.0 默认交付能力，不能据此宣传微服务就绪。

## 与现有基线的关系

- 本 ADR 明确并收紧总体架构设计中“模块化单体优先、按需拆分”的既有方向，不推翻 Dapper-first、双数据库、Outbox 或多租户基线。
- 架构硬化设计中的可靠消息、缓存一致性、双数据库 SQL 和 Host Profile 继续有效，并构成服务拆分前置条件。
- 能力状态矩阵已经把模块化单体与 Host Profile 标记为 `Build-verified`，把 gRPC 标记为 `Planned`；本决策不提升任何实现状态。
- 后续若改变为全面微服务或放宽任一拆分门禁，必须新增替代 ADR 并同步总体规格。

## 验证

- 总体架构规格必须引用本 ADR，并保留相同的六项拆分门禁；
- 新模块规格与计划必须列出逻辑模块、主项目、可选项目及其门禁证据；没有证据时只能创建一个主项目；
- 每个跨模块用例必须声明数据所有者、读取模式、事务所有者、一致性等级、失败恢复和未来远程适配边界；
- 架构门禁必须拒绝未登记的跨模块表访问、跨模块写表、隐藏式数据库关联和未登记的跨模块本地事务债务；受控查询按 ADR-0014 精确校验；
- 运行与部署章节必须保持 API、Worker、Migrator 职责分离；
- 能力状态矩阵不得因本 ADR 把未实现的 gRPC 或独立服务标记为已实现；
- 链接、占位符和 `git diff --check` 必须通过。
