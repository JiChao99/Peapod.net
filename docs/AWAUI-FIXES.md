# AwAUI 框架侧剩余问题与能力缺口

> 基于 AwAUI `v0.2.15`（`385b100`）。已合入上游的历史问题（environment 复用、HTTP 状态码/平台错误码、
> STA 诊断、FailureMessage）不再展开；这里只记录当前仍需关注的条目。

## 状态总览

| 编号 | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| F1 | Win32 `WebMessageReceived` 的 `sourceOrigin` 是完整 URL | 真人操作会被宿主 origin 校验丢弃 | ✅ 本地补丁保留，**待上游合入** |
| F6 | Win32/Linux `CaptureSnapshotAsync` 未实现 | 应用截图只能走屏幕抓取，离屏/遮挡页不可靠 | ⬜ 未实现 |
| F7 | `Component.PropsEqual` 默认恒真且无诊断 | 手写组件忘记 override 时静默不刷新 | ⬜ 未解决 |
| F8 | 无 UI 全局缩放 API | 无法实现 100/125/150 界面缩放 | ⬜ 未实现 |
| F9 | Linux 多 WebView 反复 start/stop 偶发 native 崩溃 | 长跑稳定性 | ⬜ 未定位 |
| F10 | 只能源码 ProjectReference 引入 | 仓库体积大、首次构建慢 | ⚪ 上游已发 NuGet，但当前仍用源码锁定 |
| F11 | 软件渲染（`--software`）在完整界面抛 NRE | fallback 路径不可用 | ⬜ 未修 |
| F12 | 渲染期偶发 NRE（GPU `FrameRecorder` / 软件条带） | 运行稳定性 | ⚠️ 观察到偶发，需框架侧取证 |

## F1. Win32 消息来源规范化（本地补丁）

- **现象**：`IWebViewEvents.OnWebMessageReceived(message, sourceOrigin)` 契约第二参是 origin，
  但 WebView2 的 `WebMessageArgs.Source` 是完整文档 URL。宿主按 origin 比较会把真实点击判为跨源。
- **现状**：`docs/patches/awaui-win32-origin-normalize.patch` 已在 vendor 中应用；
  AwAUI `v0.2.15` 尚未包含，建议提交上游。

## F6. Win32/Linux 缺少原生快照

- `WebViewCapabilities.SnapshotCapture` 已在 macOS / Android / iOS / Headless 声明，
  Win32 与 Linux 尚未实现。
- Peapod 的 `PlatformCapture.cs` 继续使用屏幕抓取兜底；框架补齐后可以删除该兜底并支持离屏截图。

## F7. `Component.PropsEqual` 默认行为

- 默认为 `true`，手写 `Component` 未 override 时父组件传新 Props 不会重建。
- Peapod 当前依赖 `AwAUI.Generators` 为 `partial` 组件生成胶水；建议框架在 Debug 下给出诊断。

## F8. UI 全局缩放

- 目前只有 WebView 页面缩放，没有 UI root 缩放 API。
- 需要覆盖布局、命中测试、文本度量、原生子视图位置等，属于较大改动。

## F9. Linux teardown 稳定性

- 历史记录：多 WebView 反复 start/stop 偶发 native 崩溃，未稳定复现。
- 需要框架/应用一起做 20 轮 start→stop 压测并收集栈。

## F10. 源码引用

- AwAUI 上游已经发布 NuGet 包，但 Peapod 目前仍按 `vendor/LOCK.md` 源码引用并保持本地补丁；
  后续可评估切换到 NuGet 包并去掉 vendor 同步成本。

## F11. 软件渲染异常

- `--software` 在完整界面上会在 `RasterContext` 帧渲染路径抛 `NullReferenceException`
  （观察位置：`RasterContext.Bands.cs` 并行条带清理分支）。
- 同一构建下极简界面正常；GPU 路径正常。当前建议只使用 GPU 路径。

## F12. 渲染期偶发 NRE

- 真机运行中曾偶发 GPU `FrameRecorder.Record` 的 `NullReferenceException`（`FrameRecorder.cs` 结束清理阶段），
  复跑未稳定复现；如后续继续出现，需在框架侧加上下文取证。
