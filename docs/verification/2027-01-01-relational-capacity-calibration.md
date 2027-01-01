# PostgreSQL 与 Oracle 读重容量门禁校准

工具基线为 `3cf75a8c6039213043fc6cf2997d3c3128a545ed`，期间使用不含其他会话改动的候选 `f8acef19b75c1e7f3d39b8a2627c43c55bb2ad97` 验证。该候选的 42 项定向测试通过。测量复用了 `305b9587aea6a1f6e3e78b96b814ca0379d7ed27` 与 `2a0730dc6f1ed269fc7376f4cb45bfb0ac82e057` 的正式 Linux amd64 JIT 镜像，以下表格使用第二组结果。[本次 OCI 候选](https://github.com/yan041108/Full.NET/actions/runs/53022624945)

Windows i9-14900K，32 个逻辑处理器，63.7 GiB 内存，Docker Linux VM 的内存上限约 31.2 GiB。每库独占测试网络、数据库、Redis、VictoriaMetrics 和一份 API。API 限额 8 CPU／3 GiB，k6 1.8.3 限额 5 CPU／3.5 GiB。PostgreSQL 17.12 容器限额 4 CPU／2 GiB，Oracle Free 23.26.4 容器限额 6 CPU／4 GiB，Oracle 实测 `cpu_count=2`。两库均首跑 Baseline，用一个测试账号读取 `GET /api/v1/me`。应用池大小 96，普通准入许可 88，等待队列 256，超时 250 ms。Worker 未参与本轮读负载。

API 就绪后先完成实际登录和一次读请求，确认每秒上报的应用指标包含相匹配的数据库身份。校准依次运行闭环 32 VU、开环 250 次/秒、闭环 200 VU、闭环 2,150 VU。低档 15 秒，其余 20 秒。校准采用 `FULLNET_READ_CALIBRATION_SECONDS`，使用原有 P50／P95／P99、错误率和开环零调度丢弃门槛。应用峰值取稳态窗口内的原始 Gauge，单次采样不证明连续达标时长。

```bash
pnpm test:load-profiles
node eng/load/read-in-flight.mjs MANIFEST VICTORIAMETRICS_URL
```

| 数据库 | 校准档 | 请求数 | P50／P95／P99（ms） | 业务错误率 | 应用在途峰值 | 开环丢弃 |
| --- | --- | ---: | --- | ---: | ---: | ---: |
| PostgreSQL | 闭环 32 VU | 28,944 | 5.28／11.84／15.07 | 0% | 19 | |
| PostgreSQL | 开环 250 次／秒 | 3,750 | 1.68／2.44／3.57 | 0% | 1 | 0 |
| PostgreSQL | 闭环 200 VU | 48,377 | 82.99／96.10／109.77 | 0% | 200 | |
| PostgreSQL | 闭环 2,150 VU | 141,542 | 273.65／446.43／528.28 | 75.31% | 355 | |
| Oracle | 闭环 32 VU | 25,234 | 6.81／18.26／49.57 | 0% | 31 | |
| Oracle | 开环 250 次／秒 | 3,751 | 1.91／3.15／5.64 | 0% | 1 | 0 |
| Oracle | 闭环 200 VU | 57,987 | 55.37／82.72／107.16 | 0% | 172 | |
| Oracle | 闭环 2,150 VU | 213,605 | 155.89／408.16／951.93 | 98.61% | 356 | |

在 2,150 VU 时，两库数据库准入排队均达到 256 的上限。PostgreSQL 的窗口内连接拒绝计数增量为 98,498，HTTP 503 增量为 98,497。Oracle 的连接拒绝和超时增量分别为 187,704、6,970，HTTP 503 增量为 194,677。计数来自遥测采样首末点，k6 错误率使用完整请求窗口。数据库原生会话点样记录 PostgreSQL 峰值 88 个 API 会话、Oracle 峰值 93 个，点样均未观察到锁等待。高档延迟包含失败响应，不作为成功读请求的性能基线。

高档末次容器采样记录 PostgreSQL CPU 399.73%、内存 227.3 MiB、累计块 I/O `0 B／101 MB`，Oracle CPU 24.81%、内存 3.603 GiB、累计块 I/O `1.33 GB／3.37 GB`。连接等待直方图、准入队列和结果计数保留在原始 `database-metrics.json`。主机可用内存采样最低 7.09 GiB，高于本轮 5.5 GiB 停止线。

两库均在低档通过原有门槛。2,150 VU 短档因业务错误率过高返回 k6 退出码 99，未证明 2,000 个应用同时在途，因此未开始正式 2K 窗口和四小时 Soak。两库容量状态继续为 `Capacity-not-verified`。原始 k6、在途、数据库和资源采样位于系统临时目录 `fullnet-relational-capacity-gate/current-oci`，两版汇总为同级 `read-capacity-calibration.json`。

## 数据库普通准入许可对照

继续使用 `2a0730dc6f1ed269fc7376f4cb45bfb0ac82e057` 的官方 API 和 Migrator 镜像。每组新建数据库、连接池、API 和遥测实例，沿用本轮宿主资源与认证配置。普通准入许可分别为 88 和 44；连接池上限 96、等待队列 256、准入超时 250 ms、健康与独立授权预留均保持一致。每组先用 32 VU 预热 8 秒，再用 15 秒开环窗口逐档验证，超过原错误率或调度门槛即停止升压。

正式镜像的 SQL 遥测记录了 `identity.find_access_session_validation_by_id` 和 `identity.find_profile_by_verified_identity`。以 PostgreSQL 88 许可、1,000 次／秒为例，同一遥测窗口有 14,002 次 HTTP 200，两条 SQL 分别成功 14,000 次。连接阶段采样遵循现有语义，持有时间包括命令执行、结果处理和释放。

| 数据库 | 普通许可 | 计划到达率（次／秒） | P99（ms） | 业务错误率 | 调度丢弃 | 本轮结果 |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| PostgreSQL | 88 | 2,200 | 155.38 | 0.32% | 0 | 通过 |
| PostgreSQL | 44 | 2,200 | 35.94 | 0% | 0 | 通过 |
| PostgreSQL | 88 | 3,200 | 255.13 | 27.89% | 123 | 未通过 |
| PostgreSQL | 44 | 3,200 | 177.18 | 25.66% | 36 | 未通过 |
| Oracle | 44 | 1,000 | 19.03 | 0% | 0 | 复跑通过 |
| Oracle | 88 | 1,000 | 18.82 | 0% | 0 | 复跑通过 |
| Oracle | 44 | 2,200 | 190.70 | 1.65% | 0 | 复跑未通过 |
| Oracle | 88 | 2,200 | 237.17 | 1.35% | 0 | 复跑未通过 |

PostgreSQL 在 3,200 次／秒时，从 88 调到 44 许可后，数据库许可持有均值从 19.08 ms 降至 8.98 ms；普通准入阶段均值分别为 36.79 ms 和 38.08 ms。两组均超过错误率和调度丢弃门槛。

Oracle 44 许可首次在 2,200 次／秒录得 17.46% 错误率；88 许可首次升压约 2.7 秒时，主机可用内存降到 5.38 GiB，保护停止负载发生器。共享压测结束后以 13.62 GiB 和 12.71 GiB 的主机可用内存分别复跑 88 和 44 许可组。两组都完成了稳态窗口，主机可用内存采样最低分别为 12.85 GiB 和 8.84 GiB。在 2,200 次／秒下，普通准入阶段均值分别为 1.61 ms 和 7.26 ms，连接打开阶段均值分别为 0.80 ms 和 1.05 ms。表中 Oracle 结果取自这两轮完整窗口。

本轮配置调整限于隔离测试实例。完整对照窗口的应用在途采样峰值最高 331，正式 2K 和四小时 Soak 仍待达标后执行，容量保持 `Capacity-not-verified`。原始样本和汇总位于系统临时目录 `fullnet-relational-admission-ab`，汇总为 `admission-ab-report.json`。

## 会话与当前用户资料合并查询对照

以同一正式 Linux amd64 JIT 候选（`2a0730dc6f1ed269fc7376f4cb45bfb0ac82e057`）的 API 和 Migrator 为基础，核对 OCI 压缩包与两份镜像归档的摘要。合并版从同一应用提交构建，只纳入工作区中直接相关的六个 Identity 文件改动，Release 编译零警告、零错误。合并版测试容器只通过只读挂载替换 API 的 Identity 程序集，逐组核对容器内实际程序集的 SHA-256。该程序集用于本次 JIT 验证。

每组使用独立数据库和一份 API，普通许可 88、连接池 96、等待队列 256、超时 250 ms。资源限额沿用本篇校准配置，负载脚本复用 `f8acef19b75c1e7f3d39b8a2627c43c55bb2ad97`。先以 32 VU 预热 8 秒，再以每档 15 秒运行开环对照，错误率门槛为低于 1%，调度丢弃须为零，并沿用原延迟门槛。失败档结束后停止该组升压。每库和每组均使用实际登录的宿主账号，核对账号、权限列表、区域设置和资料版本。负载结束后撤销该会话并提交，使用原令牌的下一次请求返回 HTTP 401。

| 数据库 | 计划到达率（次／秒） | 原版 P99（ms）／错误率／丢弃 | 合并版 P99（ms）／错误率／丢弃 |
| --- | ---: | --- | --- |
| PostgreSQL | 1,000 | 8.10／0%／0 | 5.26／0%／0 |
| PostgreSQL | 2,200 | 117.17／0.285%／0 | 21.79／0%／0 |
| PostgreSQL | 3,200 | 193.41／24.52%／0，未通过 | 41.59／0%／0，通过 |
| PostgreSQL | 4,500 | 该组已停止升压 | 175.08／29.07%／433，未通过 |
| Oracle | 1,000 | 7.55／0%／0 | 7.96／0%／0 |
| Oracle | 2,200 | 191.76／0.564%／0 | 42.22／0%／0 |
| Oracle | 3,200 | 405.00／37.49%／314，未通过 | 53.38／0%／0，通过 |
| Oracle | 4,500 | 该组已停止升压 | 78.23／0.243%／117，未通过 |

每秒 1,000 个请求时，PostgreSQL 原版的遥测窗口观测到 14,001 次 HTTP 200，两条原 SQL 各成功 14,001 次。Oracle 原版观测到 14,001 次 HTTP 200，两条 SQL 分别成功 14,000 次和 14,001 次。合并版的两库分别观测到 14,001 和 14,006 次 HTTP 200，`identity.find_current_user_access_session_by_id` 的成功计数与 HTTP 200 数一致，窗口内未观测到两条原 SQL 的执行。每库两组的权限码摘要一致，均返回 182 项权限，撤销后均返回 401。

每秒 3,200 个请求时，两库原版的数据库准入队列均达到 256。合并版的队列采样峰值分别为 0 和 77，同档应用在途采样峰值分别为 33 和 171。每秒 4,500 个请求时，PostgreSQL 合并版超过错误率及调度丢弃门槛，Oracle 合并版超过调度丢弃门槛。失败档的延迟包含失败响应。

本轮证据覆盖单副本、单宿主账号和 15 秒开环窗口。合并查询源代码仍待正式候选和租户账号回归验证，Native AOT 构建、正式 2K 和四小时 Soak 均待单独验收。两库保持 `Capacity-not-verified`。原始数据和汇总保留于系统临时目录 `fullnet-relational-current-user-query-ab`，汇总文件为 `query-ab-report.json`。

## 合并查询进入正式 OCI 候选

合并查询的正式应用源码为 `3f936657b0a31f94ad0143066aa916fa35ae908a`。Linux x64 的 API、Worker 和 Migrator 由成功的 JIT 工作流发布，正式 OCI 工作流消费同一批产物。下载后核对 GitHub 发布包 SHA-256 与三个角色的原始归档摘要。[JIT 发布](https://github.com/yan041108/Full.NET/actions/runs/53056258485) · [OCI 打包](https://github.com/yan041108/Full.NET/actions/runs/53057775638)

| 角色 | OCI manifest 摘要 |
| --- | --- |
| API | `sha256:87e299d97ca336da506cb0b6272a1f71add7fcc4442d460e666b2d81efdce99c` |
| Worker | `sha256:6254a02d583d30dc42de43434303acccac210da8e339d947f4329f7beeda1d0a` |
| Migrator | `sha256:69bbcee6da65e722e81b46b0d0740ff349366752d9541b8d47fd0b8c07f81d01` |

同源码的 SQL Server 和 MySQL 会话恢复定向回归均通过，覆盖原会话失效和独立账号会话继续可用。该回归使用现有密码恢复场景。[定向回归](https://github.com/yan041108/Full.NET/actions/runs/53057261720)

正式 OCI 在本机两库完成 Baseline 迁移并通过宿主账号登录和资料读取。首轮租户夹具准备在 `tenancy.insert` 被原运行账号的最小授权阻止。后续验收由独立初始化进程准备租户和账号，再使用原运行账号核对资料、作用域与撤销。

Oracle 选装的 Linux amd64 Native AOT 发布使用同一成功 JIT 源码，发布告警检查通过。实际下载的 ELF 为 201,832,760 字节，SHA-256 为 `4d57e7fa6631b1565b3a437c175b758976bc8bf1fb44a354f12355fa58b4d625`。[选装发布](https://github.com/yan041108/Full.NET/actions/runs/53058330572)

PostgreSQL、Oracle 各自的 OCI 和 Native AOT 四组运行均通过。每组真实租户账号成功获取资料和 14 项权限，其他租户域名返回 HTTP 403。改密和切换作用域后，旧令牌均返回 401。退出返回 204，随后的原令牌请求立即返回 401，独立宿主账号保持可用。OTLP 观测先等预检计数入库，再发出 12 次租户读取。每组录得 12 条合并查询、零条旧查询。原生运行校验了 PID 1 的 ELF 摘要，两种宿主均以退出码 0 正常停止。[两库运行回归与回执](https://github.com/yan041108/Full.NET/actions/runs/53062785465)

两库正式 2K 读门禁使用同一 OCI 候选，在各自的 Ubuntu runner 内先验证会话，再按正式 profile 测量。执行环境的 CPU 和内存随结果保存。容量结论按负载预算和应用侧并发证据判定。[PostgreSQL 2K](https://github.com/yan041108/Full.NET/actions/runs/53064858059) · [Oracle 2K](https://github.com/yan041108/Full.NET/actions/runs/53064879349)

首轮两库完成预热，正式稳态未留下发生器回执。改为直接启动 k6 后，在 4 逻辑核的独立 Ubuntu runner 上，两库均以 2,150 VU 完成 10 分钟闭环稳态。PostgreSQL 的业务错误率为 25.21%，p99 为 1,020.11 ms。Oracle 的业务错误率为 93.34%，p99 为 1,282.24 ms。两库均超过 1% 错误率及 1,000 ms p99 门槛。该轮应用在途采集缺失，原因是 VictoriaMetrics 同时启用了全量和指定 OTLP 资源属性提升，造成采集器退出。[PostgreSQL 负载回执](https://github.com/yan041108/Full.NET/actions/runs/53068498213) · [Oracle 负载回执](https://github.com/yan041108/Full.NET/actions/runs/53068517349)

只启用指定的 OTLP 属性提升，并在压测前验证当前 API 实例的在途序列。PostgreSQL 随后完成 10 分钟稳态，2,150 VU 共产生 1,221,437 个请求。业务和 HTTP 错误率均为 15.50%，p50／p95／p99 为 1,062.39／1,353.68／1,519.21 ms。594 个应用采样中峰值为 355，未达到 2,000 个实际同时在途请求。闭环门禁失败后结束升压。[PostgreSQL 在途补测](https://github.com/yan041108/Full.NET/actions/runs/53071181059)

Oracle 在相同门槛下完成 10 分钟稳态，2,150 VU 共产生 2,812,879 个请求。业务和 HTTP 错误率为 92.98%，p50／p95／p99 为 387.67／898.27／1,168.37 ms。600 个应用采样中峰值为 357。两库最终窗口分别在 4 逻辑核的独立 Ubuntu runner 运行，每库使用单 API 副本，API、数据库与发生器共享该 runner。[Oracle 在途补测](https://github.com/yan041108/Full.NET/actions/runs/53071193867)

两库的正式闭环读取门禁均为 `LoadBudgetFailed`，应用侧均为 `TargetNotObserved`。开环与四小时 Soak 因闭环门禁失败未启动。两库保持 `Capacity-not-verified`。GitHub Actions 作业成功表示采样、判定和回执上传成功，容量结论由回执的 `gate.json` 给出。原始 k6 和在途样本随上述补测作业归档。
