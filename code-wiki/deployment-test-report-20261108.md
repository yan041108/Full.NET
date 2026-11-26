# 部署系统验收测试报告（2026-11-08）

测试对象：内网生产形状部署 `https://192.168.31.229/`（Ubuntu 24.04 + K3s 两节点，发布标识 `20261107-2`，JIT 模式）。
测试身份：Host 超级管理员 `fullnet-admin`。
测试方式：真实浏览器（Chromium 157，桌面 1440×900 / 移动 390×844）+ 未认证接口探测（curl/schannel）。所有写操作使用 `test-` 前缀数据，未修改管理员账号、签名密钥、租户强制开关等高危配置。

## 1. 结论摘要

| 项目 | 结果 |
| --- | --- |
| 路由冒烟（约 105 个后台页面） | 全部加载，无 404/空白页（组织架构 5 页除外，见 B12） |
| 认证/会话/CSRF/租户隔离边界 | 通过 |
| 用户、角色、文件、公告、序列号、字典、租户 写操作 | 通过 |
| 健康检查 `/health/{live,ready,startup}` | 三端点均 Healthy |
| 缺陷总数 | 12 项：1 高、5 中、5 低、1 待确认 |
| 遗留测试数据 | 5 项未能清理（见第 6 节） |

未执行：压力/容量测试、迁移重放、MySQL/Redis 直接操作、无线网络与公网入口测试。`Capacity-not-verified` 结论不变。

## 2. 通过项明细

**接入与安全边界**
- `http://` → `https://` 308 跳转；TLS 证书 `CN=FullNET-web` 由 `CN=FullNET-Internal-CA` 签发，IP SAN 校验通过，有效期至 2029-02-09。
- 未认证访问 `/api/v1/identity/users` → 401 `application/problem+json`，含 `code=identity.session_not_active` 与 `traceId`。
- 不存在的路由 → 404 标准 ProblemDetails；`../` 路径穿越 → 404；未知健康端点 → 404。
- 登录接口缺失 `Origin` → 403 `identity.origin_not_allowed`；刷新接口缺 CSRF → 403。
- 认证 Cookie 为 `__Host-fullnet-refresh`（Secure/HttpOnly/无 Domain）与 `fullnet-csrf`；Access Token 不落 localStorage。
- 禁用账号登录 → 401 `identity.invalid_credentials`（不泄露账号状态）；启用后 200；退役后 401。
- 重置密码后新密码 200、旧密码 401；强制改密标记由服务端下发。

**业务功能（真实提交）**
- 用户：新增（`test-user-01`）→ 编辑显示名 → 禁用 → 启用 → 重置密码 → 退役，状态与提示均正确。
- 角色：创建 `test-role-01` → 权限树勾选保存（列表权限计数 68 持久化）→ 删除，均返回正确提示。
- 文件：上传 38 字节 txt 至 S3（`未分类`），下载后内容逐字节一致。
- 公告：创建草稿 → 发布 → 撤回，时间与状态正确流转。
- 流水号：创建 `test-sn-20261108`（Pattern `INV-{utc:yyyy}{utc:MM}{utc:dd}-{tenant}-{sequence:5}`），预览输出 `INV-20261107-acme-00042`，重置桶 `20261107` 正确。
- 数据字典：创建 `test_dict_20261108`，必填与数字校验生效。
- 租户：开通 `test-tenant-20261108 / 测试租户A`，列表状态"有效"，工作台"活跃租户"由 0 变 1。
- SignalR：登录后 WebSocket 连接成功（`wss://.../hubs/notifications`）。

## 3. 缺陷清单

