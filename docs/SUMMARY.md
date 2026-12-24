# Peapod（AwAUI / .NET 版）总览

> ⚠️ **Preview**：项目仍在快速迭代，界面、功能、数据格式和架构都可能发生较大调整。
> 最后更新：2026-12-25 ｜ 目标平台：Windows / macOS / Linux ｜ 原版：[JiChao99/peapod](https://github.com/JiChao99/peapod)

## 1. 项目是什么

把 Go + MyGo 版 Peapod（同窗口打开 1–10 个页面，主页面操作实时重放到所有同步页）重写到
**C# + AwAUI**：

- `Peapod.Core`：与 UI 无关的核心逻辑（任务状态机、同步队列、导航跟随、录制/回放、MCP、诊断）。
- `Peapod.App`：AwAUI 桌面宿主（窗口、设置面板、页面舞台、录制浏览器、截图兜底）。

## 2. 当前状态

| 维度 | 状态 |
| --- | --- |
| 构建 | ✅ `dotnet build src/Peapod.App` 0 warning / 0 error |
| 单测 | ✅ Core 226/226（含新增 MCP HTTP 集成测试） |
| Windows 桌面 | ✅ 核心链路实测：双页渲染、导航跟随、操作同步、共享存储、MCP、诊断、主题；0.3.16 升级后复测启动、GPU/软件渲染、UA、原生快照与验证 |
| Linux 桌面 | ⚠️ 旧构建验证过，当前版本未复测（0.3.16 已改用 WebView.Desktop 运行期后端选择） |
| macOS 桌面 | ❌ 未运行；已接入 AwAUI 原生快照（无屏幕抓取兜底） |
| 共享存储 | ✅ 已实测（AwAUI environment 复用） |
| 软件渲染 `--software` | ✅ 0.3.16 已修复旧 F11；Windows 启动与完整界面渲染烟测通过 |
| 界面缩放 100/125/150 | ✅ 已接入 `UIHost.ContentScale`（AwAUI 0.2.20+）；待人工点选确认 |
| 截图 | ✅ 原生 `WebViewController.CaptureSnapshotAsync` 优先，屏幕抓取兜底；配置分辨率仍未驱动实际视口 |
| 外观设置 | ✅ 语言 / 主题 / 缩放 / 任务默认值 / MCP 警告策略经 `AwAUI.Platform.DesktopServices.Preferences` 持久化 |
| 单实例 | ✅ `AwAppBuilder.UseSingleInstance`（副实例转发参数后退出，不启动 MCP） |
| 同步控制 | ✅ 同步节奏（0/100/250/500 ms）、仅主页面可操作、每页 JS 注入 |
| 设置与变体 | ✅ 批量添加、复制页面、运行中改 URL、配置方案、最近任务、自由画布、整张画布截图 |
| 验证与证据 | ✅ 验证/自然语言断言、`peapod_verify`、页面差异、流程时间线、证据面板、录制弹窗捕获 |
| 自动化 | ✅ MCP 本机/私网导航警告与免警告名单、MCP 活动日志、`Peapod mcp` 惰性 stdio 桥接、`Peapod skill --install` |
| 语言 | ✅ 简体中文 / 繁體中文 / 日本語 / English（与 Go v0.20.1 对齐） |

## 3. 技术栈与版本

| 组件 | 版本 / 方式 |
| --- | --- |
| `AwAUI` | NuGet `0.3.16`（含 0.3 组合根、Win32 UA、WebView.Desktop 运行期后端选择、渲染/性能修复） |
| `AwAUI.Arc` | NuGet `0.3.7` |
| `AwAUI.Generators` | NuGet `0.3.16` 分析器（`PrivateAssets="all"`） |
| 运行时 | .NET SDK 11 / `net11.0` |
| WebView | `AwAUI.WebView.Desktop 0.3.16`：Windows WebView2 / Linux WebKitGTK / macOS WKWebView |
| 组件胶水 | `AwAUI.Generators` 为 5 个 partial 组件生成 `PropsEqual`；`PeapodShell` 自定义 `AdoptProps` 维护引擎事件订阅 |

框架全部通过 NuGet 引用，仓库不再依赖 `vendor/` 源码。

## 4. 目录结构

```text
src/Peapod.Core/    # 引擎、同步、导航跟随、录制回放、i18n、MCP、脚本
src/Peapod.App/     # AwAUI 桌面宿主与界面
tests/Peapod.Core.Tests/
scripts/            # Linux WebKitGTK 本地安装与开发启动脚本
docs/               # 状态、验证、框架问题、发布说明
```

## 5. 最近完成的关键工作

- 升级到 AwAUI `0.3.16` + AwAUI.Arc `0.3.7`，接入 `AwAUI.Generators` 自动生成组件 `PropsEqual` 胶水；此前 0.2.26 升级记录见 `UPDATE-0.2.26.md`。
- 接入 WebView 原生快照（`CaptureSnapshotAsync`），屏幕抓取只作为回退；修复桌面模式 WebView 容器高度塌陷。
- 实现界面缩放 100/125/150（`UIHost.SetContentScale`），并用 `PreferencesStore` 持久化语言/主题/缩放。
- 启用单实例（`UseAppId` + `UseSingleInstance`），把 `AppServices` 创建延后到 `Application.Initialize()`，副实例不启动 MCP。
- Windows GPU 窗口启用 `TextAntialiasing = Auto`（双源混合 LCD 子像素文字）。
- 应用侧运行期优化：合并 UI 刷新、单次持锁快照、`input`/`scroll` 按帧合并、去掉导航等待泄漏、
  固定启动/停止操作栏、录制列表缓存。

详细记录见 [`UPDATE-0.2.26.md`](UPDATE-0.2.26.md)、[`GO-ALIGNMENT.md`](GO-ALIGNMENT.md) 与 [`UPDATE-0.2.18.md`](UPDATE-0.2.18.md)。

### 2026-12-25：升级 AwAUI 0.3.16 / Arc 0.3.7

- 删除过时 API 与平台条件 WebView 注册，改用 `UseWebView()`、`UseDevToolsPanel()` 与 `Run<PeapodApplication>`。
- 升级后验证：Debug/Release 构建 0 warning / 0 error；226/226 单测；真实 MCP 双页烟测中 Win32 自定义 UA 生效、
  原生快照/验证/停止正常；GPU 与 `--software` 界面烟测通过。详见 [`UPDATE-0.3.16.md`](UPDATE-0.3.16.md)。

### 2026-12-24：同步 Go v0.20.1

- CLI：`Peapod mcp`（本地工具发现 + 首次工具调用才启动应用）、`Peapod skill [--install]`、`--version/help`。
- 单页工作流（1–10 页）、模板查询参数变体/URL 迁移、回放队列等待与失败页统计、设置行折叠、移动端提示。
- 四语言界面补齐；详见 [`GO-ALIGNMENT.md`](GO-ALIGNMENT.md) 第 3 轮。
- 20 项优化分批落地（跨源捕获/跟随页弹窗/共享 profile、数据与存储硬化、MCP 参数校验、
  录制浏览器与面板刷新、资源释放、画布边界与 CI）；详见 [`OPTIMIZATIONS.md`](OPTIMIZATIONS.md)。

## 6. 已知限制

- 项目处于 Preview，接口和功能仍可能大改。
- 每页配置分辨率尚未驱动实际 WebView 视口（AwAUI 0.3.16 仍无设备指标覆盖 API）；逐页网络模拟与应用内签名更新器 API 仍缺失。
- Linux 当前版本未复测；macOS 未运行。
- Windows GPU ClearType 修复（AwAUI #228）与 0.3.17 尚未进入 NuGet 0.3.16，待后续发布评估。
- 录制记录浏览器 / HTML 报告 / 回放端到端覆盖仍有限。
- 裁剪发布下 MCP 仍受反射式 JSON 序列化限制（见 `PACKAGING-WINDOWS.md`）。

## 7. 后续路线

1. 应用侧：补齐未端到端验证的回放/HTML 报告/批量截图/录制浏览器，排查同源不同路径初始导航跟随问题，评估统一 `Platform` 服务与 `AwAUI.Desktop.App` 单包引用；每页分辨率与视口应用（依赖框架 G5）。
2. 框架侧：关注 0.3.17+ 发布（GPU ClearType #228 等），以及 WebView 视口覆盖、网络条件、截图尺寸/最近帧与应用内更新器等高优需求。
3. 平台侧：Linux 当前版本复测，macOS 首次运行验证。
