# Windows 真机验证记录

> 最近更新：2026-12-29（AwAUI 0.3.29 NuGet + AwAUI.Arc 0.3.11 + AwAUI.Generators 0.3.29）
> 环境：Windows 11 x64 · .NET SDK 11.0.101 · Edge WebView2 Runtime · GPU D3D11

## 2026-12-29 复测（AwAUI 0.3.29 / Arc 0.3.11）

| 验证项 | 结果 | 备注 |
| --- | --- | --- |
| `dotnet build src/Peapod.App -c Debug` | ✅ 0 warning / 0 error | 含 `AwAUI.Generators` 胶水生成 |
| `dotnet build src/Peapod.App -c Release` | ✅ 0 warning / 0 error | |
| `dotnet test tests/Peapod.Core.Tests` | ✅ 231/231 | 新增 plain 路径/查询变体与语义 URL 跟随回归测试 |
| 整页设置 | ✅ | 五节导航切换、浅色主题实时预览、未保存标记、取消恢复深色、保存落盘 `preferences.json` 并显示「设置已保存」toast |
| 可折叠侧栏 | ✅ | 标题栏按钮收起后舞台占满窗口、左缘拉手显示并点击恢复；CSS 宽度过渡；空闲提示显示 |
| 通知 toast | ✅ | 空 URL 启动错误在舞台左下角显示并可关闭 |
| MCP 自动收起 / 恢复 | ✅ | `peapod_start` 后侧栏自动收起并在舞台工具栏显示紧凑「停止任务」按钮；`peapod_stop` 后自动展开 |
| MCP 双页同源不同路径 | ✅ | `/a.html` 与 `/b.html` 均 `ready` 且保留各自 URL（`inferPlainBases` 修复生效） |
| `peapod_verify` | ✅ | 逐页评估并生成 HTML/JSON 报告与截图，正确标记跨页差异 |
| GPU ClearType / 字体回退 | ✅ | 0.3.29 包含 #228 与 0.3.28 字体回退修复，界面渲染正常（未做子像素专项测量） |
| `--software` / Linux / macOS | ⚠️ | 本轮未重跑软件渲染与 Linux/macOS 真机 |

## 2026-12-21 复测（AwAUI 0.2.26）

| 验证项 | 结果 | 备注 |
| --- | --- | --- |
| `dotnet build src/Peapod.App` | ✅ 0 warning / 0 error | `AwAUI.Generators` 生成 5 个 `*.Props.g.cs` |
| `dotnet test tests/Peapod.Core.Tests` | ✅ 147/147 | Core 层 |
| 启动 + MCP | ✅ | `initialize` → `peapod_start`（本地双页）→ `peapod_screenshot` → `peapod_stop`，stderr 无输出 |
| 原生快照 | ✅ | `peapod_screenshot` 返回 1588×1119（150% DPI）、14,611 字节 PNG（`WebViewController.CaptureSnapshotAsync` 路径） |
| 舞台 WebView 尺寸 | ✅ | 桌面模式容器补 `display:flex`，修复 WebView 高度塌陷为 1×1 |
| 单实例 | ✅ | 主实例运行时启动副实例，副实例 5 秒内退出码 0，主实例保持运行 |
| 界面缩放 / 偏好落盘 | ⚠️ 待人工点选确认 | 已接入 `UIHost.ContentScale` 与 `DesktopServices.Preferences`，本次仅构建验证 |

## 当前验证结论（2026-12-15 基线）

| 验证项 | 结果 | 备注 |
| --- | --- | --- |
| `dotnet build src/Peapod.App` | ✅ 0 warning / 0 error | Debug / net11.0 |
| `dotnet test tests/Peapod.Core.Tests` | ✅ 147/147 | Core 层 |
| idle 界面渲染（theme / 顶栏 / 设置面板 / 舞台） | ✅ | 截图确认；启动/停止按钮固定在左侧底部 |
| 双页启动（mobile，本地两个站点） | ✅ | p1/p2 均 `ready`，标题/正文正确 |
| 导航跟随 | ✅ | 主页面移动后跟随页按变体基址跟随 |
| `peapod_diagnostics` | ✅ | `httpStatus` 正常；404 返回真实 `httpStatus: 404` |
| 404 导航错误归类 | ✅ | `HTTP_INVALID_SERVER_RESPONSE`（Code 8），不再 `UNKNOWN` |
| 共享存储 `shareStorage: true` | ✅ | 两页共用 profile 均 `ready` |
| `peapod_send_operation` 点击回放 | ✅ | MCP 回放路径正常 |
| 内嵌 DevTools / 主题三态 / 最小化还原 / 高 DPI | ✅（历史验证） | 见截图 01–12 |
| 批量截图/录制/录制浏览器/HTML 报告 | ⚠️ | 核心录制链路历史实测；浏览器/报告/回放端到端覆盖有限 |
| `--software` 软件渲染 | ⚠️ | 可启动，但完整界面帧渲染有框架 NRE（F11） |
| Linux 当前版本 | ⚠️ | 未复测 |
| macOS | ❌ | 未运行；已接入原生快照，无屏幕抓取兜底 |

## 关键证据

- 双页 MCP 启动：`peapod_start` → `peapod_status` 两页 `ready`。
- 404 诊断：`httpStatus: 404`，`navError = { code: 8, name: "HTTP_INVALID_SERVER_RESPONSE" }`。
- 共享存储：`peapod_start { shareStorage: true }` → 两页 `ready`。
- 运行期优化后的界面：左侧设置区可滚动，底部固定显示“开始任务/停止任务”；
  移动模式两页并排展示，桌面前台/后台切换正常。

## 截图索引（`docs/images/verify/`）

| 文件 | 说明 |
| --- | --- |
| `01-idle-system-theme.png` – `04-theme-system.png` | 主题跟随系统 / 浅色 / 深色循环 |
| `05-mobile-two-pages.png` | 移动模式双页同屏 |
| `06-follow-before-complete.png` | 主页面导航中、跟随页已开始跟随 |
| `07-follow-complete.png` | 导航完成后两页一致 |
| `08-sync-click.png` | 真实点击后两页计数同步 |
| `09-recording.png` | 操作录制状态 |
| `10-devtools.png` | `--devtools` 内嵌 DevTools |
| `11-restore-after-minimize.png` | 最小化后还原 |
| `12-final-layout.png` | 早期布局整理结果 |
| `13-trimmed-publish.png` | 裁剪 + 单文件发布启动界面 |

## 复现方式（MCP 驱动）

启动后从 `<APPDATA>/Peapod/mcp.json` 读取 `url` 与 `token`，向 `/mcp/` 发送 JSON-RPC：
`peapod_start`（或 `peapod_status` / `peapod_diagnostics` / `peapod_navigate` / `peapod_send_operation` / `peapod_stop`）。
本地验证可用任意静态站点，分别映射到不同端口模拟页面变体。

## 支持声明

> **Preview**：Windows 核心链路已实测，但项目整体仍处于预览状态；软件渲染、Linux/macOS、
> IME/无障碍/多显示器/打包分发等仍存在未验证或未完成项，不应视为稳定版。
