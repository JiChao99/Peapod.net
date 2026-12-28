# AwAUI 框架侧可改进项分析（基于 0.3.29 / Arc 0.3.11）

> 2026-12-29 分析稿，仅从框架角度提出建议，**未修改 AwAUI / AwA.Arc 仓库**。
> 与 Peapod 具体实现解耦，按「通用能力 + 跨平台一致性」评估。

## 1. WebView 视口 / 设备指标覆盖（Device Metrics Override）

**现状**：`WebViewController` / `WebViewCreationOptions` 在 0.3.29 仍没有 CSS 视口尺寸、设备像素比、移动端布局标记或方向覆盖 API。WebView 视口只能跟随原生宿主控件尺寸，配置的「页面分辨率」只能存字段，无法进入页面渲染；页面媒体查询、响应式布局与 `devicePixelRatio` 都无法按页模拟。

**框架设计建议**：
- 在 `WebViewController` 上增加 `SetViewportOverride(WebViewViewport? viewport)`，包含 `Width` / `Height` / `DeviceScaleFactor` / `Mobile` / `ScreenOrientation`；传 `null` 恢复跟随宿主。
- 通过 `WebViewCapabilities.ViewportOverride` 声明支持情况，提供结构化失败原因（不支持 / 仅离屏 / 需要重启会话）。
- 后端映射：Windows WebView2 优先 `CoreWebView2Controller` 的 `Bounds` + `RasterizationScale` + `IsMobile`，必要时使用 CDP `Emulation.setDeviceMetricsOverride`（需允许受控 DevTools 通道）；Linux WebKitGTK 使用 `webkit_web_view_set_zoom_level` / viewport 或离屏合成，WPE 用视口缩放；macOS 使用 `WKWebView` 的 `pageZoom` / 离屏布局；移动端后端则映射到原生视口或布局视口。
- 明确语义边界：CSS 视口覆盖不等于窗口尺寸；原生截图、输入坐标与 `Element` 命中需同步使用同一套逻辑 -> CSS 像素映射表，避免覆盖视口后点击偏移。

**通用价值**：响应式页面回归、批量截图、嵌入式浏览器、跨设备模拟与可视化测试工具都可以复用，不只是 Peapod 的每页分辨率。

**风险与优先级**：跨后端差异大，建议 P1，先落 Windows + Linux（X11/GTK）并声明能力位；截图尺寸需求可与第 3 项协同。

## 2. WebView 网络条件模拟（Network Conditions）

**现状**：0.3.29 没有离线、延迟、上下行带宽、丢包或自定义请求头/代理的逐实例网络模拟 API。应用层无法可靠模拟弱网、断网与慢加载；纯 JS 注入无法覆盖文档外请求、缓存、重定向、WebSocket 与导航本身。

**框架设计建议**：
- 提供 `WebViewController.SetNetworkConditions(WebViewNetworkConditions?)`：`Offline`、`LatencyMs`、`DownloadThroughputBytesPerSec`、`UploadThroughputBytesPerSec`、可选 `ConnectionType`；`null` 恢复默认。
- 后端：Windows WebView2 通过 CDP `Network.emulateNetworkConditions` + `Network.emulateNetworkConditionsByRule`（或受控 DevTools 连接）；Linux/macOS 按 WebKit / WKWebView 能力实现原生拦截或本地受控代理；所有后端通过统一 `WebViewCapabilities.NetworkConditions` 暴露支持矩阵。
- 面向框架用户的安全约定：仅影响指定 `WebViewController` 实例，进程内不建立全局代理；生命周期结束时自动恢复；敏感头部默认不记录。

**通用价值**：离线错误页、加载骨架、超时重试、同步重放时序、自动化验收等通用场景都需要真实的传输层模拟，应用无需自己封装平台特定 CDP。

**风险与优先级**：与第 1 项一样属于「后端能力差异 + 能力查询」问题；建议 P1，先行为一致（离线/延迟），带宽精度后续补齐。

## 3. WebView 原生快照选项与后台捕获

**现状**：`CaptureSnapshotAsync` 在 0.3.29 仍只返回当前原生视图尺寸的位图/PNG 路径，缺少目标尺寸、裁剪、整页、格式/质量、最近一帧与窗口最小化/隐藏时的确定性行为；窗口不可见时可能超时。Peapod 每页配置分辨率的截图只能依赖屏幕抓取兜底，而屏幕抓取又要求窗口可见且未被遮挡。

