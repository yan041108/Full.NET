# Jobs Worker 定向容量验证（2026-12-30）

SQL Server 和 MySQL 各完成单副本并发 1、2 的短样本，正确性检查均通过。保留 `Jobs:Worker:MaxConcurrency=1`，容量状态为 `Capacity-not-verified`。每档仅一次采样，两库并发 2 的队列 P95 都略有上升。

## 输入

- 工作区为 `main` 的 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 加未提交改动，任务快照为 `jobs-p1-policy-1230`。压测注册和造数共用短名称，避免原名称超过 `HandlerKind` 的 32 字符限制。
- Windows 10.0.26300，Core i9-14900K，24 核 32 线程，约 64 GiB 内存。Docker Desktop 可用 32 个逻辑处理器和约 31.2 GiB 内存。负载发生器与执行器同进程，数据库容器共用本机资源。SDK 11.0.100，运行时 .NET 11.0.0。
- SQL Server 16.0.4135.4 与 MySQL 8.0.46 依次运行。每次采样预置 256 条，8 个处理器键中 1 个固定失败，批量大小 8，处理器延迟 50 ms，预热 1 秒，目标采样 3 秒。租约 30 秒，续租间隔 5 秒。

## 复现

```powershell
$output = Join-Path ([System.IO.Path]::GetTempPath()) ('jobs-capacity-' + [guid]::NewGuid())
dotnet build benchmarks/Full.NET.Benchmarks/Full.NET.Benchmarks.csproj -c Release -m:4
dotnet benchmarks/Full.NET.Benchmarks/bin/Release/net11.0/Full.NET.Benchmarks.dll jobs-capacity --providers sqlserver,mysql --concurrency 1,2 --handler-delay-ms 50 --replicas 1 --repetitions 1 --warmup-seconds 1 --duration-seconds 3 --seed-jobs 256 --batch-size 8 --handler-keys 8 --failing-handler-keys 1 --output $output
```

## 原始结果摘录

报告 ID 为 `357c2e8d-861d-4b63-94df-0d34b62786b8`，生成于 `2026-12-29T17:15:43.872733Z`。Release 构建指纹为 `fe6f7d135e60ed58ccf97505e23aa12432528d9dc3111a4f45c08b9fe4f7183e`。

| 数据库 | 并发 | 实测秒数 | 成功 | 预期失败 / 实际失败 | 终态数/秒 | 队列 P50 / P95 / P99（ms） | 处理器 P95（ms） |
|---|---:|---:|---:|---:|---:|---|---:|
| SQL Server | 1 | 3.1514904 | 42 | 6 / 6 | 15.23 | 61327.951 / 62885.344 / 62885.346 | 60.4007 |
| SQL Server | 2 | 3.2758365 | 84 | 12 / 12 | 29.31 | 61575.225 / 63174.043 / 63174.047 | 64.1953 |
| MySQL | 1 | 3.0359818 | 42 | 6 / 6 | 15.81 | 61107.770 / 62625.482 / 62625.484 | 60.3574 |
| MySQL | 2 | 3.0818654 | 84 | 12 / 12 | 31.15 | 61346.122 / 62898.905 / 62898.909 | 63.5337 |

造数时将创建时间提前一分钟以模拟积压，队列分位数包含这 60 秒。四组执行器调用数都等于终态数，重复尝试、结束时仍在运行、终态残留租约、Dapper 失败及续租次数均为 0。没有处理器异常。

未执行 54 样本长时矩阵、慢任务续租、多副本、连接池与锁等待压力或 2000 同时在途验证。该入口只测已有积压的执行链路，不能推断生产吞吐或 Cron 派发延迟。

## 领取事务上线前的单、双 Worker 短样本

