# Peapod（AwAUI / .NET 版）总览

> ⚠️ **Preview**：项目仍在快速迭代，界面、功能、数据格式和架构都可能发生较大调整。
> 最后更新：2026-12-14 ｜ 目标平台：Windows / macOS / Linux ｜ 原版：[JiChao99/peapod](https://github.com/JiChao99/peapod)

## 1. 项目是什么

把 Go + MyGo 版 Peapod（同窗口打开 2–10 个页面，主页面操作实时重放到所有同步页）重写到
**C# + AwAUI**：

- `Peapod.Core`：与 UI 无关的核心逻辑（任务状态机、同步队列、导航跟随、录制/回放、MCP、诊断）。
- `Peapod.App`：AwAUI 桌面宿主（窗口、设置面板、页面舞台、录制浏览器、截图兜底）。

## 2. 当前状态

| 维度 | 状态 |
| --- | --- |
| 构建 | ✅ `dotnet build src/Peapod.App` 0 warning / 0 error |
| 单测 | ✅ Core 147/147 |
| Windows 桌面 | ✅ 核心链路实测：双页渲染、导航跟随、操作同步、共享存储、MCP、诊断、主题 |
| Linux 桌面 | ⚠️ 旧构建验证过，当前版本未复测 |
| macOS 桌面 | ❌ 未运行；截图兜底尚未实现 |
| 共享存储 | ✅ 已实测（AwAUI environment 复用） |
| 软件渲染 `--software` | ⚠️ 可启动，但完整界面帧渲染仍有框架异常（F11） |
| 界面缩放 100/125/150 | ❌ 未实现（依赖框架 UI 缩放） |

## 3. 技术栈与版本

| 组件 | 版本 / 方式 |
| --- | --- |
| `AwAUI` | NuGet `0.2.18`（含 `#32` 原生快照、`#33` origin 规范化） |
| `AwAUI.Arc` | NuGet `0.1.9` |
| 运行时 | .NET SDK 11 / `net11.0` |
| WebView | Windows WebView2 / Linux WebKitGTK / macOS WKWebView |
| 组件胶水 | 不使用 `AwAUI.Generators`（无 NuGet 包）；5 个手写组件显式实现 `PropsEqual` / `AdoptProps` |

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

- 从 vendor 源码迁移到 NuGet：AwAUI `0.2.18` + AwAUI.Arc `0.1.9`，移除生成器依赖，手写组件 Props 胶水。
- UI 刷新：Arc 自定义标题栏、Compact 密度、基础/专业模式、Field/Tooltip/NumberField/ScrollArea 等。
- 应用侧运行期优化：合并 UI 刷新、单次持锁快照、`input`/`scroll` 按帧合并、去掉导航等待泄漏、
  固定启动/停止操作栏、录制列表缓存。
- F1 origin 规范化与 F6 原生快照已由 AwAUI 0.2.16 发布。
- 清理历史补丁与过期文档，统一为当前状态说明。

详细记录见 [`UPDATE-0.2.18.md`](UPDATE-0.2.18.md)。

## 6. 已知限制

- 项目处于 Preview，接口和功能仍可能大改。
- 界面缩放、--software 软件渲染、Peapod 接入原生快照 API、每页分辨率驱动实际视口尚未完成。
- Linux 当前版本未复测；macOS 未运行。
- 录制记录浏览器 / HTML 报告 / 回放端到端覆盖仍有限。
- 裁剪发布下 MCP 仍受反射式 JSON 序列化限制（见 `PACKAGING-WINDOWS.md`）。

## 7. 后续路线

1. 应用侧：补齐未端到端验证的回放/HTML 报告/批量截图/录制浏览器，完善每页分辨率与视口应用。
2. 框架侧：软件渲染与渲染稳定性（F11）、UI 全局缩放（F8）、组件胶水生成器的 NuGet 分发。
3. 平台侧：Linux 当前版本复测，macOS 首次运行与截图兜底。