### B1（高）工作台核心指标失真
- 现象：`系统脉搏` 健康指数恒为 `98.6`，API 可用性 99%、缓存命中率 94%、任务准点率 97% 为固定值；`今日请求` 恒为 0；`运行态势（最近 12 小时）` 恒显示"暂无可视化数据"。本次测试实际产生约 1000 次请求，"今日请求"仍为 0。
- 证据：`ui/admin/src/views/OverviewView.vue` L316-L330 硬编码；`今日请求/运行态势` 取 `summary.todayRequestCount`、`accessTrafficTrend.buckets`，接口返回空。
- 影响：仪表盘对外呈现虚假健康状态，运维会误判；与"实时运行中"文案冲突。
- 建议：移除硬编码，接真实健康/缓存/任务指标；排查 access 流量聚合链路（统计作业或聚合表未运行）。

### B2（中）路由切换后 document.title 不更新或错误
- 现象：访问 `#/tenants` 时标签标题仍为"数据字典"；`/settings/tenant-branding`、`/tenant-onboarding`、`/payments/*`、`/ai/model-configs`、`/ai/chat`、`/ai/agent-tools`、`/ai/mcp-remote-connections`、`/goview/projects`、`/ocr/*`、`/k3cloud/*` 标题为"状态页"（其中 AI 模型配置、支付等页面内容为真实业务页）。
- 影响：多标签浏览与浏览器历史无法辨识页面；亦说明这些路由 meta title 配置缺失或复用 StatusView 元数据。
- 建议：统一在路由守卫后设置 `document.title`，补齐缺失 title。

### B3（中）限流触发时的响应与副作用
- 现象：批量翻页（约 100 页、1 分钟内超 1200 次请求）后返回 429 `hosting.rate_limit.exceeded`，ProblemDetails `title` 为英文 "Too many requests."；同时 SignalR 协商失败、实时通道中断并触发多次重连。
- 证据：浏览器控制台 429 记录；`appsettings.json` `RateLimiting.GlobalApiPermitLimitPerMinute=1200`。
- 影响：违反"服务端生成文本必须本地化"约定；实时通知在后台高峰期静默丢失。
- 建议：补充中文 title 与 `Retry-After`；对 `/hubs/*` 协商单独放宽或豁免限流；前端对 429 做退避并在 UI 提示。

### B4（中）退役用户仍可点"启用"，点击后无任何反馈
- 现象：退役后用户仍出现在列表（状态"已禁用"）并展示"启用"按钮；点击并确认后无成功/失败提示，状态不变，登录仍 401。
- 影响：与"退役后不可再启用"语义冲突，用户无法判断操作是否生效。
- 建议：退役用户隐藏启用入口并显示"已退役"状态；或在服务端返回明确错误码并由前端提示。

### B5（中）数据字典类型无法编辑/删除
- 现象：字典类型列表无编辑/删除操作，点击行只展开"字典项"面板，新增后无法维护或清理。
- 建议：补充编辑/删除（含被引用时的约束提示）。

### B6（中）公告无删除入口
- 现象：已发布公告仅有"撤回"，撤回后仍无删除动作，测试公告无法清理。
- 建议：为草稿/已撤回公告提供删除，或提供归档入口。

### B7（低）文件列表首行渲染异常
- 现象：`/files/host-files` 表格首行显示为 `test-upload-20261108.txt 01a1b850-4c6d-7d29-...`（文件名 + GUID）且无任何操作按钮，与下方真实文件行重复。
- 建议：核对树表虚拟目录行的字段映射。

### B8（低）文本文件"下载"为内联打开
- 现象：点击下载后当前标签直接渲染文件内容（内容正确），未触发另存为；无头环境下未落盘。
- 建议：内容接口返回 `Content-Disposition: attachment` 或前端使用 `download` 属性。

### B9（低）Web TLS 证书缺少可用 CRL 分发点
- 现象：`curl`（Windows schannel）握手报 `CRYPT_E_NO_REVOCATION_CHECK`，必须 `--ssl-no-revoke`。MySQL 侧已配置 CRL（`fullnet-mysql-crl.timer`），Web 证书未见。
- 影响：开启吊销检查的严格客户端无法连接；不满足与 MySQL 同等级的身份校验标准。
- 建议：Web 证书补充 CRL DP 并由 NGINX 发布，或用同一 CRL 复用链路。