任务快照为 `jobs-replica-smoke-1230`，Release 源版本为 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 加当时的工作区改动。测试程序包含任务级并发上限和领取事务的实现。报告 `631ea7fb-ad71-4211-9ed5-696f1291c9e4` 生成于 `2026-12-30T06:26:44Z`。基准程序集 SHA-256 为 `22fc9df6ca117a0d579872f9ddb418c0c90dd959d204e94c3664eac80e2dfb1c`，Jobs 程序集为 `5081bdecbc69784c6fb2e93e62629812bc9adf291a55287cac9c10b3c4f1c19b`。下表摘录自系统临时目录中的 `report/report.json`，原文件 SHA-256 为 `fad4eb9971aea4dfa9f63ecece4468607e8c190f5974b6326f0951685821819a`。

硬件、操作系统和数据库版本与上节相同。基准进程的 `DOTNET_PROCESSOR_COUNT` 为 4，两个 Worker 是同进程内的独立工作作用域，共用连接池和本机数据库容器。每个 Worker 并发设置为 2，批次大小为 8。测试使用 8 个任务定义，沿用每定义串行的默认设置，其中 1 个处理器按预期失败。每个样本预热 1 秒，采样目标为 3 秒，处理器延迟 50 ms。单 Worker 各从 256 条积压开始，双 Worker 按预热速率自动补足至 307 条，结束后四组均有剩余积压。

```powershell
$output = Join-Path ([System.IO.Path]::GetTempPath()) ('jobs-replica-smoke-' + [guid]::NewGuid())
$env:DOTNET_PROCESSOR_COUNT = '4'
dotnet build benchmarks/Full.NET.Benchmarks/Full.NET.Benchmarks.csproj -c Release -m:4
dotnet benchmarks/Full.NET.Benchmarks/bin/Release/net11.0/Full.NET.Benchmarks.dll jobs-capacity --providers sqlserver,mysql --concurrency 2 --replicas 1,2 --handler-delay-ms 50 --repetitions 1 --warmup-seconds 1 --duration-seconds 3 --seed-jobs 256 --batch-size 8 --handler-keys 8 --failing-handler-keys 1 --lease-seconds 30 --lease-renewal-seconds 5 --output $output
```

| 数据库 | Worker | 实测秒数 | 成功 | 预期失败 / 实际失败 | 终态数/秒 | 队列 P50 / P95 / P99（ms） |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| SQL Server | 1 | 3.071959 | 84 | 12 / 12 | 31.25 | 61495.160 / 63012.452 / 63012.456 |
| SQL Server | 2 | 3.152193 | 154 | 22 / 22 | 55.83 | 61655.790 / 63033.582 / 63170.785 |
| MySQL | 1 | 3.155781 | 84 | 12 / 12 | 30.42 | 61429.427 / 62984.925 / 62984.929 |
| MySQL | 2 | 3.126668 | 164 | 22 / 22 | 59.49 | 61614.334 / 63037.616 / 63118.038 |

| 数据库 | Worker | 领取控制锁调用 | 锁等待增量（次 / ms） | Dapper P95（ms） | 数据库容器平均 CPU（占宿主） | 进程分配（字节） |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| SQL Server | 1 | 12 | 1 / 0 | 6.66 | 0.19% | 12004112 |
| SQL Server | 2 | 61 | 11 / 42 | 6.86 | 0.66% | 31776488 |
| MySQL | 1 | 12 | 0 / 0 | 8.90 | 0.26% | 4378920 |
| MySQL | 2 | 58 | 3 / 13 | 7.03 | 0.50% | 10024104 |

四组正确性检查通过。处理器调用数与终态数一致，重复尝试、结束时仍在运行、终态残留租约、Dapper 失败和取消均为 0。MySQL 连接池峰值活动连接数为 2 和 4，等待 P95 为 1.97 ms 和 1.64 ms，连接超时均为 0。SQL Server 的 SqlClient 计数器未提供连接池排队和超时统计，其数据库会话采样为 2 和 4。锁等待为独立数据库容器的累计增量，无法归因到单条 SQL。

