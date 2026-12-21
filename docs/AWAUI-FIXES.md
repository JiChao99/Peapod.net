# AwAUI 框架侧剩余问题与能力缺口

> 基于 NuGet `AwAUI 0.2.26` / `AwAUI.Arc 0.1.17` / `AwAUI.Generators 0.2.26`（2026-12-21）。

## 已解决（NuGet 0.2.16–0.2.26）

- Win32 WebMessage `sourceOrigin` 规范化（#33）：0.2.16 发布，Peapod 不再需要本地补丁。
- 原生 `CaptureSnapshotAsync`（#32）：0.2.16 起 Win32 / Linux 提供，0.2.26 三个桌面后端（含 macOS WKWebView）均声明 `WebViewCapabilities.SnapshotCapture`；Peapod 已接入为首选截图路径。
- environment 复用、HTTP 状态码/平台错误码、STA 诊断与 `FailureMessage`：0.2.11 已解决。
- F7（`Component.PropsEqual` 默认恒真且无诊断）：0.2.22 起官方发布 `AwAUI.Generators`，为 partial 组件自动生成 `PropsEqual` / `AdoptProps`，并提供 AW1001 / AW1004 / AW1006 / AW1007 / AW1009 诊断；Peapod 已启用，除 `PeapodShell` 保留自定义 `AdoptProps` 维护引擎订阅外，其余手写胶水已删除。
- F8（无 UI 全局缩放 API）：0.2.20 起 `UIHost.ContentScale` / `SetContentScale` / `SetRootFontScale` 可用，并修复缩放后的指针坐标与滚轮增量；Peapod 已实现 100/125/150 界面缩放。
- G1 / G2（生成器未发布为 NuGet）：`AwAUI.Generators` 0.2.22+ 已作为独立分析器包分发 C# 组件胶水与 `[State]` / `[Computed]` / `[Motion]` 生成器。

## 仍待关注（0.2.26 稳定版）

| 编号 | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| F9 | Linux 多 WebView 反复 start/stop 偶发 native 崩溃 | 长跑稳定性 | ⬜ 未定位；0.2.26 未复测 |
| F11 | 软件渲染（`--software`）在完整界面抛 NRE | fallback 路径不可用 | ⬜ 0.2.26 未声明修复；0.3 preview 有渲染稳定性修复（#123/#133/#141）但未验证 |
| G3 | `AwAUI.WebView.Desktop` 0.2.26 仍只依赖 `AwAUI.WebView.Linux` + `AwAUI.Linux.Gtk` | Windows/macOS 上 `UseWebView()` 会选到 Linux 后端 | ⬜ 上游在 0.3.0-preview.1 改为运行时选择后端；Peapod 继续引用平台 WebView 包并显式注册后端 |
| G4 | Win32 WebView2 忽略 `WebViewCreationOptions.UserAgent` | Peapod 的 UA 预设在 Windows 上不会改变实际 WebView2 请求头 | ⬜ 0.2.26 Win32 后端无 `UserAgent` 处理（Linux / macOS 已支持）；0.3.0-preview.2（#145）才修复。升级预览版前需在文档中标注 |
| G5 | WebView 没有视口/设备指标覆盖 API（无 CDP `Emulation.setDeviceMetricsOverride` 等价能力） | 每页配置的分辨率（`resW` / `resH`）无法驱动实际 CSS 视口；原生快照只按当前原生视图尺寸输出 | ⬜ 建议上游提供 viewport 覆盖或 CDP 入口；Peapod 目前只保存配置字段 |
| G6 | WebKitGTK 6 快照回读在 0.2.26 仍走旧 API | WebKitGTK 6 环境下原生快照可能失败，退回 X11 屏幕抓取（Wayland 不可用） | ⬜ 0.2.27 / 0.3 preview 改用 `GdkTexture`（#110），但 0.2.27 未发布 NuGet |
| G7 | 自定义标题栏交互命中修复（#78）不在 0.2.26 | Arc `TitleBar` + 自绘拖拽区在部分命中场景可能有冲突 | ⬜ 仅 0.2.27 / 0.3 preview；Peapod 继续使用自身的指针命中过滤 |
| G8 | `v0.2.27` tag 未发布到 NuGet | 0.2.27 的 #78 / #109 / #110 / #60 / #61 / #62 等修复在稳定 NuGet 不可用 | ⬜ 最新稳定 NuGet 为 0.2.26；0.3.0-preview.1/.2 可用但带 `[Obsolete]` 迁移与预览风险 |

## 其他说明

- `AwAUI.Arc` 稳定版 `0.1.17` 依赖 `AwAUI 0.2.26`；`AwAUI.Arc 0.3.0-preview.x` 对应 0.3 预览线，未采用。
- `AwAUI.Localization` / `AwAUI.Extensions.Hosting` / `AwAUI.Router` / `AwAUI.Mvvm` / `AwAUI.Media` 已随 0.2.18+ 发布，但 Peapod 暂未采用：Core 已有独立且带单测的 `I18n`，应用组合根是手写 `AppServices`，单窗口场景不需要路由；这些属于可选能力而非缺口。
- 0.3.0-preview 的主要迁移点：`AwAppBuilder.UsePlatformDetect()` / `UseDefaultTextEngine()` 删除调用、`Run(Node)` 改 `Run<TRoot>`、`Window.StorageProvider` / `Launcher` 改 `Platform.*`、`AwAUI_HOTRELOAD` 改 `AWAUI_HOTRELOAD`，以及 Diagnostics 在非 Debug 默认关闭。
