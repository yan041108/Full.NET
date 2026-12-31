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