双 Worker 的终态吞吐比单 Worker 高 78.7% 和 95.6%，队列 P95 分别增加 21.130 ms 和 52.691 ms。队列时延含预置的约 60 秒积压。样本只覆盖同机工作作用域竞争，未覆盖跨进程或跨节点、慢任务续租、任务级数值上限的吞吐、重复采样或长期容量。生产容量状态仍为 `Capacity-not-verified`。

## 慢任务跨越原租约的续租样本

任务快照为 `jobs-slow-lease-1230`，Release 源版本为 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 加当时的工作区改动。报告 `77339f11-dbeb-4319-98df-959e4820a0e5` 生成于 `2026-12-30T06:41:29Z`。基准程序集 SHA-256 为 `f9c1b0ac2a09dc77e0c4303f391a0301c6bc0b8524bfa87dea44eab6f0326909`，Jobs 程序集为 `9bccf0ea17e0065b73d1c457e34000b04b469408405231d9530abd6cef63e14f`。下表摘录自系统临时目录中的原始 `report/report.json`，原文件 SHA-256 为 `c5b75179ec670eee6c5f7983fc58d077dfa3e895d468b6210f008d57aa4ea1f1`。

硬件、操作系统和数据库版本同上。基准进程的 `DOTNET_PROCESSOR_COUNT` 为 4。每组使用两个任务定义，均按定义串行，单 Worker 最大并发和单批领取量均为 2，其中一个处理器按预期失败。处理器延迟设为 32 秒，租约为 30 秒，每 5 秒续租。基准预热 1 秒，采样 31 秒，再等待已领执行结束。基准会为双 Worker 场景自动添加单 Worker 对照，因此两库共四个样本。

```powershell
$output = Join-Path ([System.IO.Path]::GetTempPath()) ('jobs-slow-lease-' + [guid]::NewGuid())
$env:DOTNET_PROCESSOR_COUNT = '4'
dotnet build benchmarks/Full.NET.Benchmarks/Full.NET.Benchmarks.csproj -c Release -m:4
dotnet benchmarks/Full.NET.Benchmarks/bin/Release/net11.0/Full.NET.Benchmarks.dll jobs-capacity --providers sqlserver,mysql --concurrency 2 --replicas 2 --handler-delay-ms 32000 --repetitions 1 --warmup-seconds 1 --duration-seconds 31 --seed-jobs 64 --batch-size 2 --handler-keys 2 --failing-handler-keys 1 --lease-seconds 30 --lease-renewal-seconds 5 --output $output
```

| 数据库 | Worker | 含排空的实测秒数 | 处理器最短耗时（ms） | 处理器调用 / 终态 | 批次续租 SQL 次数 | 领取锁调用 | 锁等待增量（次 / ms） |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| SQL Server | 1 | 32.014065 | 31998.502 | 2 / 2 | 6 | 1 | 0 / 0 |
| SQL Server | 2 | 32.031399 | 31998.547 | 2 / 2 | 6 | 1767 | 4 / 14 |
| MySQL | 1 | 32.033773 | 32003.724 | 2 / 2 | 6 | 1 | 0 / 0 |
| MySQL | 2 | 32.027129 | 32008.326 | 2 / 2 | 6 | 1876 | 1 / 3 |

每组都记录了预期的 1 成功、1 失败，处理器耗时均超过原租约。重复尝试、终态残留租约、排空后仍运行、Dapper 失败和取消均为 0。MySQL 单、双 Worker 的连接池活动连接峰值为 2 和 3，等待 P95 为 2.27 ms 和 1.15 ms，连接超时为 0。SQL Server 的活动连接采样峰值为 0 和 3，SqlClient 未披露排队和超时统计。

双 Worker 的基准循环在空批次后等待 10 ms，领取锁调用因此显著高于单 Worker 样本。该条件使两个工作作用域在原租约附近保持竞争，生产轮询的调用频率仍需独立观察。样本只验证了同机持续续租，每组只有两个终态。跨节点故障恢复和生产容量仍待验证。
