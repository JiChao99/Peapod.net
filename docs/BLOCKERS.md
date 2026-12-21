# 平台与运行注意事项

> 本文只保留当前仍有参考价值的平台环境、线程模型与已知踩坑。
> 2026-12-21：已升级到 AwAUI `0.2.26` / AwAUI.Arc `0.1.17` / AwAUI.Generators `0.2.26` NuGet 包，不再使用 vendor 源码与本地补丁。

## Linux

### WebKitGTK 本地安装

系统缺少 `libwebkit2gtk-4.1` 且无 root 时，可用 [`scripts/setup-webview-linux.sh`](../scripts/setup-webview-linux.sh)
下载 `.deb` 解包到 `/tmp/wk`，并对 WebKitGTK 库内的 helper 路径做等长二进制替换。
脚本输出相应环境变量后，再运行 [`scripts/run-dev.sh`](../scripts/run-dev.sh)。

### 线程模型

WebKitGTK 对象有线程亲和性：`Navigate` / `Reload` / `EvaluateScriptAsync` /
`ClearBrowsingDataAsync` / `Dispose` 必须回到 UI 线程。`WebViewPageHost` 通过
`AppServices.UiDispatcher`（`OnUi` / `OnUiAsync`）统一调度；清理任务在后台延迟删除 profile 目录，
避免 WebKit 子进程尚未退出时删目录。

### 已知不稳定项

多 WebView 反复 start/stop 偶发 native 崩溃仍未完全定位，需后续压测取证。
当前版本（AwAUI 0.2.26 NuGet）尚未在 Linux 真机复测。
WebKitGTK 6 的原生快照回读修复（`GdkTexture`）只在 0.2.27 / 0.3 preview（#110）中，0.2.26 上可能退回 X11 屏幕抓取。

## Windows

### 必须使用 STA 主线程

`Program.cs` 使用显式 `[STAThread] static int Main`。WebView2 初始化要求 STA；
AwAUI v0.2.11+ 已能在非 STA 时给出 `ThreadingModelUnsupported` 诊断，但应用入口仍保持 `[STAThread]`。

### WebView2 初始化与 WebMessage

- Win32 `WebMessageReceived` 的 `sourceOrigin` 由 AwAUI 0.2.16+（NuGet）规范化，无需本地补丁。
- 共享存储依赖上游 `v0.2.11` 的 profile environment 复用，已在 Windows 实测两页同时 `ready`。
- **User-Agent 限制**：AwAUI 0.2.26 的 Win32 后端未实现 `WebViewCreationOptions.UserAgent`（Linux / macOS 已实现），
  所以 Windows 上 Peapod 的 UA 预设目前不会改变实际 WebView2 请求头；该修复（#145）在 0.3.0-preview.2。详见 `docs/AWAUI-FIXES.md` G4。
- 原生快照（WebView2 `CapturePreview`）已在 0.2.16+ 提供，Peapod 已接入为首选截图路径。

### 渲染路径

默认使用 GPU（D3D11），并在 Windows 上设置 `WindowOptions.TextAntialiasing = TextAntialiasingMode.Auto`
启用 GPU 双源混合 LCD 子像素文字（跟随系统 ClearType / RGB-BGR 排列，0.2.26 #42）。
`--software` 软件渲染在完整界面上仍会在帧渲染阶段抛异常（框架 F11），目前只建议使用 GPU 路径。

### 单实例与偏好

- 通过 `AwAppBuilder.UseAppId("Peapod").UseSingleInstance("Peapod")` 保证单实例；副实例只转发参数并以 0 退出，不启动 MCP。
- 语言 / 主题 / 界面缩放通过 `AwAUI.Platform.DesktopServices.Preferences` 持久化到系统配置目录
  （Windows `%LOCALAPPDATA%\Peapod\preferences.json`）。

## macOS

代码路径仍未真机运行。AwAUI 0.2.26 的 macOS WKWebView 后端已声明 `SnapshotCapture` 并实现 `takeSnapshotWithConfiguration:`，
Peapod 的 `WebViewPageHost` 已优先调用原生 `CaptureSnapshotAsync`，因此不再需要 `PlatformCapture` 的 darwin 屏幕抓取分支。
另：0.2.26 不包含 0.2.27/0.3 preview 的 WKWebView 标题变更监听（#60），页面标题更新可能滞后。

## 截图兜底

`WebViewPageHost.CaptureAsync` 首选 AwAUI 原生快照（`WebViewController.CaptureSnapshotAsync` → `PngCodec.Encode`）；
仅当后端不支持或调用失败时，才回退到 `PlatformCapture` 的屏幕区域抓取（Windows GDI BitBlt / Linux X11 XGetImage）。
屏幕抓取依赖窗口可见且未被遮挡，也无法按配置分辨率归一化。
另外 AwAUI 0.2.26 没有 WebView 视口/设备指标覆盖 API，每页配置的分辨率（`resW` / `resH`）仍未驱动实际 CSS 视口（见 `docs/AWAUI-FIXES.md` G5）。
