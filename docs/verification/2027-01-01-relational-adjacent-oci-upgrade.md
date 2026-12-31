# PostgreSQL 与 Oracle 相邻正式 OCI 候选升级回归

| 输入 | 应用提交 | 正式 OCI 作业 |
| --- | --- | --- |
| 上一版 | `305b9587aea6a1f6e3e78b96b814ca0379d7ed27` | [52976773096](https://github.com/yan041108/Full.NET/actions/runs/52976773096) |
| 本次干净候选 | `2a0730dc6f1ed269fc7376f4cb45bfb0ac82e057` | [53022624945](https://github.com/yan041108/Full.NET/actions/runs/53022624945) |

本次候选由 [JIT 作业 53020283854](https://github.com/yan041108/Full.NET/actions/runs/53020283854) 构建。两库 Production 启动和存量升级复用以下镜像。[原始回执 18354553093](https://github.com/yan041108/Full.NET/actions/runs/53022945213/artifacts/18354553093)

| 角色 | 本次候选 manifest digest |
| --- | --- |
| Migrator | `sha256:d2c57123f04245b827d154aad138782089c438b42d429f86d75c954aad17ba67` |
| Worker | `sha256:9156cbc7bd6a2c899019787f25f90eeacd7983185bcf4331ac54371778c8fdc2` |
| API | `sha256:234f9dc5580094f7947bc173cd895ebe1fd5ce6701d6b4952a1f2245d3fa709a` |

| 数据库 | Production TLS 校验 | 升级前 → 升级后台账 | 升级执行／重跑执行 |
| --- | --- | --- | --- |
| PostgreSQL | `VerifyFull` | 8 → 8 | 0／0 |
| Oracle | `ServerCertificateDn`（TCPS 信任钱包） | 9 → 9 | 0／0 |

两版正式候选的迁移脚本一致，两库原始回执均记录 `interrupted: null`。在 GitHub Actions 独立数据库中，两库均通过存量数据保留、迁移账号与 API／Worker 最小权限核验。旧版、新版和回退到旧版后，API 与 Worker 均就绪，累计消费的 Outbox 事件分别为 1、2、3 条，应用回退前后的迁移台账摘要一致。使用同一组正式归档在本地隔离 Docker 环境复跑，得到相同的台账和消费结果。

独立数据库探针覆盖了有待执行脚本时的记账前暂停。PostgreSQL 回滚未提交的 DDL，Oracle 保留已提交的 DDL 和断点，两库均验证解除暂停后可完成记账。

本地隔离回归和 GitHub Actions 发布门禁均使用本次候选和六份原始启动、升级及上一版 OCI 回执校验真实 Helm 渲染结果。27 个场景中，6 个正常放行，21 个在备份或 Helm 更新前被阻断，涵盖回执缺失、失败、镜像摘要漂移及上一版回执被替换。正式门禁回执中的三个镜像摘要与 OCI 候选一致，七份输入文件均按原始字节复核 SHA-256。[正式发布门禁回执 18355485481](https://github.com/yan041108/Full.NET/actions/runs/53025219045/artifacts/18355485481)
