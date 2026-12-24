# AwAUI 0.3.16 / Arc 0.3.7 升级记录（2026-12-25）

## 升级内容

- `AwAUI` / `AwAUI.Generators` / 平台与 WebView 包：`0.2.26` → **`0.3.16`**
- `AwAUI.Arc`：`0.1.17` → **`0.3.7`**
- WebView 引用改为单个 `AwAUI.WebView.Desktop`，由框架在运行期选择后端；删除 Windows/macOS/Linux 三套条件引用、
  `PEAPOD_*` 条件编译常量与手写 `WebViewRegistry.RegisterDefault(...)` / Linux GtkPlatform 分支。
- 组合根迁移到 0.3 写法：
  - 删除已过时的 `UsePlatformDetect()` / `UseDefaultTextEngine()` / `UseGpuRenderer(preferGpu)`；
  - 使用 `.UseWebView()`（含 Linux Wayland GTK 宿主自动切换）与 `.UseDevToolsPanel()`（框架统一处理 `--devtools` 与 Release 裁剪）；
  - 使用 `AwAppBuilder.Run<PeapodApplication>(args)`；删除手写 `DiagnosticsFeature` / `DevToolsPanel.Attach` 代码。
- 保留的既有行为：`[STAThread]`、CLI 子命令（`mcp` / `skill` / `--version` / `help`）、单实例、SQLite 无关的偏好存储、
  MCP 惰性启动与截图/同步/验证逻辑均未改动。

## 验证

- `dotnet build src/Peapod.App`：0 warning / 0 error。
- `dotnet build src/Peapod.App -c Release`：0 warning / 0 error。
- `dotnet test tests/Peapod.Core.Tests`：226/226 通过。
- CLI 烟雾：`--version` 输出 `0.20.1`；`skill` / `mcp` 本地 `initialize` / `tools/list` 正常。
- 真实桌面 + MCP 烟雾（Windows，临时 APPDATA/LOCALAPPDATA）：
  - 通过 `Peapod.exe mcp` 首次工具调用惰性启动 GUI，`peapod_start` 启动双页（本地 HTTP 服务）；
  - 两页均到达 `ready`；`peapod_diagnostics` 返回 `httpStatus=200` 与页面正文；
  - 传入 `userAgent="PeapodTestUA/1.0"` 时，页面 `navigator.userAgent`（通过 `document.title`）返回该自定义 UA，
    验证 0.3.16 的 Win32 WebView2 `UserAgent` 修复已生效；
  - `peapod_screenshot` 返回原生快照 PNG（9890 bytes，767×1040）；`peapod_verify` PASS；`peapod_stop` 后回到 `idle`。
- 界面烟雾：默认 GPU 与 `--software` 两种模式均可启动并渲染完整窗口（截图 1440×900 正常）；软件渲染不再出现旧 F11 启动/首帧异常。

## 升级后分析

### 已直接获得的能力

1. **Win32 User-Agent 生效**：UA 预设/自定义 UA 在 Windows WebView2 上真正进入请求头与 `navigator.userAgent`，无需应用侧补丁。
2. **WebView 后端与 Linux Wayland 适配收口到框架**：`UseWebView()` 自动选当前 OS 后端；Wayland 桌面自动切 GTK 宿主，
   删除 Peapod 中所有平台条件 WebView 注册代码。
3. **DevTools 与 Release 裁剪更规范**：`UseDevToolsPanel()` 自动仅在诊断开启时附加，`--devtools` 由框架识别；
   Release 默认不保留面板依赖。
4. **渲染/文本/控件性能与渲染稳定性**：0.3.7 的 CSS/布局/文本/协调器/光栅优化以及 0.3.15/0.3.16 的文本、窗口、无障碍修复；
   软件渲染与 Linux WebView 释放等旧 F9/F11/G6 问题已进入稳定线。
5. **后续可评估的统一平台服务**：`Platform.Preferences` / `Platform.Paths` / `Platform.Dialogs` / `Platform.Files` 等可替代应用自管路径、
   偏好与原生确认框；本轮为控制升级风险暂未改动 Core 数据格式与偏好键。

### 仍然缺失（与 Peapod 需求相关，但属于框架能力边界）

- **WebView 视口/设备指标覆盖（G5）**：0.3.16 的 `WebViewCreationOptions` / `WebViewController` 仍没有
  `Viewport`、`SetDeviceMetricsOverride` 或 CDP 入口；配置分辨率仍不能驱动实际 CSS 视口，快照尺寸仍是当前视图尺寸。
- **逐页网络条件模拟（G9）**：仍无离线/延迟/带宽 API。
- **应用内签名更新器（G10）**：仍无应用级更新模块。
- **按目标像素尺寸/最近帧截图（G11）**：`CaptureSnapshotAsync` 仍只有当前视图 PNG。
- **0.3.16 未包含的后续修复**：CHANGELOG `[Unreleased]` 中有 Windows GPU ClearType（#228）等修复；`0.3.17`
  已在 GitHub CHANGELOG 出现但检查时 NuGet 仍返回 404，待正式发布后再评估小版本升级。

### 升级烟测中额外观察到的应用侧问题（非框架）

- 同源不同路径的普通模式双页（`/a.html` 与 `/b.html`）在同一次 `peapod_start` 烟测里最终都显示了主页面 `/a.html` 的内容：
  主页面首次导航触发导航跟随时，跟随页共享同一 origin 基址，被映射到主页面的路径。该逻辑在升级前已存在，建议后续单独确认
  Go 版普通模式对同源不同路径的初始导航语义并补回归测试；本轮升级不改同步/跟随逻辑。
