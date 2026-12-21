# AwAUI 0.2.26 升级与能力接入（2026-12-21）

## 1. 版本选择

- NuGet 稳定版：**AwAUI 0.2.26**（2026-12-18 发布）+ **AwAUI.Arc 0.1.17**（依赖 AwAUI 0.2.26）。
- 新增分析器包 **AwAUI.Generators 0.2.26**（`PrivateAssets="all"`）。
- GitHub 上存在 `v0.2.27` tag，但 NuGet 没有发布 0.2.27 包（`awaui.0.2.27.nupkg` 为 404）。
- NuGet 已发布 `0.3.0-preview.1` / `0.3.0-preview.2`，属于 0.3 预览且带 `[Obsolete]` API 迁移，本次不切预览版；相关变化记录在 [`AWAUI-FIXES.md`](AWAUI-FIXES.md)。

## 2. AwAUI 0.2.19–0.2.26 关键更新

### WebView

- 0.2.16：Win32 WebView2 `CapturePreview` + Linux WebKitGTK `webkit_web_view_get_snapshot` 原生快照；0.2.26 三个桌面后端均声明 `WebViewCapabilities.SnapshotCapture`。
- 0.2.16：Win32 `WebMessageReceived` 的 `sourceOrigin` 规范化（#33）。
- 0.2.19：自定义协议大文件有界流式传输，C#→JS 字符串编码改为自适应 SIMD 分类，降低大 JSON 分配与停顿。
- 0.2.21：Win32 / Linux 自定义 scheme 请求与响应流；修复 Win32 `ExtendClientArea` 的 Snap Layouts 与交互式缩放（#38/#43/#49）。
- 0.2.23：修复原生 WebView 上方弹出层首帧白闪/画面跳动（先提交新画面再同步原生子视图显隐）；macOS WKWebView 不透明背景与滚动合成优化。
- 0.2.26：`WebViewController.CaptureSnapshotAsync(CancellationToken)` 覆盖 Win32 / Linux / macOS；提供 `Capabilities` 能力探测。

### 渲染、文本与性能

- 0.2.19：液态玻璃 `refract()` / `specular()` 滤镜；Windows 软件渲染 LCD 子像素抗锯齿；`awaui package --size-optimized`。
- 0.2.20：内容缩放（`UIHost.ContentScale` / `SetContentScale` / `SetRootFontScale`）并修复缩放后的指针坐标、滚轮增量、命中测试与无障碍边界；CSS 动画采样与布局/绘制复用。
- 0.2.21：连续矩形/圆角矩形/圆形基元批处理与圆形实例流；Wayland/X11 输入与渲染修复。
- 0.2.22：`AwAUI.Generators` NuGet 分析器包（C# 组件 `PropsEqual`/`AdoptProps` 胶水与 `[State]`/`[Computed]`/`[Motion]` 生成器、AW1001/AW1004/AW1006/AW1007/AW1009 诊断）；标记拖拽事件。
- 0.2.23–0.2.25：图表基元/重放热路径优化；字形缓存快速桶 8→64、O(1) LRU 复用；Metal 默认三缓冲；DirectWrite 按字体 `gasp` 表选择渲染模式（#56）。
- 0.2.26：GPU 双源混合 LCD 子像素文字（D3D11 / Metal，`WindowOptions.TextAntialiasing = Auto`，#42）；DirectWrite 灰度网格对齐按 `gasp` 表决定（#56）。

### 桌面服务、托管与诊断

- 0.2.18：单实例协调（`SingleInstanceGuard` / `AwAppBuilder.UseSingleInstance`）、偏好存储（`PreferencesStore` / `JsonFilePreferencesStore`）、安全存储、全局热键、应用激活、窗口背景材质与自定义标题栏、X11 多显示器检测、Linux 原生菜单；`AwAUI.Extensions.Hosting` 与 `AwAUI.Localization`；CLI `awaui package`。
- 0.2.17：DevTools 独立视觉体系、Console 面板与 .NET 懒拦截 Network 面板；`PlatformHandle` / `TryGetPlatformHandle()`；`RenderCacheOptions`；Win32 / X11 圆角偏好与透明背景能力。
- 0.2.18：`WindowBackdrop` / 窗口能力探测；`AwAUI.Desktop.*` 构建资产。

### 尚未进 NuGet 稳定版的 0.2.27 / 0.3 预览（仅记录）

