# 缺陷清单（2026-11-08 实测）

环境：`https://192.168.31.229/`（发布标识 `20261107-2`，JIT 模式，内网 HTTPS）
身份：Host 超级管理员 `fullnet-admin`
证据：`test/screenshots/` 下同名截图，截图索引见 `test/screenshots/INDEX.md`

| 编号 | 级别 | 标题 | 证据截图 |
| --- | --- | --- | --- |
| BUG-01 | 高 | 工作台核心指标失真：今日请求恒为 0、运行态势无数据、系统脉搏硬编码 | `01-*`（工作台）、`129-access-logs` |
| BUG-02 | 高 | 访问日志采集链路无数据（访问日志 0 条，操作日志 61 条） | `129-access-logs`、`130-operation-logs` |
| BUG-03 | 中 | 限流 429 响应体为英文 "Too many requests."，未本地化 | 控制台记录（见正文） |
| BUG-04 | 中 | 多页面 `document.title` 错误：显示“状态页”或残留上一页标题 | `37-tenant-branding`、`52-tenant-onboarding`、`56/57/58-payments-*`、`95-ai-models`、`104-ai-agent-tools`、`107-goview`、`108/109-ocr-*`、`116/117-k3-*` |
| BUG-05 | 中 | 退役用户仍展示“启用”按钮，点击后无任何提示（静默失败） | 会话记录（`test-user-01`） |
| BUG-06 | 中 | 数据字典类型列表无编辑/删除入口，创建后无法维护 | `34-config-entries` 相邻页（字典页） |
| BUG-07 | 中 | 公告无删除入口，仅能撤回，测试/误发公告无法清理 | `60-my-announcements`、公告页 |
| BUG-08 | 中 | OIDC 三页（客户端/授权授予/签名密钥）接口 404，页面仅显示 `http.unexpected_response` | `21-oidc-clients`、`24-oidc-authz`、`26-oidc-keys` |
| BUG-09 | 低 | 文件列表首行渲染为“文件名 + GUID”且无操作按钮 | `01`（文件管理截图见 upload 相关） |
| BUG-10 | 低 | 文本文件“下载”在浏览器内联打开而非另存 | 下载验证记录 |
| BUG-11 | 低 | 登录失败提示笼统（`client.login_failed 登录请求未完成`），无法区分网络/限流/CSRF/会话被顶替 | 登录页 |
| BUG-12 | 低 | Web TLS 证书缺少可用 CRL 分发点，严格校验客户端握手失败 | curl `CRYPT_E_NO_REVOCATION_CHECK` |
| BUG-13 | 低 | 响应头缺 HSTS；CSP 仅有 `frame-src/object-src/base-uri`，无 `default-src` | curl 响应头 |
| BUG-14 | 中 | 生产环境暴露 `/openapi/v1.json`（200）与“API 文档”入口 | curl 结果 |
| BUG-15 | 低 | 表单必填校验失败时部分字段无错误文案，仅字段变红（菜单路由路径为例） | `08-menus-create-result` |
| BUG-16 | 中 | 通知模板创建失败仅提示"通知模板草稿或内容无效"，不指明具体字段 | `150/151/152-notif-template-*` |

## 详细说明

### BUG-01 工作台指标失真（高）
- 现象：`系统脉搏` 健康指数恒为 `98.6`、API 可用性 99%、缓存命中率 94%、任务准点率 97%；`今日请求` 恒为 0；`运行态势（最近 12 小时）` 恒空。测试期间产生约 1500 次请求，"今日请求"仍为 0。
- 证据：`ui/admin/src/views/OverviewView.vue` L316-L330 硬编码四组指标；`todayRequestCount`、`accessTrafficTrend.buckets` 返回空。
- 影响：仪表盘呈现虚假健康度，运维误判；与"实时运行中"文案冲突。
- 建议：接入真实健康/缓存/任务指标；修复访问流量聚合作业。

### BUG-02 访问日志无数据（高）
- 现象：`/auditing/access-logs` 显示"共 0 条事件"，同期 `/auditing/operation-logs` 有 61 条。
- 影响：缺少访问审计基线，安全问题无法回溯；同时导致 BUG-01 的"今日请求/运行态势"永远为空。
- 建议：排查 AccessLog 写入管道（中间件/落库/清理作业）与索引。

### BUG-03 429 未本地化（中）
- 现象：批量导航触发 `hosting.rate_limit.exceeded`，ProblemDetails `title="Too many requests."`；同时 SignalR 协商被拒、实时通道断开并重连。
- 证据：浏览器控制台多条 429 记录（`00-438f1da4...`、`00-f2112f...`）。
- 建议：补中文 title 与 `Retry-After`；对 `/hubs/*` 协商豁免或单独提高阈值；前端对 429 退避。

