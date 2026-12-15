# Windows 真机验证记录

> 最近更新：2026-12-15（AwAUI 0.2.18 NuGet + Arc 0.1.9 + 手写组件胶水）
> 环境：Windows 11 x64 · .NET SDK 11.0.101 · Edge WebView2 Runtime · GPU D3D11

## 当前验证结论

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
| macOS | ❌ | 未运行；无 darwin 截图兜底 |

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