**框架设计建议**：
- 增加重载 `CaptureSnapshotAsync(WebViewSnapshotOptions, CancellationToken)`：`TargetPixelSize`、`ViewportOverride`（依赖第 1 项）、`Clip`、`FullPage`、`Format`（PNG/JPEG/WebP）、`Quality`、`UseLatestFrame`、`Timeout`。
- 返回结构化结果（位图 + 实际像素尺寸 + 是否使用离屏回退 + 失败原因），而不是只返回 `Bitmap?`；能力位 `WebViewCapabilities.SnapshotTargetSize` / `SnapshotFullPage`。
- 在多 WebView 叠放、最小化或后台时，明确用「离屏渲染/原生快照」而不是要求窗口可见；确保 GPU 合成内容与帧时间一致，避免抓取到空白表面。

**通用价值**：截图测试、文档导出、缩略图生成、打印预览与自动化报告都能统一使用一套尺寸可预期的快照 API。

**风险与优先级**：依赖第 1 项视口覆盖；建议 P1，先提供目标尺寸/格式与结构化错误，再补整页与隐藏窗口能力。

## 4. `Platform.Updates` 应用内签名更新服务

**现状**：AwAUI `Platform` 已统一 `Preferences` / `Paths` / `Files` / `Dialogs` / `Launcher` / `AutoStart` 等服务（0.3.29），但没有应用内更新服务；桌面应用若需要「检查更新 → 下载 → 验签 → 安装/替换 → 重启 → 回滚」，只能各自实现，且签名验证/原子替换/权限提升容易出错。Go + MyGo 版 Peapod 已有该能力，.NET 版目前缺失。

**框架设计建议**：
- 新增 `Platform.Updates`（`UpdateService`）：`CheckAsync(UpdateChannel)`、`DownloadAsync(UpdatePackage)`、`InstallAsync(InstallOptions)`、`RollbackAsync()`、`CurrentVersion`、`StatusChanged`；平台无实现时返回 `IsSupported=false` 占位实现。
- 安全模型作为框架契约：更新清单使用 Ed25519 / minisign 等离线公钥验签，摘要校验后再原子写入临时文件；Windows 处理运行中文件替换/重启，macOS 处理 app bundle 签名与 quarantine，Linux 处理 AppImage/deb/tar 与权限。
- 可选：与 `Platform.Paths` 统一缓存目录、提供可注入的更新源客户端用于 CI 测试、明确代理与企业策略（禁止自动更新/固定频道）。

**通用价值**：任何基于 AwAUI 的桌面应用都需要可信更新通道；放进 `Platform` 可复用签名、下载、原子替换与跨平台打包约定，避免每个应用重复踩坑。

**风险与优先级**：安全敏感且与发布流水线耦合，建议 P2，先定义协议与验签/测试接口，再逐平台落地安装器。

## 5. 窗口级命令 / 快捷键与覆盖层输入焦点路由

**现状**：AwAUI 0.3.29 提供 `KeyGesture` 与 `InputManager.PreviewKeyDown`，但没有声明式窗口命令/快捷键注册、作用域与冲突管理；应用只能手动订阅根节点事件并判断焦点/IME。整页覆盖层也缺少「保留底层 WebView 存活、同时让底层子树 inert/不可聚焦、覆盖层内焦点捕获与返回后恢复焦点」的统一原语。Peapod 本轮只能在应用层手写 `inert`、`aria-hidden`、`pointer-events` 与 `PreviewKeyDown` 判断。

**框架设计建议**：
- 新增窗口/应用级 `CommandRegistry` 与 `KeyBinding`：命令名、手势、作用域（全局 / 当前覆盖层 / 当前路由）、可发现性标签与 `CanExecute`；统一处理 macOS `Cmd`、Windows/Linux `Ctrl`、IME 组合期抑制、输入框内编辑快捷键优先、原生 WebView 焦点归属（WebView 获取焦点时根快捷键是否生效需显式策略）。
- 提供 `OverlayPage` / `Layer` 原语：声明一个全窗口或局部覆盖层，底层子树自动设置 `inert` 与 `aria-hidden`，覆盖层内自动焦点陷阱/初始焦点与关闭后焦点恢复；与 `NativeViewHost`/WebView 协调层次与输入，确保覆盖时底层 WebView 不被销毁但不再接收输入。
- 为无障碍暴露 `aria-keyshortcuts` 与命令标签的统一数据源，避免每个应用各写一套。

**通用价值**：设置页、命令面板、模态工作流、快捷键帮助和 WebView 混合应用都依赖稳定的输入路由/焦点作用域，属于框架交互基础设施。

**风险与优先级**：涉及输入管线与无障碍语义，建议 P1；可先落 `OverlayPage` 焦点/inert 与全局命令表，再逐步支持作用域与自定义手势序列。

---

## 与现有缺口表的关系

- 第 1、3 项对应 `docs/AWAUI-FIXES.md` 的 G5 / G11。
- 第 2 项对应 G9。
- 第 4 项对应 G10。
- 第 5 项为本轮同步 Go 版「可折叠侧栏 + 整页设置」时新增的框架侧观察（应用层已先行在 Peapod 内部实现）。