### B10（低）响应头缺少 HSTS，CSP 偏弱
- 现象：`/` 响应仅含 `X-Content-Type-Options`、`Referrer-Policy`、`Content-Security-Policy: frame-src 'self'; object-src 'none'; base-uri 'self'`，无 `Strict-Transport-Security`，CSP 无 `default-src/script-src/style-src`。前端已有 `VITE_STRICT_CSP` 严格模式但生产未启用。
- 建议：生产启用严格 CSP 与 HSTS（含 preload 评估）。

### B11（中）生产环境暴露 OpenAPI 文档
- 现象：`/openapi/v1.json` 返回 200，工作台"API 文档"入口可用。
- 建议：生产按角色或内网白名单限制，或仅在非生产开放。

### B12（待确认）组织架构模块不可访问
- 现象：`/organization/units` 等 5 个路由存在于前端，但不在服务端下发的导航中，直接访问显示"没有访问权限"。
- 可能原因：这些页面需要租户上下文，或导航未随管理员角色下发。
- 建议：确认是否需要租户上下文；若应开放，补齐导航与权限种子。

### 观察项（不计入缺陷）
- SignalR 的 `access_token` 通过查询串传递，属标准做法，但会被 NGINX access log 记录；建议确认日志脱敏策略。
- 行内图标按钮仅有 `title` 无 `aria-label`，可访问名称依赖浏览器回退。
- 登录接口对无 `Origin` 请求返回 403，脚本化调用需显式携带 Origin（测试脚本已适配）。

## 4. 冒烟覆盖清单（全部 OK）

身份与权限（14）、平台/设置/区域（6）、租户/数据审批/支付/文件/通知（20）、工作流/文档/序列号/报表/打印/日程（23）、AI（12）、集成与运维（11）、任务/加密/可观测性（9）、审计与通知治理（11）。除 B12 外无 403、无白屏、无组件崩溃。

## 5. 未覆盖范围

- 压力、并发、长稳测试；异地备份与恢复演练（沿用部署文档既有结论）。
- 支付、OCR、K3Cloud、MQTT、AI 对话等依赖外部凭据的写链路（未配置外部账号）。
- 邮件/短信/钉钉/微信等外发通知的真实投递。
- 工作流定义发布、表单设计器等复杂编辑链路（仅验证页面加载）。
- 无头浏览器下载落盘（B8）。

## 6. 遗留测试数据（需人工清理）

| 数据 | 位置 | 状态 |
| --- | --- | --- |
| `test-user-01` | 用户管理 | 已退役（不可再启用），仍显示为"已禁用" |
| `test-role-01` | 角色管理 | 已删除 |
| `test_dict_20261108` | 数据字典 | 无法删除（B5） |
| `test-sn-20261108` | 流水号规则 | 无删除入口 |
| `test-tenant-20261108 / 测试租户A / test-tenant.local` | 租户管理 | 无删除入口，注意其域名配置影响 |
| `测试公告-20261108` | 公告管理 | 已撤回，无法删除（B6） |
| `test-upload-20261108.txt` | 文件管理 | 删除操作无确认/无响应，仍在列表中 |

建议在数据库侧按 `test-` 前缀人工清理上述租户、字典、流水号与文件，避免污染生产形状环境。

## 7. 环境信息

- 客户端：Windows 10，Chromium 157.0.8103.38（agent-browser），Node 18+。
- 服务端：`20261107-2`，API/Worker 各 2 副本，MySQL 8.4 + Redis 8.6 + SeaweedFS S3。
- 测试窗口：2026-11-07 23:08 — 23:30 UTC。
- 截图证据：`C:/Users/dai27/Downloads/fullnet-test/`（desktop-dashboard、mobile-dashboard、upload-dialog、user-more-menu 等）。