### BUG-04 页面标题错误（中）
- 现象：`/settings/tenant-branding`、`/tenant-onboarding`、`/payments/*`、`/ai/model-configs`、`/ai/chat`、`/ai/agent-tools`、`/ai/mcp-remote-connections`、`/goview/projects`、`/ocr/*`、`/k3cloud/*` 标签标题为"状态页"；切到 `/tenants` 时残留"数据字典"。
- 影响：多标签浏览与历史记录不可辨识；也说明这些路由 meta 复用了 StatusView 元数据。
- 建议：路由守卫统一 `document.title`，补齐缺失 meta。

### BUG-05 退役用户可点"启用"且无反馈（中）
- 复现：用户管理 → 退役 `test-user-01` → 行状态"已禁用"仍提供"启用" → 确认后无成功/失败提示，状态不变，登录仍 401。
- 影响：与"退役后不可再启用"语义冲突，用户无法判断操作结果。
- 建议：退役用户隐藏启用入口并标记"已退役"；或服务端返回明确错误码并提示。

### BUG-06 字典类型不可编辑/删除（中）
- 现象：字典类型列表无操作列按钮，点击行仅展开"字典项"面板；新增后无法改名或清理。

### BUG-07 公告不可删除（中）
- 现象：已发布公告仅"撤回"；撤回后仍无删除入口，测试公告长期滞留。

### BUG-08 OIDC 三页 404（中）
- 现象：`/identity/oidc-clients`、`/identity/oidc-authorizations`、`/identity/oidc-signing-keys` 顶部显示 `http.unexpected_response Not Found`，页面无数据。
- 判断：当前部署为本地密码模式，OIDC 中心端点未启用，但菜单仍下发。
- 建议：按部署模式隐藏菜单，或页面展示"未启用"说明而非 404 错误。

### BUG-09 文件列表异常行（低）
- 现象：`/files/host-files` 首行为 `test-upload-20261108.txt <guid>`，无操作按钮，与真实文件行重复。

### BUG-10 下载内联展示（低）
- 现象：点击"下载"后当前标签直接渲染文本内容（内容与上传一致，38 字节），未触发另存。
- 建议：返回 `Content-Disposition: attachment` 或前端 `download` 属性。

### BUG-11 登录失败提示笼统（低）
- 现象：并发/会话被顶替时登录页仅显示"登录请求未完成"，无状态码与 traceId；实测 POST `/api/v1/auth/login`、`/me`、`/navigation` 均 200，异常发生在前端后续流程。
- 建议：区分网络错误、429、会话冲突，并展示 `code` 与 `traceId`。

### BUG-12 Web 证书缺 CRL（低）
- 现象：Windows schannel 严格校验握手失败 `CRYPT_E_NO_REVOCATION_CHECK`；MySQL 侧已配 CRL（`fullnet-mysql-crl.timer`），Web 侧未见。

### BUG-13 安全响应头不完整（低）
- 现状：仅 `X-Content-Type-Options`、`Referrer-Policy`、`CSP: frame-src 'self'; object-src 'none'; base-uri 'self'`；无 `Strict-Transport-Security`，CSP 无 `default-src/script-src`。前端已有 `VITE_STRICT_CSP` 但生产未启用。

### BUG-14 生产暴露 OpenAPI（中）
- 现象：`/openapi/v1.json` 200，工作台提供"API 文档"入口。
- 建议：按角色/内网白名单限制或仅非生产开放。

### BUG-15 必填校验无文案（低）
- 现象：新增菜单（目录类型）未填"路由路径"时仅字段变红 + 顶部 `validation.failed`，无字段级中文提示。

### BUG-16 通知模板校验错误不可定位（中）
- 现象：`/notifications/templates` 填写模板键、主题、正文后点击"创建草稿"，仅返回 `notifications.template_validation_failed 通知模板草稿或内容无效`，未说明是哪个字段（渠道/内容类别/参数定义）。
- 影响：管理员无法完成模板创建；测试中三次尝试均失败。
- 建议：返回字段级错误；或前端在提交前做同构校验并提示缺失项。

### BUG-03 补充证据
- 在正常业务操作（`/document/host-items` 创建文档）中同样触发 429，页面提示英文 `Too many requests.`（截图 `155-document-created`），说明该限流阈值在密集后台操作下偏紧，且提示不友好。
