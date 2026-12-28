# 平台与运行注意事项

> 本文只保留当前仍有参考价值的平台环境、线程模型与已知踩坑。
> 2026-12-29：已升级到 AwAUI `0.3.29` / AwAUI.Arc `0.3.11` / AwAUI.Generators `0.3.29` NuGet 包；WebView 使用 `AwAUI.WebView.Desktop` 运行期选择后端。

## Linux

### WebKitGTK 本地安装

系统缺少 `libwebkit2gtk-4.1` 且无 root 时，可用 [`scripts/setup-webview-linux.sh`](../scripts/setup-webview-linux.sh)
下载 `.deb` 解包到 `/tmp/wk`，并对 WebKitGTK 库内的 helper 路径做等长二进制替换。
脚本输出相应环境变量后，再运行 [`scripts/run-dev.sh`](../scripts/run-dev.sh)。

### 线程模型

WebKitGTK 对象有线程亲和性：`Navigate` / `Reload` / `EvaluateScriptAsync` /
`ClearBrowsingDataAsync` / `Dispose` 必须回到 UI 线程。`WebViewPageHost` 通过
`AppServices.UiDispatcher`（`OnUi` / `OnUiAsync`）统一调度；清理任务在后台延迟删除 profile 目录，
避免 WebKit 子进程尚未退出时删目录。0.3.6 起框架也会在 `LinuxWebViewBackend` 释放时取消未决操作（#153）。

### 已知不稳定项

多 WebView 反复 start/stop 偶发 native 崩溃仍未完全定位，需后续压测取证。
当前版本（AwAUI 0.3.29 NuGet）尚未在 Linux 真机复测。
WebKitGTK 6 的原生快照回读修复（`GdkTexture`，#110）已包含在 0.3.29；Linux 下 WebView 后端由 `AwAUI.WebView.Desktop` 运行期选择，
Wayland 会话由 `.UseWebView()` 自动切到 GTK 宿主（仍待真机复测）。

## Windows

### 必须使用 STA 主线程

`Program.cs` 使用显式 `[STAThread] static int Main`。WebView2 初始化要求 STA；
AwAUI v0.2.11+ 已能在非 STA 时给出 `ThreadingModelUnsupported` 诊断，但应用入口仍保持 `[STAThread]`。

### WebView2 初始化与 WebMessage

- Win32 `WebMessageReceived` 的 `sourceOrigin` 由 AwAUI 0.2.16+（NuGet）规范化，无需本地补丁。
- 共享存储依赖上游 `v0.2.11` 的 profile environment 复用，已在 Windows 实测两页同时 `ready`。
- **User-Agent**：AwAUI 0.3.29 的 Win32 后端持续应用 `WebViewCreationOptions.UserAgent`（#145）；烟测页面 `navigator.userAgent` 返回自定义 UA。
- 原生快照（WebView2 `CapturePreview`）已为首选截图路径；0.3.29 仍只输出当前原生视图尺寸 PNG。

### 渲染路径

默认使用 GPU（D3D11），并在 Windows 上设置 `WindowOptions.TextAntialiasing = TextAntialiasingMode.Auto`
启用 GPU 双源混合 LCD 子像素文字；AwAUI 0.3.29 已包含 GPU ClearType #228 修复并进入正式 NuGet。
`--software` 软件渲染包含旧 F11 的稳定性修复，Windows 启动与完整界面渲染烟测通过；框架按 `--software` / `AWAUI_RENDERER=software` 自动识别。

### 单实例与偏好

- 通过 `AwAppBuilder.UseAppId("Peapod").UseSingleInstance("Peapod")` 保证单实例；副实例只转发参数并以 0 退出，不启动 MCP。
- 语言 / 主题 / 界面缩放 / 任务默认值 / MCP 策略与工作台侧栏状态通过统一 `Platform.Preferences` 持久化到系统配置目录
  （Windows `%LOCALAPPDATA%\Peapod\preferences.json`，保留 `DesktopServices.Preferences` 兜底）。

## macOS

代码路径仍未真机运行。AwAUI 0.3.29 的 macOS WKWebView 后端已声明 `SnapshotCapture` 并实现 `takeSnapshotWithConfiguration:`，
Peapod 的 `WebViewPageHost` 已优先调用原生 `CaptureSnapshotAsync`，因此不再需要 `PlatformCapture` 的 darwin 屏幕抓取分支；
0.3.29 已包含 WKWebView 标题变更监听（#60）与 0.3.27 的窗口/图层释放修复（#277）。

## 截图兜底

`WebViewPageHost.CaptureAsync` 首选 AwAUI 原生快照（`WebViewController.CaptureSnapshotAsync` → `PngCodec.Encode`）；
仅当后端不支持或调用失败时，才回退到 `PlatformCapture` 的屏幕区域抓取（Windows GDI BitBlt / Linux X11 XGetImage）。
屏幕抓取依赖窗口可见且未被遮挡，也无法按配置分辨率归一化。
另外 AwAUI 0.3.29 仍没有 WebView 视口/设备指标覆盖 API，每页配置的分辨率（`resW` / `resH`）仍未驱动实际 CSS 视口（见 `docs/AWAUI-FIXES.md` G5）。
