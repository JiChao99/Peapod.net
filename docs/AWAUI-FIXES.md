# AwAUI 框架侧剩余问题与能力缺口

> 基于 NuGet `AwAUI 0.2.18` / `AwAUI.Arc 0.1.9`。

## 已解决（NuGet 0.2.16 及之后）

- Win32 WebMessage `sourceOrigin` 规范化（#33）：已随 AwAUI 0.2.16 发布，Peapod 不再需要本地补丁。
- Win32/Linux 原生 `CaptureSnapshotAsync`（#32）：已随 AwAUI 0.2.16 发布，可在后续版本替换屏幕抓取兜底。
- environment 复用、HTTP 状态码/平台错误码、STA 诊断与 `FailureMessage` 已在 0.2.11 解决。

## 仍待关注

| 编号 | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| F7 | `Component.PropsEqual` 默认恒真且无诊断 | 手写组件忘记 override 时静默不刷新 | ⬜；当前 Peapod 显式手写 `PropsEqual` / `AdoptProps` |
| F8 | 无 UI 全局缩放 API | 无法实现 100/125/150 界面缩放 | ⬜ |
| F9 | Linux 多 WebView 反复 start/stop 偶发 native 崩溃 | 长跑稳定性 | ⬜ 未定位 |
| F11 | 软件渲染（`--software`）在完整界面抛 NRE | fallback 路径不可用 | ⬜ 未修 |
| G1 | `AwAUI.Generators` 未发布为 NuGet 包 | 纯 C# partial 组件无自动 Props 胶水 | ⬜；Peapod 已改用手写胶水 |
| G2 | `AwAUI.Markup` NuGet 只含 `.awaui` 编译器 | 需从源码构建才能获得 C# 组件/响应式生成器 | ⬜ 建议上游补齐 |
| G3 | `AwAUI.WebView.Desktop` NuGet 0.2.18 只包含 Linux 后端 | Windows/macOS 上 `UseWebView()` 选到 `LinuxWebViewBackend` 并报 LibraryLoadFailed | ⬜ 上游修包；Peapod 改为引用平台 WebView 包并显式注册后端 |

## 其他说明

- `AwAUI.Arc` 标准 NuGet 使用 `AwAUI.Arc` / `AwAUI.Arc.Core` / `AwAUI.Arc.Themes.Corners` / `AwAUI.Arc.Fonts` 等包名，当前 Peapod 使用 `0.1.9`。
- 软件渲染、Linux teardown 与全局缩放仍建议在后续框架版本处理。
