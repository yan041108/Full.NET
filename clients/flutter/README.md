# Full.NET Flutter Client

首个业务切片：**工作流待办审批**（登录 → 待办列表 → 同意/驳回）。

## 平台

- 目标平台：Android、iOS、Windows、macOS、Linux（不含 Web；H5 由 uni-app 负责）
- SDK：Flutter **3.44.0**（见 `.flutter-version`）

Windows 工程已入库，需要 Visual Studio 的“使用 C++ 的桌面开发”工作负载与 Windows SDK。其余目标按实际平台生成工程，不需要重新生成 Windows：

```powershell
flutter create --platforms=android,ios,macos,linux --org net.full --project-name fullnet_client .
```

## 配置

```powershell
flutter run --dart-define=FULLNET_API_BASE_URL=https://localhost:5001 --dart-define=FULLNET_LOCALE=zh-CN
flutter build windows --release --dart-define=FULLNET_API_BASE_URL=https://your-api.example
```

访问令牌只保存在内存中，不落本地存储。原生密码登录将配置 API 的 Origin 传给服务端做精确同源校验；Web 的 Origin 由浏览器负责。本地化由 ARB 在正式构建时生成到 `lib/l10n/generated`，手写入口仅保留机器码到译文的严格映射。

## 表单与附件

待办主表单与独立选票共用静态字段控件。可编辑字段按当前策略提交；隐藏、只读及终态字段不进入主表单 Patch。明细限 20 行、16 个标量列，必填单元参与表单校验，草稿递归复制；附件只使用本人当前可见的不透明引用和精确 Todo 上传/内容接口。身份变化或操作返回 401/403/404 时销毁旧投影、草稿及动作回执。

文件选择使用 Flutter 官方 `file_selector` 1.1.0。桌面端由本人选择保存位置，不自动打开文件；Android/iOS 当前只在应用内预览 PNG/JPEG，其他类型明确提示无法打开，仍可按字段约束上传或复用授权引用。没有持久附件缓存。macOS 原生文件对话框需按 [插件说明](https://pub.dev/packages/file_selector)配置用户选择文件的 entitlement；包内控件测试不代表系统对话框或真机验收。

## 验证

```powershell
cd clients/flutter
pnpm test
flutter pub get --enforce-lockfile
flutter analyze --no-pub lib/features/workflow/workflow_form_editor.dart
flutter test --no-pub --concurrency=1 test/workflow_form_files_test.dart test/workflow_form_files_page_test.dart test/workflow_attachment_test.dart test/native_login_http_test.dart
```

当前仓库 CI 尚未接入 Flutter 构建；`pnpm test` 运行 Node 契约测试，`flutter test` 需在安装 Flutter SDK 后执行。

2026-12-08 使用 Flutter 3.44.0 重新验证，表单编辑器静态分析无问题，表单、附件及原生登录 16 项定向测试通过，Windows x64 Release 构建通过。

Windows Release 已在真实 Linux 原生 API、Worker 和 SQL Server 环境完成 Workflow 定向验收，覆盖登录、待办审批、系统文件打开和保存，以及 Worker 续办。实际记录见 [Workflow 交接清单](../../docs/superpowers/plans/2026-10-28-workflow-cross-machine-handoff.md)。

2026-12-09 在隔离的 Ubuntu 容器和 X11 虚拟显示中，以 Flutter 3.44.0、仓库源码及原依赖锁文件构建 Linux x64 Release。表单编辑器静态分析和 16 项 Dart 定向测试通过。真实 Workflow 验收使用独立 SQL Server 与 .NET 11 JIT API、Worker 容器，复验 1 项通过、0 跳过，耗时 1 分 30 秒。

普通 Host 用户在 Flutter 中登录并打开实际待办，通过 GTK 保存原附件、打开并上传新附件、复用原附件，然后提交同意。保存的 PNG 与原件逐字节一致。审批进入已办，Worker 重启后完成源流程和三级目标流程，回传表单数据及附件字节，撤权后相应历史和反向附件按权限收回。

复验使用有界 Testcontainers 会话，并选择测试矩阵的 `workflowActivityIntegration/workflow-linux-desktop-client`。以 `http://localhost:25387` 构建客户端，将两份 Linux 兼容的 .NET JIT 发布分别放在 `FULLNET_WORKFLOW_NATIVE_ROOT` 下的 `managed-api/publish` 和 `managed-worker/publish`，并在该根的上一级提供记录源码和包文件 SHA-256 的 `flutter-linux-release.json`。设置 `FULLNET_WORKFLOW_FLUTTER_NATIVE=1` 和 `FULLNET_WORKFLOW_DESKTOP_RUNTIME_IMAGE`，使 Linux 桌面能通过上述地址访问控制器启动的 API。

控制器通过 `WORKFLOW_DESKTOP_READY` 给出当前夹具路径。在目标待办中填写 `title` 和 `rows`，夹具将两者分别回传至源流程的 `answer` 和 `returnedRows`。Android、iOS、macOS 的平台构建与运行待验收。

按修改范围追加模型与直接页面边界测试。临时编译输出通过仓库测试资源入口写入独立系统临时目录。