- 0.2.27（GitHub tag，未发布 NuGet）：统一 `WindowFrameStyle` / `WindowBackdrop` / 自定义标题栏命中修复（#78）、DevTools 停靠/远程调试打磨（#62）、组件诊断生成器、MVVM/DataGrid AOT 零反射绑定（#61）、GTK 3/4 输入转发（#109）、WebKitGTK 6 截图回读改用 `GdkTexture`（#110）、macOS WKWebView 标题变更监听（#60）。
- 0.3.0-preview.1：零配置 `AwAppBuilder.Create().Run<App>(args)`、`AwAUI.Desktop.App` 单包、统一 `Platform` 服务入口（`Dialogs` / `AppPaths` / `PickerResult` / 剪贴板自定义格式 / 分享）、`UseDevToolsPanel()` / `UseRemoteDevTools()`、Wayland WPE WebKit、`AwAUI.WebView.Desktop` 改为运行时选择后端、多项 API 标记 `[Obsolete]`。
- 0.3.0-preview.2：OpenType `COLRv1` 彩色字形、`IMediaDataSource` 渐进式媒体源与无落盘 Seek、文本编辑/剪贴板/IME 事件、**Win32 WebView2 `UserAgent` 支持（#145）**、渲染稳定性修复（#123/#133/#141）、Linux Flatpak/Snap 修复。

## 3. Peapod 本次接入

- **升级依赖**：`AwAUI` / 平台包 / WebView 包 / DevTools 从 `0.2.18` → `0.2.26`，`AwAUI.Arc*` 从 `0.1.9` → `0.1.17`。
- **原生快照**：`WebViewPageHost.CaptureAsync` 优先调用 `Controller.CaptureSnapshotAsync`，按 `WebViewCapabilities.SnapshotCapture` 探测并用 `PngCodec.Encode` 输出 PNG；原生不可用或失败时再回退 `PlatformCapture` 的屏幕区域抓取。`AppServices.CaptureFn` 改为经 `IPageHost.CaptureAsync` 路由，避免绕过宿主直连屏幕抓取。
- **舞台布局修复**：桌面模式下 WebView 的容器补上 `display:flex;flex-direction:column`，修复 WebView 高度塌陷为 1×1、原生快照只输出 1×1 图片的问题。
- **界面缩放 100/125/150**：设置面板基础区新增缩放分段控件（`SegmentedControl`）；通过 `UIHost.SetContentScale` 生效；`PeapodEngine.ScalePct` 与实际界面联动。
- **外观持久化**：通过 `AwAUI.Platform.DesktopServices.Preferences`（`JsonFilePreferencesStore`）保存 `language` / `theme` / `scale`；默认路径为 Windows `%LOCALAPPDATA%\Peapod\preferences.json`、macOS `~/Library/Application Support/Peapod/preferences.json`、Linux `$XDG_CONFIG_HOME/Peapod/preferences.json`（或 `~/.config/Peapod/preferences.json`）。
- **组件生成器**：引用 `AwAUI.Generators 0.2.26`，删除 `PeapodShell` / `TopBar` / `SetupPanel` / `Stage` / `RecordingsBrowser` 中手写的 `PropsEqual`（以及 `TopBar` / `SetupPanel` / `Stage` / `RecordingsBrowser` 的 `AdoptProps`），改由源生成器产出 `*.Props.g.cs`；`PeapodShell` 保留自定义 `AdoptProps` 以维护引擎事件订阅。
- **单实例**：`AwAppBuilder.UseAppId("Peapod").UseSingleInstance("Peapod")`；`AppServices` 延后到 `Application.Initialize()` 创建，副实例不会启动 MCP 服务。
- **Windows LCD 子像素文字**：`WindowOptions.TextAntialiasing = TextAntialiasingMode.Auto`（仅 Windows；其他平台保持灰度）。

## 4. 验证

- `dotnet build src/Peapod.App`：0 warning / 0 error（Debug / net11.0）。
- `dotnet test tests/Peapod.Core.Tests`：147/147 通过。
- Windows 真机烟雾（本地 HTTP 静态页）：MCP `initialize` → `peapod_start`（两页）→ `peapod_screenshot` 返回 1588×1119（150% DPI）、14,611 字节 PNG（原生快照路径）→ `peapod_stop`；stderr 无输出。
- 单实例：主实例运行期间再次启动，副实例 5 秒内以退出码 0 退出，主实例保持运行。
- 未完成：界面缩放分段控件与偏好落盘的人工点选截图验证；Linux / macOS 真机复测；软件渲染（F11）。
