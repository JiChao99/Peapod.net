# Peapod · AwAUI / .NET 版

> ⚠️ **预览状态（Preview）**
> 这是 [Peapod](https://github.com/JiChao99/peapod) 的 **.NET + AwAUI 实验性重写版**。
> 目前仍在快速迭代中，**界面、功能范围、配置/数据格式与架构都可能发生较大调整**，
> 暂不建议用于生产环境或作为稳定版本依赖。稳定版本请关注 Go + MyGo 原版。

> **一个流程，所有页面同步跟随。** 同一窗口里开 1–10 个页面，主页面上点、输、滚、提交，
> 其它页面按顺序实时重放；每一步都留下可回放脚本与截图证据。

本版本把 UI 换成 [AwAUI](https://github.com/AwAUI/AwAUI)（纯 C# 自绘 UI 引擎）+
[AwA.Arc](https://github.com/AwAUI/AwA.Arc)（Arc 设计语言组件库），
多页宿主换成 `AwAUI.WebView`（WebView2 / WKWebView / WebKitGTK）。

---

## 功能状态（Windows 实测为主）

| 分类 | 功能 | 状态 |
| --- | --- | --- |
| 同步 | 1–10 个页面（单页检查或多页变体对照），主页面操作广播到同步页 | ✅ 核心路径实测（input/scroll 按帧合并） |
| 同步 | 回放完成前等待各页队列执行完，统计失败页并提示 | ✅ 与 Go v0.19.5 对齐 |
| 同步 | 模板模式支持路径/查询参数变体，完整 URL 自动迁移为变量 + 路径 | ✅ 与 Go v0.19.5/v0.19.6 对齐 |
| 同步 | 同步节奏（即时 / 100 / 250 / 500 ms） | ✅ `OperationQueue` 合并 + 节流，MCP `syncDelayMs` |
| 同步 | 每页独立同步开关、失败暂停并显示错误码 | ✅ |
| 同步 | 仅允许操作主页面 | ✅ 跟随页注入输入拦截层，回放/自动化不受影响 |
| 同步 | 导航跟随（同站 URL 映射到各页变体基址，含普通模式首段路径/查询参数变体与语义 URL 匹配） | ✅ 实测 |
| 变体 | URL 模板 `{placeholder}` + 每页变量/路径（含查询参数变体与导航跟随） | ✅ 单测覆盖 |
| 变体 | 桌面 / 移动（同屏多页）/ 自由画布（拖动、缩放、吸附、适应窗口） | ✅ 自由画布已接入；整张画布截图 `canvas.png` |
| 变体 | 批量添加 URL、复制页面、运行中编辑 URL | ✅ 已接入 |
| 变体 | 每页分辨率 200–3840 配置 | ⚠️ 表单/录制已保存字段，AwAUI 无视口覆盖 API，尚未驱动实际视口尺寸 |
| 变体 | User-Agent 预设（iPhone/iPad/Android/Chrome/Edge/Firefox/Safari/自定义） | ✅ 0.3.29 Win32 WebView2 已应用 UA（烟测 `navigator.userAgent` 为自定义值） |
| 变体 | 每页 JS 注入（`injectJS` + `window.peapod.emit`） | ✅ 文档开始执行，事件进入 `peapod_diagnostics.injectedEvents` |
| 存储 | 共享存储 / 每页独立临时 profile（停任务删目录） | ✅ 实测（Win32 environment 复用） |
| 存储 | 配置方案与最近任务 | ✅ `Pictures/Peapod/profiles`、`recent-tasks.json` |
| 证据 | 批量截图 / 录制步骤截图 | ✅ 原生 `CaptureSnapshotAsync` 优先（Win32/Linux/macOS），屏幕区域抓取兜底；配置分辨率尚未驱动实际视口 |
| 证据 | 操作录制：`session.json` + `script.jsonl` + `steps/NNNN/*.png` + `summary.json` | ✅ 核心路径实测 |
| 证据 | 录制弹窗捕获：`dialogs.jsonl` + DOM 弹窗截图 + 原生 alert/confirm/prompt 文本 | ✅ 已接入录制浏览器与 HTML 报告 |
| 证据 | 验证断言（text/DOM/URL/HTTP/Console）+ 自然语言断言 + HTML 报告 | ✅ 面板与 MCP `peapod_verify` 共用引擎 |
| 证据 | 页面差异对比（标题/正文/截图 + 只看有差异） | ✅ 已接入 |
| 证据 | 流程步骤时间线 / 证据面板 | ✅ 已接入 |
| 证据 | 录制记录浏览器 / HTML 报告导出 / 脚本回放 | ⚠️ 代码与单测已有，端到端覆盖仍有限 |
| 自动化 | MCP 服务端（11 个 `peapod_*` 工具、Bearer token、本机发现文件、活动日志） | ✅ 实测 |
| 自动化 | CLI：`Peapod mcp` stdio 桥接（工具发现本地应答、首次工具调用才启动 Peapod）、`Peapod skill [--install]`、`--version/help` | ✅ 已对齐 Go v0.20.1 |
| 自动化 | `peapod_diagnostics` 验收诊断（title/text/console/network/navError/httpStatus/injectedEvents） | ✅ 实测 |
| 自动化 | MCP 本机/私网导航警告与免警告名单 | ✅ 已接入 `peapod_start`/`peapod_navigate`/`peapod_status` |
| 日常 | 简体中文 / 繁體中文 / 日本語 / English、system/light/dark 主题 | ✅ 四语言已对齐；语言/主题/缩放/任务默认值/MCP 策略经统一 `Platform.Preferences` 持久化 |
| 日常 | 可折叠配置侧栏（标题栏/面板按钮/左缘拉手/`Ctrl/⌘+B`/运行自动收起、手动状态持久化）与舞台左下角通知 toast | ✅ 0.3.29 实测收起/展开/自动收起/通知关闭 |
| 日常 | 整页设置（外观与语言 / 工作台 / 任务默认选项 / MCP 导航 / 更新），外观实时预览、取消回滚、保存落盘 | ✅ 0.3.29 实测实时主题预览、取消恢复、保存持久化 |
| 日常 | 专业模式页面行可单独/全部折叠，移动端主页面提示，无方案时隐藏方案选择行 | ✅ 与 Go 版对齐 |
| 日常 | 界面缩放 100/125/150 | ✅ 已接入 AwAUI `UIHost.ContentScale`，设置页可实时预览 |
| 日常 | 单实例 | ✅ `AwAppBuilder.UseSingleInstance`（副实例不启动 MCP） |
| 渲染 | `--software` 软件渲染 | ✅ 0.3.29 已含旧 F11 修复；Windows 启动与完整界面渲染烟测通过（默认走 GPU） |

> 平台状态：**Windows** 核心链路已实测（2026-12-29 升级 AwAUI 0.3.29 / Arc 0.3.11 后复测启动、GPU 渲染、侧栏/整页设置交互、MCP、同源双页跟随与验证）；
> **Linux** 仅有旧构建记录，当前版本未复测；**macOS** 尚未真机运行，已接入 AwAUI 原生快照（无屏幕抓取兜底）。
> 详见 [docs/UPDATE-0.3.29.md](docs/UPDATE-0.3.29.md)、[docs/VERIFY-WINDOWS.md](docs/VERIFY-WINDOWS.md) 与 [docs/UPDATE-0.3.16.md](docs/UPDATE-0.3.16.md)。

---

## 文档索引

| 文档 | 内容 |
| --- | --- |
| [docs/SUMMARY.md](docs/SUMMARY.md) | 当前状态、代码结构、已知限制与后续路线 |
| [docs/VERIFY-WINDOWS.md](docs/VERIFY-WINDOWS.md) | Windows 真机验证记录与截图索引 |
| [docs/AWAUI-FIXES.md](docs/AWAUI-FIXES.md) | AwAUI 框架侧剩余缺陷与能力缺口（0.3.29 基线） |
| [docs/FRAMEWORK-NEEDS.md](docs/FRAMEWORK-NEEDS.md) | 5 项框架级改进分析（WebView 视口/网络/快照、更新服务、命令/焦点原语） |
| [docs/UPDATE-0.3.29.md](docs/UPDATE-0.3.29.md) | AwAUI 0.3.29 / Arc 0.3.11 升级、Go 主分支同步与验证记录 |
| [docs/UPDATE-0.3.16.md](docs/UPDATE-0.3.16.md) | AwAUI 0.3.16 / Arc 0.3.7 升级、迁移、验证与升级后分析 |
| [docs/UPDATE-0.2.26.md](docs/UPDATE-0.2.26.md) | AwAUI 0.2.19–0.2.26 更新摘要、Peapod 接入项与验证记录 |
| [docs/GO-ALIGNMENT.md](docs/GO-ALIGNMENT.md) | 对齐 Go 版的功能清单、验证与剩余差距（含 v0.20.1 同步） |
| [docs/SKILL.md](docs/SKILL.md) | 内置 agent skill（`Peapod skill` 直接输出，`--install` 安装） |
| [docs/OPTIMIZATIONS.md](docs/OPTIMIZATIONS.md) | 20 项安全/健壮性/体验优化清单与验证 |
| [docs/UPDATE-0.2.18.md](docs/UPDATE-0.2.18.md) | AwAUI 0.2.18 NuGet 迁移、手写组件胶水与 UI 刷新记录 |
| [docs/PACKAGING-WINDOWS.md](docs/PACKAGING-WINDOWS.md) | Windows 裁剪/单文件发布体积实测与 AOT 说明 |
| [docs/BLOCKERS.md](docs/BLOCKERS.md) | 平台环境、线程模型与已知踩坑记录 |

---

## 项目结构

```
Peapod.net/
├── src/Peapod.Core/          # 与 UI 无关的核心：引擎、同步、导航跟随、录制回放、i18n、MCP、CLI
│   ├── PeapodEngine*.cs      #   任务状态机 + 同步队列 + 导航跟随 + 证据
│   ├── McpServer.cs          #   本机 Streamable-HTTP MCP 端点（JSON-RPC 子集）
│   ├── McpTools.cs           #   11 个 peapod_* 工具与 schema
│   ├── McpShim.cs            #   stdio MCP 桥接（惰性启动 Peapod）
│   ├── Cli.cs                #   mcp / skill / version / help 命令行入口
│   ├── Scripts.cs            #   页面捕获预载 / 锚点解析 / 回放 / 诊断脚本
│   └── I18n.cs               #   zh / zh-Hant / ja / en 文案目录
├── src/Peapod.App/           # AwAUI 桌面宿主
│   ├── Program.cs            #   AwAppBuilder 组合根（AppId + 单实例 + UseWebView + UseDevToolsPanel）
│   ├── PeapodShell/TopBar/SetupPanel/Stage/RecordingsBrowser.cs   # 界面
│   ├── SettingsPage.cs       #   整页设置（导航栏 + 分节内容 + 实时预览 + 固定操作栏）
│   ├── WebViewPageHost.cs    #   IPageHost → WebViewController（线程亲和、加固、预载、原生快照）
│   ├── PlatformCapture.cs    #   原生快照失败时的屏幕抓取兜底：X11 XGetImage / Windows BitBlt
│   └── AppServices.cs        #   引擎 ↔ 平台接线、MCP 生命周期
├── tests/Peapod.Core.Tests/  # Core 单元测试
├── scripts/                  # setup-webview-linux.sh、run-dev.sh
└── docs/                     # 设计、验证与框架问题记录
```

**分层约定**：`Peapod.Core` 不引用任何 UI/WebView 类型，页面能力抽象成 `IPageHost`
（`LoadUrl` / `Reload` / `EvalAsync` / `CaptureAsync` / `ClearSessionAsync`），
因此同步、导航跟随、录制回放都能脱离 GUI 测试；`Peapod.App` 只负责把 WebView 接进这个接口。

---

## 构建与运行

前置：**.NET SDK 11**（项目目标框架为 `net11.0`）。

```sh
# 依赖通过 NuGet 引用（AwAUI 0.3.29 / AwAUI.Arc 0.3.11 / AwAUI.Generators 0.3.29）
dotnet build src/Peapod.App
dotnet test  tests/Peapod.Core.Tests
```

仓库已配置 GitHub Actions CI（`.github/workflows/ci.yml`），在 Windows runner 上执行同样的构建与测试。

Windows 也可以直接双击 / 执行 `run.cmd`（默认使用 `%USERPROFILE%\.dotnet`）。

Linux 需要 WebKitGTK；无 root 时可用脚本解包到本地前缀：

```sh
scripts/setup-webview-linux.sh
scripts/run-dev.sh
```

无图形会话可配合 Xvfb（也可以使用框架统一的 `--software` 软件渲染兜底）：

```sh
Xvfb :99 -screen 0 1600x1000x24 &
DISPLAY=:99 scripts/run-dev.sh
```

### 让 AI agent 驱动它（MCP）

推荐把 Peapod 可执行文件配置为 stdio MCP 服务：命令 = Peapod 可执行文件完整路径，参数 = `["mcp"]`。
桥接在本地回答 `initialize` / `tools/list`，只有第一次真正调用工具时才读取发现文件并按需启动 Peapod，
因此新开 agent 会话不会直接弹出窗口，也不需要在 agent 配置里写随机端口或 token。

安装内置使用说明（SKILL.md，写入 `~/.claude/skills/peapod` 与 `~/.agents/skills/peapod`）：

```sh
"<Peapod 可执行文件>" skill --install
"<Peapod 可执行文件>" skill           # 直接打印
"<Peapod 可执行文件>" --version
```

启动后在 `<用户配置目录>/Peapod/mcp.json` 写入 `{"url","token"}`（仅本用户可读），
端点只监听 `127.0.0.1`，每次运行生成新 token，拒绝跨源请求。

工具：`peapod_status` `peapod_start` `peapod_stop` `peapod_navigate` `peapod_reload`
`peapod_set_sync` `peapod_send_operation` `peapod_replay` `peapod_screenshot` `peapod_verify` `peapod_diagnostics`。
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
- 每页分辨率已保存在配置与录制里，但 AwAUI 0.3.29 仍没有 WebView 视口/设备指标覆盖 API，尚未驱动实际页面视口（G5）。
- AwAUI WebView 0.3.29 仍不支持逐页网络模拟（离线/延迟/带宽）与快照尺寸/后台选项（G9/G11），也没有应用内签名更新器 API（G10）；设置页更新节目前仅提供打开发布页。
- 界面已补齐简体中文 / 繁體中文 / 日本語 / English；自由画布为基础版（拖动/缩放/吸附/适应窗口），暂未实现多选、层级快捷键与画布缩放比例控制。
- Linux 当前版本未复测；macOS 尚未运行。
- 5 项框架级改进建议见 [docs/FRAMEWORK-NEEDS.md](docs/FRAMEWORK-NEEDS.md)。

## License

MIT（与原项目一致）。
