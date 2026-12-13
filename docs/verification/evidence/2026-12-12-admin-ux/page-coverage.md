# 后台逐页测试清单

共 137 个路由模式。菜单列列出 r20 实际到达页面并显示主区域的身份。补充记录来自公开入口、路由守卫、参数页面、表单检查及独立业务回执。点击记录不代表已提交表单。见[r20 标准操作](r20-page-recheck.json)、[补充交互](r16-extra-pages.json)、[业务读回](r16-operations.json)及[工作日历](r16-calendar.json)。

| 页面 | 路由 | r20 菜单访问 | 补充记录 |
| --- | --- | --- | --- |
| 工作台 | / | 宿主、租户 | 宿主点击检查会话、查看全部。租户点击检查会话、查看全部。 |
| 登录 | /login | — | 匿名→/login |
| 注册 | /register | — | 匿名→/register |
| 找回密码 | /recover-password | — | 匿名→/recover-password |
| 租户上下文 | /tenant-context | 宿主、租户 | 宿主点击查询、重置筛选；租户点击查询、重置筛选。 |
| 安全设置 | /account/security | 宿主 | 正式登记管理员 TOTP，验证首次改密。 |
| 个人资料 | /account/profile | 宿主 | 手机号与证件号只读，昵称未保存刷新后恢复。 |
| 租户管理 | /tenants | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 租户套餐 | /tenant-packages | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 租户品牌 | /settings/tenant-branding | 宿主、租户 | 宿主显示租户上下文提示。切换测试租户，修改标题、刷新读回、恢复原值并复核。 |
| 租户开通 | /tenant-onboarding | 宿主 | 创建测试租户、绑定套餐及初始化首位成员。 |
| 租户成员 | /identity/tenant-members | 租户 | 租户点击查询、重置筛选、刷新。 |
| 企业申请 | /enterprise-requests | — | 宿主和专用租户均为 403。 在独立 SQL Server 样例 Host，真实浏览器 6 个场景通过。 |
| 租户订阅 | /tenancy/tenant-subscriptions | — | 宿主→/tenants |
| 用户管理 | /identity/users | 宿主 | 多用户查询及创建普通账号。 宿主点击查询、重置筛选、刷新。 |
| 在线用户 | /identity/online-sessions | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| API Key | /identity/api-keys | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| Webhook 订阅 | /webhooks/subscriptions | 宿主、租户 | 宿主与宿主代入租户均显示企业上下文提示。站点未提交。专用环境双库订阅与投递接口通过。 |
| 接入方应用 | /identity/open-access-clients | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| OIDC 客户端 | /identity/oidc-clients | — | 宿主→/403，隔离环境双库接口通过。 |
| OIDC 授权 | /identity/oidc-authorizations | — | 宿主→/403，隔离环境双库接口通过。 |
| OIDC 签名密钥 | /identity/oidc-signing-keys | — | 宿主→/403，隔离环境双库接口通过。 |
| 注册方式 | /identity/registration-ways | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| LDAP 连接 | /identity/ldap-connections | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| OAuth 提供程序 | /identity/oauth-providers | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| OAuth 回调 | /oauth/callback | — | 匿名→/ |
| OIDC 回调 | /identity/oidc/callback | — | 匿名→/ |
| 模块清单 | /identity/modules | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 模块启用预览 | /identity/module-selection | 宿主 | 宿主点击刷新。 |
| 角色管理 | /identity/roles | 宿主 | 角色增改、授予并撤回权限、删除。 宿主点击查询、重置筛选、刷新。 |
| 菜单管理 | /identity/menus | 宿主 | 检查 529 个菜单开关的可读名称。 宿主点击查询、重置筛选、刷新。 |
| 组织机构 | /organization/units | 租户 | 新建、改名、刷新读回、禁用。 租户点击查询、重置筛选、刷新。 |
| 用户组织归属 | /organization/user-units | 租户 | 创建机构归属、刷新、设为主要、解除。 租户点击查询、重置筛选、刷新。 |
| 岗位 | /organization/positions | 租户 | 模板与 XLSX 导出下载、新建与修改岗位、刷新、禁用。 租户点击查询、重置筛选、刷新。 |
| 职级 | /organization/position-levels | 租户 | 测试职级创建、修改及停用。 租户点击查询、重置筛选、刷新。 |
| 用户岗位 | /organization/user-positions | 租户 | 创建岗位归属、刷新、设为主要、解除。 租户点击查询、重置筛选、刷新。 |
| 超级管理员 | /identity/super-administrators | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 数据字典 | /settings/dict-types | 宿主 | 字典及子项的创建、修改、禁用、删除和手机布局。 |
| 租户字典 | /settings/tenant-dict-types | — | 宿主、切换至专用租户的管理员、普通成员均为 403。隔离环境双库接口契约通过。 |
| 限时诊断 | /settings/diagnostic-policy | 宿主 | 查看当前策略，未重置全局设置。双库本机刷新和多节点收敛测试通过。 |
| 系统配置 | /settings/config-entries | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 枚举常量 | /settings/enum-catalogs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 文件管理 | /files/host-files | 宿主 | 上传、核对下载文件名及字节、读取引用和删除。 宿主点击查询、重置筛选、刷新。 |
| 存储提供商 | /files/storage-providers | 宿主 | 宿主点击刷新。 |
| Host 文档库 | /document/host-items | 宿主 | 新建、上传版本、发布、批量分享、软删除。 宿主点击查询、重置筛选、刷新。 |
| 文档分类 | /document/categories | 宿主 | 分类增改删与重名冲突。 宿主点击查询、重置筛选、刷新。 |
| 文档标签 | /document/tags | 宿主 | 候选版创建、单次提交、刷新、取消删除和确认删除。 宿主点击查询、重置筛选、刷新。 |
| 文档回收站 | /document/recycle-bin | 宿主 | 回查本批软删除文档。 宿主点击刷新。 |
| 文档分享 | /document/shares | 宿主 | 回执跳转分享列表、停用链接并匿名回查。 宿主点击查询、重置筛选、刷新。 |
| 公开文档分享 | /document/share/:shareCode | — | 先验证无效分享码；再以匿名身份打开一天有效的测试分享，读取原文件名，下载文件逐字节匹配。关闭分享并重新访问可见中文拒绝说明。 r14 手机和桌面预览核对，撤销后匿名回查。 |
| 文档权限 | /document/permissions | 宿主 | 宿主点击刷新、查询、重置。 四类无效编号零请求，有效编号 200。 |
| 文档统计 | /document/statistics | 宿主 | 宿主点击刷新、切换标签 3 次。 |
| 预览任务 | /document/preview-tasks | 宿主 | 宿主点击刷新。 |
| 导入导出任务 | /import-export/tasks | 租户 | 租户点击刷新。 |
| 报表数据源 | /reporting/data-sources | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 报表定义 | /reporting/definitions | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 报表执行 | /reporting/execute | 宿主、租户 | 宿主点击刷新；租户点击刷新。 |
| 报表导出任务 | /reporting/export-tasks | 租户 | 租户点击刷新。 |
| 已发布打印模板 | /printing/published-templates | 租户 | 租户点击刷新。 |
| 打印预览 | /printing/preview | 宿主 | 检查表单或对话框。 宿主点击刷新。 |
| AI 模型配置 | /ai/model-configs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| AI 对话 | /ai/chat | 宿主、租户 | 核对租户的会话列表和允许操作。 |
| 知识库 | /ai/knowledge-bases | 宿主、租户 | 宿主点击刷新、新建。租户点击刷新、新建。 创建、修改测试知识库并刷新读回。 |
| 知识库文档 | /ai/knowledge-documents | 宿主、租户 | 宿主点击刷新。租户点击刷新。 选定专用知识库创建文档，列表读回。 |
| 冻结评估集 | /ai/knowledge-evaluation-sets | 宿主、租户 | 宿主点击管理评估集。租户点击管理评估集。 |
| 知识费用 | /ai/knowledge-finance | 宿主、租户 | 宿主点击读取范围财务。租户点击读取范围财务。 |
| 知识运营 | /ai/knowledge-operations | 宿主、租户 | 宿主点击重新读取、读取范围财务。租户点击重新读取、读取范围财务。 |
| FAQ 维护 | /ai/knowledge-faqs | 宿主、租户 | 独立草稿提交 200，重新打开核对问题并读取首条历史。 |
| 知识搜索 | /ai/knowledge-search | 宿主、租户 | 选择知识库、输入词项。缺少模型版本时说明原因并阻止回车提交，未验证有数据命中。 |
| Agent 工具 | /ai/agent-tools | 宿主、租户 | 宿主点击切换标签 2 次。租户点击切换标签 1 次。 宿主审计列表和筛选 200，租户只能访问目录。 |
| MCP 远端连接 | /ai/mcp-remote-connections | 宿主 | 检查表单或对话框。 宿主点击刷新。 |
| Agent 运行 | /ai/agent-runs | 宿主、租户 | 宿主点击加载运行、刷新目录。租户点击加载运行、刷新目录。 |
| 支付商户配置 | /payments/merchant-configs | 宿主 | 创建停用的非默认商户，核对脱敏详情。 宿主点击刷新。 |
| 支付订单 | /payments/orders | 宿主 | 宿主刷新，双库创建结果查询契约通过。未实际扣款。 |
| 支付退款 | /payments/refunds | 宿主 | 宿主刷新，双库验证错误退款渠道被拦截。未实际退款。 |
| 大屏项目 | /goview/projects | 宿主 | 建立大屏、发布、版本预览、停用。 宿主点击刷新。 |
| 大屏编辑 | /goview/projects/:projectId/edit | — | 创建项目 201、读取和保存草稿 200，重新加载确认项目最终已停用 |
| 大屏预览 | /goview/projects/:projectId/preview | — | 发布版本和预览均返回 200，页面显示 v1 和独立测试项目名称 |
| K3Cloud 连接 | /k3cloud/connection-configs | 宿主 | 宿主点击刷新。 |
| K3Cloud 同步 | /k3cloud/document-syncs | 宿主 | 宿主点击刷新。 |
| OCR Provider | /ocr/provider-config | 宿主 | 草稿更改后刷新恢复，未外发识别。 |
| 身份证 OCR | /ocr/id-card-tasks | 宿主 | 宿主刷新，未向外部服务提交证件。 |
| 公告管理 | /notifications/host-announcements | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 我收到的公告 | /notifications/my-host-announcements | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 消息中心 | /notifications/inbox-messages | 宿主、租户 | 受控收件人接收、标为已读和归档。 宿主点击查询、重置筛选、刷新；租户点击查询、重置筛选、刷新。 |
| 通知模板 | /notifications/templates | 宿主、租户 | 宿主点击新建模板、添加参数。租户点击新建模板、添加参数。 |
| 渠道配置 | /notifications/provider-profiles | 宿主、租户 | 两种身份均提示未安装渠道，尚无可配置项。 |
| 场景绑定 | /notifications/bindings | 宿主、租户 | 宿主点击新建、添加目标。租户点击新建、添加目标。 |
| 投递运维 | /notifications/deliveries | 宿主、租户 | 宿主点击刷新汇总。租户点击刷新汇总。 |
| 通知场景目录 | /notifications/producer-scenes | 宿主、租户 | 宿主点击刷新、新建。租户点击刷新、新建。 |
| 发送配额 | /notifications/quotas | 宿主、租户 | 宿主点击刷新、新建。租户点击刷新、新建。 |
| 通知偏好 | /notifications/preferences | 宿主、租户 | 宿主点击刷新。租户点击刷新。 |
| 收件端点 | /notifications/recipient-endpoints | 宿主、租户 | 宿主点击刷新。租户点击刷新。 |
| 钉钉审批同步 | /notifications/dingtalk-approval-sync | 宿主、租户 | 核对未配置可选服务的说明。 |
| 微信小程序绑定 | /notifications/wechat-miniprogram-bindings | 宿主、租户 | 核对未配置可选服务的说明。 |
| 任务定义 | /jobs/host-definitions | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 任务计划 | /jobs/host-schedules | 宿主 | 宿主点击应用筛选、创建计划。 |
| 执行历史 | /jobs/host-executions | 宿主 | 宿主点击查询、重置。 三个宽度的查询和重置均为 200。 |
| 集群健康 | /jobs/host-health | 宿主 | 查看积压快照和已注册处理程序，此页只读。 |
| 个人日程 | /calendar/personal-schedules | 宿主、租户 | 创建、编辑、完成、取消删除和确认删除。 |
| 更新日志 | /platform/host-release-notes | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 我的更新 | /platform/my-release-notes | 宿主、租户 | 宿主点击刷新；租户点击刷新。 |
| 我的任务 | /platform/my-tasks | 租户 | 租户点击刷新。 |
| 授权备份 | /platform/backup-executor | 宿主 | 宿主点击刷新。 |
| 区域管理 | /regions/administrative-regions | 宿主 | 区域增改删、按钮中英文及无数据集提示。r18 非法版本未发请求，有效 JSON 预览 200 后取消。 宿主点击刷新。 |
| 数据库目录 | /code-generation/catalog | 宿主 | 宿主点击刷新。 |
| 代码生成模板 | /code-generation/templates | 宿主 | 宿主点击查询、重置、新建模板、切换标签 4 次。 |
| 代码生成预览 | /code-generation/previews | 宿主 | 工作区未启用时核对预览、下载和重查提示。 |
| 流水号规则 | /serial-numbers/rules | 宿主 | 自定义格式与输入，预览 200 并核对五位流水号。 |
| 数据审批 | /data-approvals/requests | 宿主 | 复现无启用场景仍提交 400。修复后有说明，按钮禁用，隐藏无效字段。 |
| 审批场景 | /data-approvals/scenarios | 宿主 | 切换两种场景，未选工作流版本不能启用保存。双库接口另测。 |
| 运行日志 | /observability/log-files | 宿主 | 宿主点击刷新。 |
| 服务器监控 | /observability/server-monitor | 宿主 | 宿主点击刷新。 |
| 缓存管理 | /observability/cache-policies | 宿主 | 宿主点击刷新、刷新本机快照。 |
| Elasticsearch 日志 | /observability/elasticsearch-health | 宿主 | 宿主点击刷新。 |
| MQTT 控制面 | /mqtt/control-plane | 宿主 | 宿主点击刷新。 |
| 消息运维 | /messaging/operations | 宿主 | 宿主点击刷新、切换标签 4 次。 |
| 国密密钥 | /cryptography/gm-keys | 宿主、租户 | 租户读取公钥状态与目录。 宿主点击刷新；租户点击刷新。 |
| 访问日志 | /auditing/access-logs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 认证事件日志 | /auditing/authentication-events | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 日志时间线 | /auditing/log-timeline | 宿主 | 空条件提示、完整诊断标识查询。 宿主点击查询、重置筛选。 |
| 操作日志 | /auditing/operation-logs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 异常日志 | /auditing/exception-logs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 出站调用审计 | /auditing/outbound-call-logs | 宿主 | 宿主点击查询、重置筛选、刷新。 |
| 我的待办 | /workflow/todos | 宿主、租户 | 转办后由普通成员同意或驳回。 |
| 待领取任务 | /workflow/claim-pools | 宿主、租户 | 宿主点击刷新。租户点击刷新。 |
| 我的抄送 | /workflow/cc | 宿主、租户 | 宿主点击重新读取。租户点击重新读取。 |
| 工作流定义 | /workflow/definitions | 宿主、租户 | 连续发布同图的不同标题并回查历史，归档。 r15 另以页面创建、改稿并核对标题，刷新版本，停启和归档读回。 |
| 工作流表单 | /workflow/forms | 宿主、租户 | 表单创建、改稿、发布、历史读回与归档。 r15 另以页面创建，打开设计器，刷新版本，停启和归档读回。 |
| 协作授权 | /workflow/collaboration-grants | 宿主、租户 | 宿主点击读取授权、提出授权。租户点击读取授权、提出授权。 |
| 工作日历 | /workflow/calendars | 宿主、租户 | 宿主点击刷新、新建日历。租户点击刷新、新建日历。 宿主校验非法键，创建、修改、发布版本 1，刷新读回，历史版本只读。 |
| 工作流实例 | /workflow/instances | 宿主、租户 | 按业务标识核对审批终态。 |
| 恢复任务 | /workflow/recovery-tasks | 宿主、租户 | 宿主点击重新读取。租户点击重新读取。 |
| 没有访问权限 | /403 | — | 测试租户→/403 |
| 页面没有找到 | /404 | — | 测试租户→/404 |
| 服务错误 | /500 | — | 测试租户→/500 |
| 未匹配路由 | /:pathMatch(.*)* | — | 测试租户→/404 |
