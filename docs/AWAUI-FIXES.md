# AwAUI 框架侧剩余问题与能力缺口

> 基于 NuGet `AwAUI 0.3.29` / `AwAUI.Arc 0.3.11` / `AwAUI.Generators 0.3.29`（2026-12-29 检查）。
> 框架侧 5 项可改进项的通用分析见 [`FRAMEWORK-NEEDS.md`](FRAMEWORK-NEEDS.md)。

## 已解决

- **0.2.26 之前**：Win32 WebMessage `sourceOrigin` 规范化（#33）、原生 `CaptureSnapshotAsync`（#32）、
  environment 复用、HTTP 状态码/平台错误码、STA 诊断与 `FailureMessage`、`AwAUI.Generators`、`UIHost.ContentScale` 缩放等。
- **0.3.16 升级后已消除的旧缺口**：
  - G3：`AwAUI.WebView.Desktop 0.3.16` 已改为运行期选择后端，Peapod 改用 `.UseWebView()`，删除手写后端注册与平台条件包引用。
  - G4：Win32 WebView2 已应用 `WebViewCreationOptions.UserAgent`（#145，0.3.0 起）；页面 `navigator.userAgent` 返回自定义 UA。
  - G6：WebKitGTK 6 快照回读改用 `GdkTexture`（#110，0.2.27 / 0.3.0 起）。
  - G7：自定义标题栏交互命中修复（#78）已包含在 0.3 稳定线。
  - F9：Linux WebView 释放时取消未决截图/求值并收尾（#153，0.3.6 起）。
  - F11：软件渲染稳定性修复（#123/#133/#141）已包含在 0.3.0+；Windows `--software` 启动与界面帧渲染烟测通过。
  - macOS WKWebView 导航后标题变更监听（#60，0.2.27 / 0.3.0 起）。
  - 0.3.0 组合根：`AwAppBuilder` 默认平台/GPU/系统字体/主题，统一识别 `--software` / `AWAUI_HOTRELOAD` / DevTools，
    `UseDevToolsPanel()` 负责内嵌/独立面板；`AwAUI.Desktop.App` 可单包引用桌面三平台后端。
- **0.3.29 升级后已解决的旧缺口**：
  - Windows GPU ClearType（#228）已进入正式 NuGet；`TextAntialiasing=Auto` 在 D3D11 路径生效。
  - 0.3.17–0.3.29 的 Win32/D3D11/文本/无障碍修复（#289/#290/#296/#283/#205/#204 等）与 `AriaHidden`/`AriaDisabled` 已可用。
  - WebView 自定义协议多值头/请求体/流式响应/取消（#251，0.3.24）、运行时可用性预检 `CheckAvailability`（#269，0.3.26）与 PostWebMessage 零分配（#259）已可用。
  - 统一 `Platform` 服务可用：Peapod 已接入 `Platform.Get<IAppearancePreference>()` 与 `Platform.Preferences`（旧 API 保留兜底）。
  - Arc 0.3.11 引入 `CopyButton`/`StatusDot`/`Sidebar` 增强、主题化滚动条、`VirtualizingList` 与全库性能优化；Peapod 已接入 `CopyButton`。

## 仍待关注（0.3.29 / Arc 0.3.11 稳定版）

| 编号 | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| G5 | WebView 没有视口/设备指标覆盖 API（无 CDP `Emulation.setDeviceMetricsOverride` 等价能力） | 每页 `resW` / `resH` 仍只保存配置，不驱动实际 CSS 视口；原生快照尺寸等于当前原生视图大小 | ⬜ 0.3.29 WebView 公开 API 仍无 |
| G9 | WebView 没有逐页网络条件模拟 API（离线 / 延迟 / 上下行带宽） | Go 版 Windows WebView2 的每页网络模拟在 .NET 版仍缺失 | ⬜ 0.3.29 仍无 |
| G10 | 没有应用内签名更新器 API | .NET 版仍无法像 Go + MyGo 版一样在应用内检查/下载/安装签名更新；当前设置页仅提供打开发布页 | ⬜ 0.3.29 仍无 |
| G11 | `CaptureSnapshotAsync` 仅 PNG/位图、仅当前原生视图尺寸；窗口最小化/隐藏时仍可能超时 | 配置分辨率截图仍需视口覆盖配合；屏幕抓取兜底仍依赖窗口可见 | ⬜ 0.3.29 能力未扩展 |
| — | 窗口级命令/快捷键与整页覆盖层焦点/inert 原语 | Peapod 已在应用层通过 `PreviewKeyDown`、`inert`、`aria-hidden`、`pointer-events` 自行实现 | ⬜ 建议框架化，见 `FRAMEWORK-NEEDS.md` 第 5 项 |
| — | Linux / macOS 0.3.29 真机路径 | 尚无本轮升级后的真机验证记录 | ⬜ 未复测 |

## 其他说明

- `AwAUI.Arc` 稳定版 `0.3.11` 与 `AwAUI 0.3.29` 组合可用；Peapod 已通过 Build（0 warning / 0 error）与 231 项 Core 单测。
- 0.3 的 `Application.CreateMainView()` / `ConfigureMainWindow()` / `Run<TRoot>` 可进一步简化单窗口组合根；Peapod 仍保留自定义
  `PeapodApplication` 以便接管 MCP、截图服务与单实例生命周期。
- 跨平台 `Platform.AutoStart`、`Window.Icon`、`ExcludeFromCapture` 等能力已可用，按需接入（当前 Peapod 未使用开机自启/防录屏/窗口图标）。
