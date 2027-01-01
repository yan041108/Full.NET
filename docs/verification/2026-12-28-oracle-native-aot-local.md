# PostgreSQL 与 Oracle 选装 Native AOT 定向验收

工作区为 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，任务快照 `oracle-native-aot-local-20261227`。本轮验证 Oracle FAQ、人工发布与 v4 历史所用的 Host.Api 原生产物，并复验 PostgreSQL 和 Oracle 主库的重复登录与业务写入。

## 发布

Windows 上使用 Docker Desktop 29.10.2 的 Linux x86-64 引擎及 `fullnet-native-aot-publish-sdk:11.0.100`。发布容器使用 2 vCPU、16 GiB，按仓库 Oracle 选装契约执行 `dotnet restore` 和 `dotnet publish`，配置为 Release、`linux-x64`、自包含、`FullNetPublishMode=NativeAot`、`RuntimeFrameworkVersion=11.0.0`、`FullNetOracleNative=true`。仓库以只读方式挂载，构建中间文件位于容器内，验收输出位于系统临时目录。告警由仓库现有 `validatePublishWarnings` 处理。[选装发布契约](../../scripts/testing/api-native-aot-publish-contract.mjs) · [选装边界](../architecture/adr/ADR-0016-oracle-native-aot-opt-in-boundary.md)

产物为 201,750,576 字节的 Linux ELF，SHA-256 为 `efc6767781611e0070f15205d3c3ac3c0fcd444b1a4db44ce973729be99e7e58`。完整发布日志的 14 条告警均在选装门禁登记范围内，其中 7 条来自 ODP.NET。第一次生成本地验收清单时传给 Node 的参数位置有误，随后按同一完整日志和 ELF 重新通过告警门禁、文件头和大小校验，并生成清单。

## 原生运行

Integration Release 以 `FullNetOracleNative=true` 构建，零警告、零错误，按精确筛选发现 4 项。Linux 测试容器以 `FULLNET_NATIVE_AOT_PUBLISH_DIR` 指向本轮 ELF。数据库为 `postgres:17-alpine` 和 Oracle Free `23.26.4.0.0`，迁移使用 JIT Migrator，知识索引使用 JIT Worker 和测试模型。正式 HTTP 请求由原生 Host.Api 处理。

| 场景 | 提供程序 | 结果 | 用例耗时 |
| --- | --- | --- | ---: |
| 重复登录和业务写入 | PostgreSQL | 通过 | 13.8 秒 |
| 重复登录和业务写入 | Oracle | 通过 | 43.8 秒 |
| 人工发布与 v4 历史 | Oracle | 通过 | 78.0 秒 |
| FAQ 修订、索引、审核、发布与撤销 | Oracle | 通过 | 120.7 秒 |

共 4 项通过、零失败、零跳过，总计 4 分 32 秒。Oracle 人工发布覆盖宿主和租户的 v4 历史读写，FAQ 覆盖两个作用域的真实根锁争用与取消。原始 TRX 和宿主日志位于系统临时目录 `fullnet-oracle-native-aot-20261227`。当前证据覆盖 Linux Host.Api 与上述关系型业务路径。生产容量、CDC 切流和生产容灾恢复沿用各自的验收记录。
