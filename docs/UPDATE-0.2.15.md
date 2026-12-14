# AwAUI v0.2.15 同步与 Peapod 适配（2026-12-14）

## 1. 本轮做了什么

### 框架升级

- 将 `vendor/AwAUI` 从 `b516dc5`（`v0.2.5`）升级到上游 `v0.2.15`（`385b100`）。
  这次升级包含上游在 `v0.2.9`–`v0.2.15` 积累的性能、渲染、响应式和 AOT 裁剪改动，
  以及我们之前三个 WebView 修复分支的最终合入版本：
  - `#18` `a0edb33`：按 profile 复用 WebView2 environment / InPrivate 生命周期；
  - `#19` `530c61f`：可空 `HttpStatusCode` + 平台原生错误码 `PlatformErrorCode`；
  - `#20` `f142d80`：Win32 STA 启动诊断 + `WebViewController.FailureMessage`；
  - 以及 `v0.2.15` 的 NativeAOT 体积裁剪与渲染热路径优化。
- 保留并重新应用本地补丁 F1：Win32 `WebMessageReceived` 的 `sourceOrigin`
  仍需要用 `WebViewBridgeProtocol.NormalizeOrigin` 规范化（上游 `v0.2.15` 尚未包含此项）。
  补丁文件已按新版本重新生成：`docs/patches/awaui-win32-origin-normalize.patch`。

### 应用侧适配

| 位置 | 改动 |
| --- | --- |
| `WebViewPageHost.cs` | 导航完成回调改为 `int? HttpStatusCode` + `int? PlatformErrorCode`；失败日志打印 `http`/`platformError`；初始化失败状态同时输出 `FailureMessage` 详细原因 |
| `AppServices.cs` | 把 `PlatformErrorCode` 一并传入 `PeapodEngine.HandleNavigationCompleted` |
| `PeapodEngine.Sync.cs` | `HandleNavigationCompleted`/`HandleNavigationFailed` 接受可空状态与平台原生错误码；`InferFailure` 优先用原生错误码映射稳定标签（`NavErrors.NavErrorName`），缺失时再退回描述关键字/HTTP 状态兜底 |
| 单元测试 | 新增原生错误码映射、未知平台码回退、`null` HTTP 状态不伪造 200、HTTP 404 归类等用例（Core 共 147 项） |
| `Directory.Build.props` | 对齐 AwAUI 桌面示例的 GC 提交堆水线、`System.GC.ConserveMemory=7`，以及 `SizeOptimized=true` 时的可选子系统裁剪开关 |

### 效果

- **HTTP 404 不再被标成 `UNKNOWN`**：Win32 后端现在通过
  `ICoreWebView2NavigationCompletedEventArgs2::get_HttpStatusCode` 读取真实主文档状态；
  Peapod 诊断返回 `httpStatus: 404`，`navError` 为
  `HTTP_INVALID_SERVER_RESPONSE`（Code 8）。
- **共享存储可用**：`shareStorage=true` 两页共同一个 profile 目录时，environment 复用后两页均 `ready`。
- **初始化/导航失败可诊断**：STA/初始化错误会带具体原因；失败导航日志同时包含原生错误码与 HTTP 状态。

## 2. 真机运行后做的应用侧优化（2026-12-14）

| 优化 | 位置 | 效果 |
| --- | --- | --- |
| 合并引擎到 UI 的刷新通知 | `PeapodShell.cs` | 后台线程（导航/回放/录制）连续 `Changed` 时合并成一次 UI 刷新；UI 线程内直接刷新不再绕一次 Dispatcher.Post |
| 单次持锁快照状态与页面列表 | `PeapodEngine.cs`、`PeapodShell.cs`、`Stage.cs` | `SnapshotWithPages()` 一次取得 `AppState` 与 `PageRecord`，去掉界面刷新时重复加锁和二次取样 |
| 捕获脚本高频事件按帧合并 | `Scripts.cs` | `input`/`scroll` 按目标+类型合并到下一帧只发最新值，避免连续滚动/输入打满宿主队列与跟随页回放；离散事件先冲刷待发项以保持顺序 |
| 去掉导航等待中的泄漏读任务 | `PeapodEngine.Sync.cs` | `WaitNavSignalAsync` 改用带取消的 `WaitToReadAsync`，不再每 20ms 泄漏一个挂起的 `ReadAsync`；回放重试的退出延迟也改用可取消 `Task.Delay` |
| 固定启动/停止按钮 | `SetupPanel.cs` | 左侧长表单改为可滚动区域 + 底部固定操作栏，默认窗口高度下无需滚到底即可开始/停止任务 |
| 录制记录列表缓存 | `RecordingsBrowser.cs` | 仅首次打开和点击刷新时扫描磁盘/解析 session/summary JSON，不再每次父级重建都重读 |
| 共用边界防御 | `Stage.cs`、`PeapodShell.cs` | Stage 根加 `min-width:0;max-width:100%` 和 `overflow` 约束，避免窄窗口下内容撑出舞台 |
| 其他 | `McpServer.cs`、`Recording.cs` | MCP token 改用 `RandomNumberGenerator`；修正 `WriteSessionJson` 可空签名消除编译警告 |

运行期验证：Windows 11 + .NET SDK 11 + WebView2，GPU 路径下 idle / mobile 双页运行界面截图确认；
页内 `peapod_diagnostics` 返回正常，`peapod_send_operation` 点击回放正常；Core 单测 **147/147**，
`dotnet build src/Peapod.App` **0 warning / 0 error**。

## 3. 本轮验证

环境：Windows 11 x64 · .NET SDK 11.0.101 · Edge WebView2 Runtime。

| 验证项 | 结果 |
| --- | --- |
| `dotnet test tests/Peapod.Core.Tests --framework net11.0` | ✅ 147/147 |
| `dotnet build src/Peapod.App` | ✅ 0 warning / 0 error |
| MCP 双页启动（mobile，两个本地站点） | ✅ p1/p2 ready，标题/正文正确 |
| `peapod_diagnostics` | ✅ `httpStatus: 200`；导航 `/missing.html` 后 `httpStatus: 404` |
| 404 导航错误归类 | ✅ p1/p2 均为 `HTTP_INVALID_SERVER_RESPONSE`（Code 8），不再 `UNKNOWN` |
| `shareStorage: true` | ✅ 两页均 ready |
| `peapod_stop` | ✅ 回到 `idle` |
| `--software` 软件渲染 | ⚠️ 不再立即进程崩溃，但帧渲染抛 `NullReferenceException`（`RasterContext.Bands.cs:167`，F11 未修） |

## 4. 待办（应用到框架的顺序）

- **F1**：origin 规范化补丁仍建议提交给 AwAUI 上游。
- **F6**：Win32/Linux 的原生 `CaptureSnapshotAsync` 仍缺失（Peapod 继续使用 `PlatformCapture` 屏幕抓取兜底）。
- **F8**：AwAUI 仍无 UI 全局缩放 API，Peapod 的 100/125/150 界面缩放未实现。
- **F11**：软件渲染在完整界面上仍会在帧渲染期抛异常，GPU 路径正常。
- Linux / macOS 本轮未重新真机回归。
- 框架侧下一步候选：把 F1 origin 规范化合入上游；补 Win32/Linux 原生 `CaptureSnapshotAsync`（F6，应用可删掉屏幕抓取兜底）；软件渲染并行条带/GPU `FrameRecorder` 的偶发 NRE 需要框架侧先取证（F11 及运行期观察）；UI 全局缩放（F8）。
