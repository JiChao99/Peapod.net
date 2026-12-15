# 平台与运行注意事项

> 本文只保留当前仍有参考价值的平台环境、线程模型与已知踩坑。
> 2026-12-15：已改用 AwAUI `0.2.18` / AwAUI.Arc `0.1.9` NuGet 包，不再使用 vendor 源码与本地补丁。

## Linux

### WebKitGTK 本地安装

系统缺少 `libwebkit2gtk-4.1` 且无 root 时，可用 [`scripts/setup-webview-linux.sh`](../scripts/setup-webview-linux.sh)
下载 `.deb` 解包到 `/tmp/wk`，并对 WebKitGTK 库内的 helper 路径做等长二进制替换。
脚本输出相应环境变量后，再运行 `scripts/run-dev.sh`。

### 线程模型

WebKitGTK 对象有线程亲和性：`Navigate` / `Reload` / `EvaluateScriptAsync` /
`ClearBrowsingDataAsync` / `Dispose` 必须回到 UI 线程。`WebViewPageHost` 通过
`AppServices.UiDispatcher`（`OnUi` / `OnUiAsync`）统一调度；清理任务在后台延迟删除 profile 目录，
避免 WebKit 子进程尚未退出时删目录。

### 已知不稳定项

多 WebView 反复 start/stop 偶发 native 崩溃仍未完全定位，需后续压测取证。
当前版本（AwAUI 0.2.18 NuGet）尚未在 Linux 真机复测。

## Windows

### 必须使用 STA 主线程

`Program.cs` 使用显式 `[STAThread] static int Main`。WebView2 初始化要求 STA；
AwAUI v0.2.11+ 已能在非 STA 时给出 `ThreadingModelUnsupported` 诊断，但应用入口仍保持 `[STAThread]`。

### WebView2 初始化与 WebMessage

- Win32 `WebMessageReceived` 的 `sourceOrigin` 由 AwAUI 0.2.16+（NuGet）规范化，无需本地补丁。
- 共享存储依赖上游 `v0.2.11` 的 profile environment 复用，已在 Windows 实测两页同时 `ready`。

### 渲染路径

默认使用 GPU（D3D11）。`--software` 软件渲染在完整界面上仍会在帧渲染阶段抛异常（框架 F11），
目前只建议使用 GPU 路径。

## macOS

代码路径未真机运行。AwAUI 0.2.16+ 已提供 macOS 原生快照能力，但 Peapod 的 `PlatformCapture` 尚无 darwin 分支且尚未接入原生快照 API。

## 截图兜底

`PlatformCapture` 当前仍用屏幕区域抓取（Windows GDI BitBlt / Linux X11 XGetImage）作为临时方案。
窗口被遮挡或页面不在前台时可能截不到正确内容，且无法按配置分辨率归一化；
AwAUI 0.2.16+ 已提供 Win32/Linux 原生 `CaptureSnapshotAsync`，后续应切换到该 API。
