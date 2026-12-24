# AwAUI 框架侧剩余问题与能力缺口

> 基于 NuGet `AwAUI 0.3.16` / `AwAUI.Arc 0.3.7` / `AwAUI.Generators 0.3.16`（2026-12-25 检查）。

## 已解决

- **0.2.26 之前**：Win32 WebMessage `sourceOrigin` 规范化（#33）、原生 `CaptureSnapshotAsync`（#32）、
  environment 复用、HTTP 状态码/平台错误码、STA 诊断与 `FailureMessage`、`AwAUI.Generators`、
  `UIHost.ContentScale` 缩放等。
- **0.3.16 升级后已消除的旧缺口**：
  - G3：`AwAUI.WebView.Desktop 0.3.16` 已改为运行期选择后端，Peapod 改用 `.UseWebView()`，删除手写后端注册与平台条件包引用。
  - G4：Win32 WebView2 已应用 `WebViewCreationOptions.UserAgent`（#145，0.3.0 起）；2026-12-25 烟测页面 `navigator.userAgent`
    返回自定义 `PeapodTestUA/1.0`。
  - G6：WebKitGTK 6 快照回读改用 `GdkTexture`（#110，0.2.27 / 0.3.0 起）。
  - G7：自定义标题栏交互命中修复（#78）已包含在 0.3 稳定线。
  - F9：Linux WebView 释放时取消未决截图/求值并收尾（#153，0.3.6 起）。
  - F11：软件渲染稳定性修复（#123/#133/#141）已包含在 0.3.0+；Windows `--software` 启动与界面帧渲染烟测通过。
  - macOS WKWebView 导航后标题变更监听（#60，0.2.27 / 0.3.0 起）。
  - 0.3.0 组合根：`AwAppBuilder` 默认平台/GPU/系统字体/主题，统一识别 `--software` / `AWAUI_HOTRELOAD` / DevTools，
    `UseDevToolsPanel()` 负责内嵌/独立面板；`AwAUI.Desktop.App` 可单包引用桌面三平台后端。
- **0.3.7 性能主线**：CSS 级联、布局、文本/OpenType、协调器、光栅与 GPU RHI 大幅优化（详见 AwAUI CHANGELOG 0.3.7）。

## 仍待关注（0.3.16 稳定版）

| 编号 | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| G5 | WebView 没有视口/设备指标覆盖 API（无 CDP `Emulation.setDeviceMetricsOverride` 等价能力） | 每页 `resW` / `resH` 仍只保存配置，不驱动实际 CSS 视口；原生快照尺寸等于当前原生视图大小 | ⬜ 0.3.16 WebView 公开 API 仍无 |
| G9 | WebView 没有逐页网络条件模拟 API（离线 / 延迟 / 上下行带宽） | Go 版 Windows WebView2 的每页网络模拟在 .NET 版仍缺失 | ⬜ 0.3.16 仍无 |
| G10 | 没有应用内签名更新器 API | .NET 版仍无法像 Go + MyGo 版一样在应用内检查/下载/安装签名更新 | ⬜ 0.3.16 仍无 |
| G11 | `CaptureSnapshotAsync` 仅 PNG、仅当前原生视图尺寸；窗口最小化/隐藏时仍可能超时 | 配置分辨率截图仍需视口覆盖配合；屏幕抓取兜底仍依赖窗口可见 | ⬜ 0.3.16 能力未扩展 |
| — | Windows GPU 渲染的 ClearType 修复（#228）目前只在 CHANGELOG `[Unreleased]` 中 | `TextAntialiasing=Auto` 在 0.3.16 GPU 下仍是灰度；等后续 NuGet 发布 | ⬜ 未进 0.3.16 |
| — | GitHub CHANGELOG 已有 `0.3.17`（2026-12-24），但 NuGet 尚未发布（检查时下载 404） | 不能按 0.3.17 引用；当前最新稳定 NuGet 为 0.3.16 / Arc 0.3.7 | ⬜ 等发布 |
| — | Linux / macOS 0.3.16 真机路径 | 尚无本轮升级后的真机验证记录 | ⬜ 未复测 |

## 其他说明

- `AwAUI.Arc` 稳定版 `0.3.7` 依赖 `AwAUI 0.3.16` 基础层；0.3.16 与现有 Arc 组件 API 兼容，Peapod 无需手写胶水改动。
- 0.3 的 `Platform` 统一服务（`Platform.Preferences` / `Platform.Files` / `Platform.Dialogs` / `Platform.Paths`）已可用；
  Peapod 当前仍使用 `DesktopServices.Preferences`（0.3.16 仍保留且无警告），后续可按需迁移并利用 `AppPaths` 统一产物/偏好目录。
- 0.3 的 `Application.CreateMainView()` / `ConfigureMainWindow()` / `Run<TRoot>` 可进一步简化单窗口组合根；Peapod 仍保留自定义
  `PeapodApplication` 以便接管 MCP、截图服务与单实例生命周期。
