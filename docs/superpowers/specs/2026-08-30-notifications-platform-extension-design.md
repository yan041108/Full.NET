# Notifications 统一消息平台扩展设计规格

**状态：** Approved（2026-08-30，经当前授权用户审查批准）

**批准基线：** `main@007de9aa91dd6a31788b12a829d07b63aeab1e7a`

**适用范围：** 现有 `Full.NET.Modules.Notifications` 的 Host/Tenant 收件箱、公告、模板、外部渠道、Provider Profile、路由、投递、回执和用户偏好

**批准依据：** [`2026-08-30-unified-notifications-workflow-design-assessment.md`](../../verification/2026-08-30-unified-notifications-workflow-design-assessment.md)
**实施计划：** [`2026-08-30-notifications-platform-extension.md`](../plans/2026-08-30-notifications-platform-extension.md)

**2026-10-19 实现复核：** 本规格描述目标约束，不代表各项均已接通生产路径。基于 `main@49345c3c9823360071433adb4928e09691a35d62` 的静态审查发现 Failover 目标物化、Match 条件、提前/并发回执、异常重试预算存在缺口；偏好、配额、订阅发送约束及外部渠道按收件人选语言仍未闭环。问题与分批整改建议统一见[现有计划的复核章节](../plans/2026-08-30-notifications-platform-extension.md#review-2026-10-19)。2026-10-19 当次任务仅更新文档。2026-10-23 用户已另行授权连续实施三个整改批次；实际完成范围与本次证据仍以同一计划的活动清单为准，既有 Approved 设计约束继续有效。

## 1. 决策摘要

统一消息中心是独立平台模块，不以 Workflow 是否实现为前提。现有公告、Host 站内信、未读/已读、SignalR 与 Outbox 修复链路继续作为内建基础能力；新增范围是 Tenant 收件箱、不可变模板版本、逻辑通知、接收人解析、外部渠道投递、多个 Provider Profile、显式场景绑定、回执、偏好、重试、对账和运维控制面。

公告和站内信属于模块内建渠道。短信、邮件、企业微信、微信公众号、钉钉及以后新增渠道属于可选 Provider。业务模块提交“发送什么、给谁、业务场景和幂等键”，不得直接选择厂商 SDK、读取 Provider Secret 或把多个 Active Profile 等同于自动群发。

本 Spec 批准架构和交付门禁，不宣称外部 Provider 已实现。首个真实外部 Provider 必须在对应任务启动前明确厂商/协议、凭据来源、测试环境、费用/频控和回执能力。

## 2. 已批准的长期决策

1. 数据链为 `Intent 1 → Recipient N → Inbox 0..1 / Delivery N → Attempt 1..N`；一次用户通知与一次渠道尝试不是同一事实。
2. 模块内建 `Announcement` 与 `Inbox`；外部渠道通过闭合 `ProviderTypeCatalog` 和显式 Adapter 接入。
3. 同一 ProviderType 可创建多套 Host/Tenant Profile，可启用多套；是否使用由 Producer/Scene Binding 决定，不能仅凭 `IsActive` 自动发送。
4. 首版路由模式为 `Single / FanOut / Failover / Match`。`FanOut` 必须显式批准；`Failover` 只在可比较失败类别和幂等边界内切换。
5. Profile Secret 只保存部署 Secret Reference；数据库与管理 API 不接收、不回显明文 Secret。直接托管 Secret 需要独立安全 ADR。
6. Host 管理 Profile 默认不被租户继承。只有 Profile 标记可共享且 Binding 显式列出允许租户/范围时可使用；租户管理员看不到 Host Secret 或其他租户配置。
7. 普通可操作通知首版只提供登录后深链；免登录一键审批、验证码、登录挑战和支付验证不进入通用模板能力。
8. 通知政策优先级固定为强制业务/合规政策 → 租户场景政策 → 同意与静默时段 → 用户偏好 → 成本/降级；用户偏好不能关闭安全、合规或交易强制通知。
9. 通知和 Workflow Todo 不合表；统一工作台在 Query/UI 层组合。
10. 数据库为未读数权威；SignalR 只提示客户端刷新。缓存必须可由数据库重建，不用 `HINCRBY` 作为唯一事实。

## 3. 目标与非目标

### 3.1 目标

- 保持现有 Host 公告、站内信和 Realtime API 兼容，并纵向扩展到受信 Tenant 作用域。
- 模板 Draft/Published version、参数 Schema、发布审计和版本固定绑定。
- 逻辑 Intent、接收人、内建 Inbox、外部 Delivery/Attempt、回执和最终状态分层。
- 可配置多套 Provider Profile，并按业务模块、Producer、Scene、Channel 和作用域显式绑定。
- Secret Reference、租户隔离、精确权限、内容分级、脱敏、频控、配额和回执验签。
- 租约 Worker、有界重试、退避/抖动、死信、重放、对账和低基数可观测性。
- SQL Server/MySQL、Host.Api/Worker Native AOT 和真实 Provider 沙箱验证。

### 3.2 非目标

- 同时交付所有短信、邮件和企业 IM 厂商。
- 承诺“必达”、恰好一次、外部已读或跨厂商完全相同的状态语义。
- 允许业务模块提交任意 URL、Header、脚本、SDK 参数或 Secret。
- 把验证码、认证挑战、支付验证的生成、有效期、尝试次数和验证状态迁入 Notifications。
- 让外部渠道回执直接触发 Workflow approve/reject 或其他业务状态变更。
- 在没有真实 Provider 前创建空 Adapter 项目、伪回执或无意义通用接口层。

## 4. 模块边界

| 参与者 | 边界 |
| --- | --- |
| 业务 Producer | 提交稳定 ProducerKey、SceneKey、TemplateKey/Version、Recipient、参数和 IdempotencyKey；不选择 Secret |
| Identity / Organization | 通过最小批量 Port 解析并验证用户、联系方式、租户和状态；Notifications 不查其表 |
| Settings | 不承载 Notifications 领域参数；Provider Profile 与路由由 Notifications 自有强类型表拥有 |
| Files | 附件和媒体只保存受控 FileId；投递前重新验证权限、租户、状态和 Provider 限制 |
| Messaging | 需要跨模块可靠交付的 Intent/业务事件走现有 Outbox/Inbox；Notifications 内部 Delivery Worker 使用自有任务表 |
| Realtime | 数据库提交后发布低延迟提示；失败由现有 Outbox 修复路径和客户端权威重读收敛 |
| Workflow | 只发布待办提醒事实；Notifications 不读取或更新 Workflow 表，也不执行审批动作 |

Notifications 生产 SQL 只访问 `fn_notifications_*`。所有外部 I/O 必须发生在数据库事务外。

## 5. 领域模型

| 表 | 用途与关键约束 |
| --- | --- |
| 现有公告/收件箱表 | 保持兼容，逐步补可信 Scope 与扩展引用；禁止重建第二套内建 Inbox |
| `fn_notifications_template` | 稳定 TemplateKey、Scope、Channel/内容类别和 Draft 指针 |
| `fn_notifications_template_version` | 不可变主题/正文/参数 Schema、内容分级、Hash 和发布审计 |
| `fn_notifications_intent` | ProducerKey、SceneKey、业务幂等键、模板版本、路由快照和状态 |
| `fn_notifications_recipient` | Intent 的受信接收主体、地址快照摘要和解析状态 |
| `fn_notifications_delivery` | Recipient + Channel + ProviderProfileVersion 的一次逻辑投递及终态 |
| `fn_notifications_delivery_attempt` | 每次 Provider 调用、租约、失败类别、回执摘要和时间；追加式 |
| `fn_notifications_provider_profile` | ProfileKey、ProviderTypeKey、Scope、非 Secret 配置、SecretReference、启用状态和修订 |
| `fn_notifications_provider_profile_version` | 不可变配置快照、AdapterVersion、Hash 和发布审计 |
| `fn_notifications_binding` | 稳定 BindingKey、Scope、Draft 和最新发布版本指针 |
| `fn_notifications_binding_version` | Producer/Scene/Channel/Scope 到 ProfileVersion/路由模式的不可变显式绑定 |
| `fn_notifications_preference` | 用户可配置渠道、静默时段和营销同意；不覆盖强制政策 |
| `fn_notifications_recipient_endpoint` | Provider Profile 命名空间内的 OpenId/外部 UserId 等端点、验证状态和受保护值；手机号/邮箱仍从 Identity 权威目录解析 |
| `fn_notifications_receipt` | 验签后的去重回执、外部状态、原始载荷摘要和处理状态 |
| `fn_notifications_domain_audit` | 模块自有 B0 领域审计；Profile/Binding 发布、启停、重试、排空和死信处置同事务写入 |

所有新表使用应用端 UUID v7、PascalCase 列与显式 Dapper SQL。唯一业务幂等键为 `(Scope, ProducerKey, IdempotencyKey)`；Provider 回执 Id 只用于回执去重，不能代替业务幂等键。

Provider 专属 RecipientEndpoint 按 Scope、UserId、ProviderProfileVersion/命名空间隔离，原值使用批准的数据保护方案保存，查询/日志/管理端只返回掩码与验证状态；禁止用加密值、手机号、邮箱或 OpenId 作为日志/指标标签。

## 6. 模板与内容安全

- Template Draft 可变；Publish 产生不可变 TemplateVersion，Intent 固定绑定版本和渲染参数快照。
- 参数 Schema 使用闭合类型和显式最大长度/集合上限；未知参数、缺失必填、类型不匹配和超限在创建 Intent 时失败关闭。
- 不执行任意 JavaScript、表达式注入或远程模板。富文本只有复用现有服务端净化边界并通过具体渠道兼容测试后才能开放。
- 内容分级决定是否允许进入主题、正文、通知预览、日志、追踪和外部渠道。Secret、令牌、完整表单和 S2 数据不得写入日志、指标、Integration Event 或回执摘要。
- 附件必须声明渠道大小/类型限制和过期语义；不得把 Base64、磁盘路径或任意 URL 写入模板参数。

## 7. Provider Profile 与多套参数

`ProviderTypeCatalog` 是代码拥有的闭合目录，至少声明 `ProviderTypeKey`、AdapterVersion、支持渠道、配置 Schema、Secret 字段、能力、回执模式和 Native AOT 状态。禁止通过反射扫描未知程序集或从数据库下载执行代码。

Profile 管理遵守以下不变量：

- 同一 ProviderType 可创建任意多套命名 Profile；ProfileKey 在作用域内稳定唯一。
- `Enabled` 只表示 Profile 可被选择，不代表所有消息自动使用。
- 非 Secret 参数可版本化存储；Secret 只保存 Reference，读取 API 仅返回 `configured/not-configured` 等状态。
- Binding 明确 ProducerKey、SceneKey、Channel、路由模式、Profile 优先级、适用条件和有效期。发布 Binding 时验证引用 Profile 均 Enabled、作用域兼容且能力匹配。
- Intent 创建时固定 BindingVersion 与 ProviderProfileVersion，避免在途消息因配置修改漂移。
- Profile 禁用阻止新 Intent 选择；是否停止、排空或转移在途 Delivery 必须由显式运维动作决定并审计。

### 7.1 环境秘密引用的部署登记

环境变量 Resolver 仅允许进程配置 `Notifications:SecretReferences:{ProviderTypeKey}` 下明确登记的完整 `env://VARIABLE_NAME` 引用。登记由部署者提供，Profile API 不能增加登记；未登记或跨提供程序引用均失败关闭。升级已有部署时，必须先登记实际使用的引用，否则原 Profile 会被拒绝解析。

```json
{
  "Notifications": {
    "SecretReferences": {
      "email.smtp": ["env://FULLNET_SMTP_SECRET"],
      "sms.aliyun": ["env://FULLNET_ALIYUN_SMS_SECRET"]
    }
  }
}
```

这里只声明引用，秘密值继续由受保护的环境注入。其他提供程序使用闭合目录中的完整键 `im.wecom`、`im.dingtalk`、`im.wechat_miniprogram`；变量名前缀不构成授权。各提供程序应登记独立引用。

## 8. 路由与状态语义

| 模式 | 语义 |
| --- | --- |
| `Single` | 选择一个确定 Profile；不可用则失败或进入人工处置 |
| `FanOut` | 向显式列出的多个 Profile/渠道分别创建 Delivery；每条独立追踪，禁止隐式多发 |
| `Failover` | 按稳定顺序尝试下一个 Profile；只对允许的瞬时/能力失败切换，永久内容错误不得换厂商重试 |
| `Match` | 用受控声明式条件选择唯一 Profile；多个命中或无命中的行为在 Binding 中明确 |

状态至少区分 `Persisted / Accepted / Sent / Delivered / Unknown / Read / Failed / Suppressed / DeadLettered`。内建 Inbox 可证明 Persisted 与用户 Read；外部 Provider 只有在可信回执支持时才能标记 Delivered。超时或无回执保持 Unknown，不能推断送达。

回执先验签、校验时间窗和去重，再更新 Delivery；状态只能按允许的单调图推进，乱序回执不能把终态回退。外部回调不得直接调用业务模块或 Workflow 动作。

### 工作流通知的启用与重投

新建交易类通知模板时，先在“工作流场景”选择预设，再选择已有渠道。预设保留语言、标题和正文，自动生成模板键及必填参数。站内信以场景键命名，外发追加渠道键。切换场景会替换预设生成的参数，清除选择后恢复手动填写。已有模板键或参数的手工草稿不能被预设覆盖。若同一语言已有内建模板，请编辑该模板。新建默认语言的站内信模板后须发布首版，否则该场景的通知会进入重试。手工配置时可调整字符串最大长度（1 至 512），修改后的草稿须重新保存才能发布。

| 预设 | 场景键 | 除通用参数外的必填项 |
| --- | --- | --- |
| 抄送 | `workflow.cc.assigned` | 无 |
| 活动创建、指派、完成、驳回 | `workflow.activity.created`、`workflow.activity.assigned`、`workflow.activity.completed`、`workflow.activity.rejected` | 无 |
| 流程完成、驳回、取消 | `workflow.instance.completed`、`workflow.instance.rejected`、`workflow.instance.cancelled` | 无 |
| 待办分配、超时升级 | `workflow.todo.assigned`、`workflow.todo.escalation` | `todoId` |
| 逾期催办 | `workflow.todo.reminder` | `todoId`、整数 `reminderSequence` |
| 手动催办 | `workflow.todo.manual_reminder` | `todoId`、`manualRequestId`、整数 `manualSequence` |

通用参数为字符串 `instanceId`、`businessType`、`businessId`，长度上限依次为 36、128、256。待办和手动请求标识均为最长 36 的字符串。站内信和外发模板使用相同参数，即使正文没有引用某个参数也应声明。例如逾期催办邮件使用 `workflow.todo.reminder.email`，正文可写“待办 {todoId} 第 {reminderSequence} 次催办”。预设只生成模板配置，渠道启用、绑定和收件人端点仍须分别配置。

工作流内建场景默认仅启用站内信。要为抄送增加邮件提醒，先发布邮件渠道配置及场景绑定，发布符合该场景参数约束的 `workflow.cc.assigned.email` 模板，再将生产者 `workflow` 的场景 `workflow.cc.assigned` 配置为允许 `inbox`、`email`。外发模板键统一为“场景键.渠道键”。收件人须有该配置版本下的有效端点。外发沿用现有偏好与投递控制，站内信保留深链。

流程节点监听通知发给发起人。创建使用 `workflow.activity.created`，指派使用 `workflow.activity.assigned`。办理人的待办到达提醒和抄送人的收件提醒仍按原场景独立发送。创建、完成和驳回按步骤、监听器键和事件去重。指派消息 `fullnet.workflow.activity.assignment_listener_requested`（v1）额外绑定本次待办或抄送记录标识，换消息标识重投也不会重复通知，不向发起人展示他人的待办入口。

首次受理站内通知时固定允许外发的渠道集合。人工活动监听器还会与节点选择取交集。每个渠道独立去重，新增渠道不会触发旧事件补发。重试仍需符合当前场景与绑定约束。

在流程设计器的活动监听器中选择外发渠道后，可以查看对应的场景键和模板键。例如，办理完成时通知发起人并发送邮件，使用场景 `workflow.activity.completed` 和模板 `workflow.activity.completed.email`。具备 `notifications.producer_scenes.read` 权限时可点击“检查场景渠道”，核对当前作用域内生产者 `workflow` 的场景是否启用，且是否同时允许站内信和所选渠道。此检查不发送消息，也不会改变草稿或场景。场景允许外发后，还需核对模板版本、渠道绑定、收件端点与个人偏好。

定向用例 `Hosted_timeout_sends_reminder_then_escalation_to_distinct_inboxes` 已在 SQL Server 和 MySQL 上通过。测试启动超时扫描、Outbox 转发和通知投递三个后台服务，按真实时间等待第 1 分钟催办和第 2 分钟升级。办理人和升级接收人各收到对应的站内信与本机测试邮件，站内信指向同一待办。升级与第二次催办同时到期时只发升级，催办次数保持为 1。SQL Server 用例使用隐式 TLS，MySQL 用例使用 STARTTLS。浏览器用例另行验证设计器查看逾期催办的默认渠道，以及按预设创建、发布站内信模板。

定向测试 `workflow-task-notification-delivery` 在 SQL Server 和 MySQL 上用不同用户发起及办理任务，经真实 Outbox 处理器生成活动通知与抄送。测试使用本机 TLS 邮箱模拟 SMTP 451 临时拒收和后续受理，核对重投去重、消息已读与流程抄送已读相互独立，以及原投递重试时的邮件标识。SMTP 受理不代表外部邮箱最终送达。

企业微信应用消息逐个投递。厂商返回收件人不可见错误 `81013`，或把该收件人列入 `invaliduser`、`unlicenseduser` 时，投递直接标记为失败。发送响应格式异常时保留未知状态，等待对账。Worker 在外发前复核企业账号归属，排队期间被撤销的账号不会触发厂商调用。站内信沿用原场景。双库用例 `workflow-wecom-delivery` 通过审批驳回触发站内信及企微 Worker，并在本地 HTTP 夹具验证这些结果。

钉钉互动卡片投递核对本次卡片标识和唯一单聊目标的投放结果。目标明确拒绝时终止投递，响应无法确认本次目标时保留未知状态并等待对账。双库用例 `workflow-dingtalk-delivery` 通过审批驳回生成站内信和卡片，在本地 HTTP 夹具覆盖回执先于发送记录到达、重复回执及送达后收到旧失败回执。回执只更新消息投递状态，流程实例仍保持原业务状态。

工作流抄送的短信场景可启用 `inbox` 和 `sms`。短信模板 `workflow.cc.assigned.sms` 的主题填阿里云已发布的模板编码，正文文本填与厂商模板匹配的 JSON 参数对象，例如 `{"instance":"{instanceId}"}`。收件人在相同 Profile 版本下用验证码确认手机号。解绑会在同一事务清理验证记录和端点，之后可重新登记。Worker 在读取待发送记录时只使用已验证端点。

短信网关明确拒绝时按厂商错误码分类。响应缺少发送状态或受理编号时保留未知状态，等待对账。阿里云推送采用批量状态报告，当前 Full.NET 回执入口消费经可信转发的单条、已签名报告，按 `BizId` 关联投递。报告必须带有布尔送达结果。定向用例 `workflow-sms-delivery` 使用本地 HTTP 夹具覆盖验证、解绑、短信受理和回执去重。

微信小程序订阅消息按用户、App 和模板预留一次性许可。微信明确受理后核销许可。微信返回 `43101` 时撤销本次预留，后续通知须使用另一份有效许可。响应缺少有效结果码时，投递和许可保留待对账状态。定向用例 `workflow-miniprogram-delivery` 使用本地微信 HTTP 夹具，覆盖登录码绑定、授权上报防重、抄送投递及消费和撤回行为。uni-app 微信端已接入站内信内的绑定和原生订阅弹窗。H5 与支付宝构建不包含此入口。

微信端构建时以 `VITE_WECHAT_SUBSCRIPTION_PROFILE_KEY` 指定已启用的 `im.wechat_miniprogram` Profile 键，以 `VITE_WECHAT_SUBSCRIPTION_TEMPLATE_ID` 指定该 App 中已发布并供工作流通知使用的微信模板 Id。两项都为公开标识，AppSecret 继续由服务端管理。工作流外发模板的主题须使用同一微信模板 Id。当 Profile 发布新版本时，用户使用当前版本重新绑定。入口依赖站内信读取、个人登记目录读取和本人小程序绑定权限。调用订阅弹窗还需要 `notifications.wechat_miniprogram_bindings.record_subscription` 权限。

用户先绑定微信，再点“申请微信提醒”。只有微信明确返回同意或拒绝时才上报。在同一登录会话中离开或重新进入收件箱，尚未确认的上报仍可用同一授权 Id 重试。重试前核对当前发布的 Profile 版本及本人绑定。版本或绑定变化时清理旧上报，并显示当前配置供用户重新绑定或申请。退出会话后清除该状态。当前验收覆盖三端构建、H5 收件箱和微信回调的定向测试。使用真实小程序 AppId、模板和用户账号的真机验收仍待完成。

## 9. 偏好、合规与深链

拥有 `notifications.preferences.read` 的用户可通过 `GET /api/v1/notifications/my/registration-profiles` 分页读取已启用且已发布的个人登记目录。邮箱、短信需验证，小程序使用认证码交换。钉钉和企业微信自助登记须精确匹配服务端预先核实的账号。配置键为 `Notifications:VerifiedAccounts:{scope}:{providerProfileVersionId:N}:{userId:N}`，其中 `scope` 为 `host` 或 `tenant:{tenantId:N}`，GUID 使用无连字符的小写格式。API 登记和 Worker 发送前都要复核，未配置或已撤销时拒绝登记与投递。请通过受控配置源提供映射，渠道版本变更时更新映射。

- Producer/Scene Catalog 声明 `Mandatory / Transactional / Informational / Marketing` 类别、允许渠道和降级策略。
- 安全/合规强制消息可绕过普通关闭偏好，但仍受合法渠道、费用和内容政策限制；营销消息必须有明确同意，路由不能强行开启。
- 静默时段只延迟允许延迟的 Delivery；紧急强制场景必须在 Catalog 中显式声明并审计。
- 首版可操作通知仅携带登录后深链和不可猜测资源 Id；进入目标页面后重新校验会话、租户、权限、资源归属和当前状态。

## 10. Worker、重试、频控与恢复

- Delivery Worker 使用有界 BatchSize、Poll、并发、租约和 Provider 级限流；满批立即继续，未满才等待。
- SQL Server 采用等价非阻塞领取语义，MySQL 8 在短事务内使用 `FOR UPDATE SKIP LOCKED`；领取、续租、成功/失败终态保持一致锁顺序。
- Attempt 先取得租约再在事务外调用 Provider，调用结果用 ExpectedLeaseGeneration/Revision 提交；崩溃可导致至少一次调用，Adapter 必须使用业务幂等键或回执对账。
- 失败分类为瞬时、频控、认证/配置、内容永久、收件人永久、未知。只有瞬时和明确频控错误进入有界指数退避；永久错误直接终止或死信。
- 阿里云短信、钉钉卡片、企业微信与微信小程序订阅消息的发送重试由投递 Worker 控制。HTTP 5xx 或响应丢失时，发送客户端将本次结果交给适配器分类，宿主 HTTP 策略不自动重发。微信小程序的单次登录码交换和钉钉审批创建也使用单次调用客户端。令牌获取与审批状态查询保留有界 HTTP 重试。
- 登记钉钉审批镜像需要 `notifications.dingtalk_approval_sync.create` 和 `workflow.instances.read`。工作流按当前宿主或租户作用域核验实例，复用实例详情的发起人、参与人和协作准入规则。空实例标识返回 400，实例不在当前作用域或不存在返回 404，无实例读取权限返回 403；请求通过校验后才写入待同步记录。
- 具备镜像查看、登记与工作流实例读取权限的操作者可从工作流实例详情打开登记。登记页重新读取实例后带入实例标识和业务标题，操作者填写钉钉发起人和部门后确认提交。切换账号或租户会丢弃原草稿。
- 同一作用域内，一个工作流实例只登记一条钉钉审批镜像。并发提交或回执丢失后重提时，发起人、部门、标题和摘要一致则返回已保存记录。文本首尾空白忽略，空白摘要按未填写处理。内容不同返回 `409` 与 `notifications.dingtalk_approval_sync.registration_conflict`，并保留首次登记内容。
- 钉钉审批镜像在事务外调用创建接口前，以租户作用域和记录当前状态原子占用出站。获得有效的钉钉实例标识后完成绑定。创建结果不明或调用中断时保留占用，API 与管理端显示 `outbound_unknown` 待对账，轮询和人工重试均不能再次创建。凭据缺失或令牌获取失败等尚未调用创建接口的错误仍可人工重试。
- 回填功能启用前，在钉钉审批模板中准备由应用写入、审批参与者不可编辑的文本字段，并将名称填入 `Notifications:Providers:DingTalk:Workflow:ReconciliationFieldName`。新审批写入镜像记录标识。回填只使用已配置字段的唯一值和远端发起人核验来源，已绑定到其他镜像的实例不能回填。本地未留下关联证据的历史记录继续挂起。 [钉钉发起审批](https://open.dingtalk.com/document/development/create-an-approval-instance) · [钉钉实例详情](https://open.dingtalk.com/document/development/get-details-single-approval-instance)
- 回填单独授权 `notifications.dingtalk_approval_sync.reconcile`。在同一事务内按租户与当前待对账状态绑定实例，更新外部镜像状态，并记录操作人和证据引用。回执丢失后使用同一实例号重提时复用已保存结果。当远端详情无法核验时维持待对账状态。
- 已绑定的审批镜像只从进行中推进到完成或终止。回调与轮询都按租户作用域、已绑定实例号和当前状态更新，首个提交的终态保留审批结果及成功同步时间。重复或迟到回调确认当前已保存状态。轮询失败只写进行中镜像的诊断，不改动成功同步时间。
- Provider、租户、Producer 和 Scene 均可配置有界配额；未知或缺失配置失败关闭，不允许无界并发。
- 重放、强制重试、切换 Profile、排空和死信解除均需独立权限、理由和 B0 审计。

## 11. 权限与管理 API

| 权限码 | 页面/操作 |
| --- | --- |
| `notifications.templates.read` | 模板页面 |
| `notifications.templates.create` | 新建模板 |
| `notifications.templates.update` | 编辑模板 Draft |
| `notifications.templates.publish` | 发布模板版本 |
| `notifications.provider_profiles.read` | Provider Profile 页面 |
| `notifications.provider_profiles.create` | 新建 Profile |
| `notifications.provider_profiles.update` | 编辑 Profile 非 Secret 配置/Secret Reference |
| `notifications.provider_profiles.publish` | 发布 Profile 版本 |
| `notifications.provider_profiles.enable` | 启用 Profile |
| `notifications.provider_profiles.disable` | 禁用 Profile |
| `notifications.bindings.read` | 场景绑定页面 |
| `notifications.bindings.create` | 新建绑定 |
| `notifications.bindings.update` | 编辑绑定 Draft |
| `notifications.bindings.publish` | 发布绑定版本 |
| `notifications.deliveries.read` | 投递与 Attempt 只读控制面 |
| `notifications.deliveries.retry` | 人工重试 |
| `notifications.deliveries.dead_letter` | 死信处置 |
| `notifications.preferences.read/update` | 本人偏好；管理员代管需要独立高权限码 |

实际实现时每个权限必须作为独立稳定目录项，不把斜杠组合文本直接当作单个权限。现有公告/Inbox 权限保持兼容；新增页面只能进入 `ui/admin`，不修改冻结 Layui。

管理 API 基路径继续位于 `/api/v1/notifications`，使用标准状态码、ProblemDetails、稳定 operationId 和 System.Text.Json 源生成。Profile API 不接受明文 Secret；回执 Endpoint 使用 Provider 专用路径、请求大小上限、原始 Body 验签和独立限流。

## 12. 双库、Native AOT、可观测性与容量

- 新表与索引成对迁移，验证部分 DDL 恢复、租约并发、回执去重、业务幂等和乱序状态；不得使用仅一库可用的 `ON CONFLICT` 假设。
- Provider Adapter 必须证明许可证、SDK 生命周期、超时/取消、Proxy、TLS、Native AOT 静态闭包和发布物 native binding。无法闭合时隔离到明确非 AOT 的 Worker 适配边界并记录状态，不能污染 Host.Api。
- 指标使用稳定 ProviderTypeKey、Channel、Scene 类别、结果和错误类别；禁止 ProfileKey、租户、用户、手机号、邮箱、外部消息 Id 或异常正文等高基数/敏感标签。
- 记录 Intent/Delivery backlog、oldest age、attempt rate、success/failure/unknown、Provider latency P50/P95/P99、频控、死信、回执延迟和 reconcile 差异。
- 开发阶段只验证边界与轻量回归；生产等价负载、厂商配额和成本认证前保持 `Capacity-not-verified`。

## 13. 分阶段交付

1. Tenant Inbox 与作用域：在保留 Host API 兼容的前提下建立可信 Tenant 数据、权限、未读数和 SignalR 组语义。
2. 模板与逻辑通知：Template/Version、Intent/Recipient、参数 Schema、策略与内建 Inbox 闭环。
3. Profile 与 Binding 控制面：多套配置、Secret Reference、版本快照、Single/FanOut/Failover/Match 和精确权限。
4. 首个外部 Provider：只选择一个真实 Provider，完成沙箱、回执、双库、AOT/隔离、限速、死信和对账。
5. 用户偏好与多 Provider：在真实政策和费用边界确认后开放偏好、静默时段、显式多发与故障转移。

每阶段必须形成独立可验证纵向切片。计划或 Spec 存在不代表实现；现有 Notifications 继续保持其已验证范围，新扩展能力保持 `Planned`，直到对应证据完成。

## 14. 阶段启动门禁

- 首个外部 Provider 的厂商/协议、凭据、沙箱、费用、频控、回执和许可证未明确时，不开始 Provider 实现。
- Producer/Scene 没有真实业务消费者时，不创建通用 Extras、占位事件或 Provider Profile。
- 共享 Host Profile 的允许租户范围、费用承担和管理员可见性必须在启用共享前配置并验证；默认不共享。
- 免登录动作、认证验证码、支付验证、营销跨渠道和 S2 内容需独立安全/合规批准，本 Spec 不自动授权。

## 15. 参考

- [批准评估](../../verification/2026-08-30-unified-notifications-workflow-design-assessment.md)
- [现有 Notifications 能力状态](../../roadmap/capability-status.md)
- [ADR-0002 模块化单体演进](../../architecture/adr/ADR-0002-modular-monolith-evolution.md)
- [ADR-0006 事务 Outbox/CDC/Kafka](../../architecture/adr/ADR-0006-transactional-outbox-cdc-kafka-event-delivery.md)
- [ADR-0008 API Native AOT](../../architecture/adr/ADR-0008-api-native-aot-runtime-boundary.md)
