# Peapod · AwAUI / .NET 版

> ⚠️ **预览状态（Preview）**
> 这是 [Peapod](https://github.com/JiChao99/peapod) 的 **.NET + AwAUI 实验性重写版**。
> 目前仍在快速迭代中，**界面、功能范围、配置/数据格式与架构都可能发生较大调整**，
> 暂不建议用于生产环境或作为稳定版本依赖。稳定版本请关注 Go + MyGo 原版。

> **一个流程，所有页面同步跟随。** 同一窗口里开 2–10 个页面，主页面上点、输、滚、提交，
> 其它页面按顺序实时重放；每一步都留下可回放脚本与截图证据。

本版本把 UI 换成 [AwAUI](https://github.com/AwAUI/AwAUI)（纯 C# 自绘 UI 引擎）+
[AwA.Arc](https://github.com/AwAUI/AwA.Arc)（Arc 设计语言组件库），
多页宿主换成 `AwAUI.WebView`（WebView2 / WKWebView / WebKitGTK）。

---

## 功能状态（Windows 实测为主）

| 分类 | 功能 | 状态 |
| --- | --- | --- |
| 同步 | 主页面操作（click/input/change/select/scroll/submit）广播到同步页 | ✅ 核心路径实测（input/scroll 按帧合并） |
| 同步 | 每页独立同步开关、失败暂停并显示错误码 | ✅ |
| 同步 | 导航跟随（同站 URL 映射到各页变体基址，含模板路径前缀） | ✅ 实测 |
| 变体 | URL 模板 `{placeholder}` + 每页变量/路径 | ✅ 单测覆盖 |
| 变体 | 桌面 / 移动（同屏多页）视图模式 | ✅ 实测 |
| 变体 | 每页分辨率 200–3840 配置 | ⚠️ 表单/录制已保存字段，尚未完整接入页面实际视口尺寸 |
| 变体 | User-Agent 预设（iPhone/iPad/Android/Chrome/Edge/Firefox/Safari/自定义） | ✅ 单测覆盖 |
| 存储 | 共享存储 / 每页独立临时 profile（停任务删目录） | ✅ 实测（Win32 environment 复用） |
| 证据 | 批量截图 / 录制步骤截图 | ⚠️ 仍走屏幕区域抓取（Win32 BitBlt / Linux X11）；原生快照能力待框架补齐 |
| 证据 | 操作录制：`session.json` + `script.jsonl` + `steps/NNNN/*.png` + `summary.json` | ✅ 核心路径实测 |
| 证据 | 录制记录浏览器 / HTML 报告导出 / 脚本回放 | ⚠️ 代码与单测已有，端到端覆盖仍有限 |
| 自动化 | MCP 服务端（10 个 `peapod_*` 工具、Bearer token、本机发现文件） | ✅ 实测 |
| 自动化 | `peapod_diagnostics` 验收诊断（title/text/console/network/navError/httpStatus） | ✅ 实测 |
| 日常 | 中/英双语、system/light/dark 主题 | ✅ 实测 |
| 日常 | 界面缩放 100/125/150 | ❌ 未实现（依赖框架 UI 缩放能力） |
| 渲染 | `--software` 软件渲染 | ⚠️ 可启动，但完整界面帧渲染仍有框架异常（F11）；默认走 GPU |

> 平台状态：**Windows** 核心链路已实测；**Linux** 仅有旧构建记录，当前版本未复测；
> **macOS** 尚未真机运行，且当前没有原生窗口截图兜底。
> 详见 [docs/VERIFY-WINDOWS.md](docs/VERIFY-WINDOWS.md) 与 [docs/UPDATE-0.2.15.md](docs/UPDATE-0.2.15.md)。

---

## 文档索引

| 文档 | 内容 |
| --- | --- |
| [docs/SUMMARY.md](docs/SUMMARY.md) | 当前状态、代码结构、已知限制与后续路线 |
| [docs/VERIFY-WINDOWS.md](docs/VERIFY-WINDOWS.md) | Windows 真机验证记录与截图索引 |
| [docs/AWAUI-FIXES.md](docs/AWAUI-FIXES.md) | AwAUI 框架侧剩余缺陷与能力缺口 |
| [docs/UPDATE-0.2.15.md](docs/UPDATE-0.2.15.md) | AwAUI v0.2.15 同步、应用侧适配与运行期优化记录 |
| [docs/PACKAGING-WINDOWS.md](docs/PACKAGING-WINDOWS.md) | Windows 裁剪/单文件发布体积实测与 AOT 说明 |
| [docs/BLOCKERS.md](docs/BLOCKERS.md) | 平台环境、线程模型与已知踩坑记录 |
| [vendor/LOCK.md](vendor/LOCK.md) | vendor 框架版本锁定与复现方式 |

---

## 项目结构

```
Peapod.net/
├── src/Peapod.Core/          # 与 UI 无关的核心：引擎、同步、导航跟随、录制回放、i18n、MCP
│   ├── PeapodEngine*.cs      #   任务状态机 + 同步队列 + 导航跟随 + 证据
│   ├── McpServer.cs          #   本机 Streamable-HTTP MCP 端点（JSON-RPC 子集）
│   ├── McpTools.cs           #   10 个 peapod_* 工具与 schema
│   ├── Scripts.cs            #   页面捕获预载 / 锚点解析 / 回放 / 诊断脚本
│   └── I18n.cs               #   zh/en 文案目录
├── src/Peapod.App/           # AwAUI 桌面宿主
│   ├── Program.cs            #   AwAppBuilder 组合根（UsePlatformDetect + UseWebView）
│   ├── PeapodShell/TopBar/SetupPanel/Stage/RecordingsBrowser.cs   # 界面
│   ├── WebViewPageHost.cs    #   IPageHost → WebViewController（线程亲和、加固、预载）
│   ├── PlatformCapture.cs    #   页面截图兜底：X11 XGetImage / Windows BitBlt
│   └── AppServices.cs        #   引擎 ↔ 平台接线、MCP 生命周期
├── tests/Peapod.Core.Tests/  # Core 单元测试（147 项）
├── scripts/                  # setup-webview-linux.sh、run-dev.sh
├── docs/                     # 设计、验证与框架问题记录
└── vendor/                   # 框架源码（gitignore；按 vendor/LOCK.md 拉取）
```

**分层约定**：`Peapod.Core` 不引用任何 UI/WebView 类型，页面能力抽象成 `IPageHost`
（`LoadUrl` / `Reload` / `EvalAsync` / `CaptureAsync` / `ClearSessionAsync`），
因此同步、导航跟随、录制回放都能脱离 GUI 测试；`Peapod.App` 只负责把 WebView 接进这个接口。

---

## 构建与运行

前置：**.NET SDK 11**（AwAUI `global.json` 要求 `11.0.100+`）。

```sh
# 1) 拉取锁定版本的框架源码（见 vendor/LOCK.md）
git clone https://github.com/AwAUI/AwAUI.git vendor/AwAUI
git -C vendor/AwAUI checkout v0.2.15
git clone https://github.com/AwAUI/AwA.Arc.git vendor/AwA.Arc
git -C vendor/AwA.Arc checkout fafac23

# 2) 应用本地 Win32 origin 规范化补丁
git apply -p1 docs/patches/awaui-win32-origin-normalize.patch

# 3) 构建与测试
dotnet build src/Peapod.App
dotnet test  tests/Peapod.Core.Tests
```

Windows 也可以直接双击 / 执行 `run.cmd`（默认使用 `%USERPROFILE%\.dotnet`）。

Linux 需要 WebKitGTK；无 root 时可用脚本解包到本地前缀：

```sh
scripts/setup-webview-linux.sh
scripts/run-dev.sh
```

无图形会话可配合 Xvfb（软件渲染当前仍有框架异常，建议 GPU/真实桌面环境）：

```sh
Xvfb :99 -screen 0 1600x1000x24 &
DISPLAY=:99 scripts/run-dev.sh
```

### 让 AI agent 驱动它（MCP）

启动后在 `<用户配置目录>/Peapod/mcp.json` 写入 `{"url","token"}`（仅本用户可读），
端点只监听 `127.0.0.1`，每次运行生成新 token，拒绝跨源请求。

工具：`peapod_status` `peapod_start` `peapod_stop` `peapod_navigate` `peapod_reload`
`peapod_set_sync` `peapod_send_operation` `peapod_replay` `peapod_screenshot` `peapod_diagnostics`。
设置 `PEAPOD_MCP_DISABLE=1` 可关闭。

---

## 隐私与安全（与 Go 版一致）

- 密码、文件输入永不被捕获、记录或回放；回放侧再次拦截（`SENSITIVE`）。
- 只接受 `http`/`https`，拒绝内嵌凭据的 URL。
- 会话临时，停任务时清数据并删除 profile 目录。
- 弹窗与权限提示一律拒绝；每页 IPC 锁定到自己的 origin。
- 截图与录制只落在本机 `~/Pictures/Peapod/{screenshots,recordings}`。

---

## 已知差异与限制

- 项目处于 **Preview**，功能与接口可能大改。
- 界面缩放 100/125/150 尚未实现。
- 软件渲染路径（`--software`）在完整界面上仍有框架渲染异常。
- Win32/Linux 原生 WebView 快照尚未接入，当前截图依赖屏幕抓取。
- 每页分辨率已保存在配置与录制里，但尚未完整驱动实际页面视口。
- Linux 当前版本未复测；macOS 尚未运行。

## License

MIT（与原项目一致）。
