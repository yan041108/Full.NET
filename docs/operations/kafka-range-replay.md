# Kafka 一次性范围重放

## 1. 适用边界

该能力用于按已批准 Topic 的时间段或 Offset 区间修复投影、核对 Inbox 幂等行为。它不是常驻 Consumer，也不是清空 DLQ 的批处理捷径。

- 重放 Consumer 使用唯一临时 GroupId 和显式 `Assign`，不调用正式 Group 的 Offset Commit。
- 开始前固定每个分区的起止 Offset；Offset 请求的上下界均包含，时间请求的结束时间为不包含边界。
- Topic 必须来自静态 `IIntegrationEventSubscriptionCatalog`，消息仍通过原有 Envelope 校验、订阅 Catalog、Inbox、业务事务与 Handler。
- 重复 MessageId 由 Inbox 返回 `AlreadyProcessed`；同 ID 不同 PayloadHash 失败关闭。
- 底层请求模型保留 1–100000 的离线工具边界。当前 HTTP 同步入口每次最多处理 1000 条，并受 `Messaging:KafkaReplay:MaximumSynchronousMessages` 的更小配置约束。只有在操作处于 `partial` 且累计拒绝次数为零时，快捷入口才返回 `limitReached=true`。恰好在预算内完成整个窗口时，返回 `completed`。
- API 重放默认关闭。只有显式设置 `Messaging:KafkaReplay:Enabled=true`，同时配置 Kafka `BootstrapServers`、独立 `ClientId`，并把整个同步操作超时限制在 5–45 秒内才会开放。单次最多处理 32 个分区；空分区列表只有在 Topic 实际分区数不超过该上限时才允许。

## 2. 权限与审计

API 为 `POST /api/v1/messaging/kafka/replay`，必须具备独立权限 `messaging.kafka.range_replay`。DLQ 单条重放权限不能替代该权限。

每次重放意图须提供非空 UUID `requestId` 和 1–512 字符审计原因。响应丢失时用同一操作者、请求键和正文重试。变更正文或操作者会返回冲突。执行锁被占用时稍后重试；已开始执行的操作返回原 `operationId` 和当前累计结果，不自动开启下一批。

系统先记录操作并提交执行审计，再访问 Broker。通过 `GET /api/v1/messaging/kafka/replay-operations/{operationId}` 查询状态、执行次数和各分区的 `nextOffset`。

- `partial` 表示窗口还有未确认的位置。核查本次是否达到预算或遇到拒绝。处理拒绝原因后，使用原操作 ID 显式继续。
- `result_unknown` 表示上次执行结果尚未确认。核对 `hasUnconfirmedMessage`、分区检查点和 Inbox，保留原窗口和订阅身份。
- `blocked` 表示资源或窗口不可用，例如分区 EOF 早于固定窗口终点。先核查资源身份和保留水位，禁止通过新请求键跳过缺口。

核查完成且满足恢复条件后，向 `POST /api/v1/messaging/kafka/replay-operations/{operationId}/execute` 提交包含 `reason` 的请求。每次调用仍受原窗口和单次预算约束。

## 3. CLI

CLI 通过受保护 API 执行，令牌只从环境变量读取，避免出现在进程参数与 Shell 历史中。

```powershell
$env:FULLNET_ACCESS_TOKEN = '<host access token>'
$requestId = [Guid]::NewGuid() # 在首次调用前保存，重试时复用该值
dotnet run --project src/Tools/Full.NET.Messaging.Cli -- `
  --request-id $requestId `
  --api-base-uri https://fullnet.example.com `
  --topic messaging.organization-unit-changed.v1 `
  --consumer fullnet.identity.organization-unit-projection `
  --from-offset 1200 `
  --to-offset 1299 `
  --partitions 0 `
  --max-messages 100 `
  --reason 'repair organization projection gap'
```

时间范围使用 `--from-time` 与 `--to-time`，必须传 UTC 时间；时间与 Offset 参数不得混用。

Helm 默认保持 `api.kafkaReplay.enabled=false`。启用时必须在 API 角色 Release 中配置 `api.kafkaReplay.bootstrapSecretName`，Chart 才会向 API 注入 Broker Secret、同步消息上限和执行超时；Worker 的 Kafka Secret 不会隐式共享给 API。生产/预发布只允许 `Ssl` 或 `SaslSsl`；使用 `SaslSsl` 时还必须配置机制以及用户名、密码 Secret，禁止把凭据写入普通 Values。

## 4. 执行前后核对

执行前记录正式 Consumer Group 的分区提交水位、目标 Inbox 行数、目标投影版本和当前 Lag。执行后按以下步骤核对结果。

1. 确认正式 Group 提交水位未因重放改变。
2. 快捷入口返回操作累计计数，应满足 `processedMessages + alreadyProcessedMessages + rejectedMessages = scannedMessages`。同一条消息被多次拒绝会累计多次，不能用扫描总数推算检查点。
3. 只有 `state=completed` 才能确认整个窗口完成。HTTP 200 和 CLI 退出码 0 只表示调用成功。
4. 确认 Inbox 没有 PayloadHash 冲突，业务投影对账收敛。
5. 按 `operationId` 和审计明细中的 `attempt` 核对执行记录。创建、开始执行和请求取消都会写入 `requested`，分别对应明细状态 `prepared`、`requested`、`cancel_requested`。审计结果 `success` 也可能对应 `partial` 或 `cancelled`。缺少执行结果时先查询操作状态和检查点，禁止直接整段重放。

## 5. 仍未解除的生产门禁

该工具已具备构建、真实 Kafka 固定水位、Dispatcher/Inbox 重复副作用阻断和双数据库 API 权限证据，但当前只批准小于等于 1000 条、最多 32 分区、最长 45 秒的同步运维窗口。每个同步 Kafka 元数据调用前后都会检查取消，单次原生调用仍可能占用最多 10 秒余量；该余量与 5 秒终态审计共同保持在默认 60 秒 Ingress 窗口内。大范围或长时间重放必须另行实现持久化异步作业，不得通过提高 Ingress 超时绕过。整体状态继续为 `Capacity-not-verified`，不得据此提升 CDC/Kafka 主链路的生产认证状态。
