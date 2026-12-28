# AwAUI 0.3.29 / Arc 0.3.11 升级与 Go 同步记录（2026-12-29）

## 升级内容

- `AwAUI` / `AwAUI.Generators` / 桌面与 WebView 包：`0.3.16` → **`0.3.29`**
- `AwAUI.Arc` / `AwAUI.Arc.Core` / `AwAUI.Arc.Themes.Corners` / `AwAUI.Arc.Fonts`：`0.3.7` → **`0.3.11`**
- 0.3.17–0.3.29 中小版本主要带来：
  - **渲染/文本/性能**：Windows GPU 双源混合 LCD ClearType（#228）真正生效；SSD/局部重绘、Metal/D3D11 互操作、Win32 无边框窗口最大化 DPI/命中测试（#289/#290/#296）、ZWJ 连字（#283）、字体回退与 `CurrentUICulture` 动态读取（0.3.28）等修复。
  - **输入/无障碍/平台**：`AriaHidden`/`AriaDisabled` 强类型属性（0.3.17）、焦点/滚轮平滑滚动（0.3.26）、`ExcludeFromCapture`（0.3.26）、`Platform.Get<T>` 与统一平台服务完善、`Window.Icon` / `Platform.AutoStart`（0.3.23）、`Window.Content` 热切换与 `UIHost.Unmount`（0.3.25）。
  - **WebView**：自定义协议多值头/请求体/流式响应/取消（#251，0.3.24）、运行时可用性预检 `CheckAvailability`（0.3.26）、PostWebMessage 零分配（#259，0.3.25）等。
  - **Arc 0.3.8–0.3.11**：全库性能优化（505 个组件）、`Scrollbar` 主题化、`VirtualizingList`、`Sidebar` 增强、`CopyButton`、`StatusDot`、AI/ERP/PDF/本地化等；Peapod 直接受益于既有 `Select` / `Switch` / `Tooltip` / `ScrollArea` / `SegmentedControl` 的修复与性能提升。
- 本轮实际接入的新框架能力：
  - 用 `AriaHidden` + HTML `inert` + `pointer-events:none` 冻结整页设置覆盖层下的工作区（保留运行中的 WebView 与引擎状态）。
  - 系统深浅外观改用 0.3 统一服务 `Platform.Get<IAppearancePreference>()`（保留旧 `GetFeature` 兜底）；偏好读写经 `Platform.Preferences` 解析（保留 `DesktopServices` 兜底与同一配置文件）。
  - TitleBar 的 MCP 指示接入 Arc 0.3.11 `CopyButton`（带复制反馈），并移除顶栏内联语言/主题/缩放控件，迁入整页设置。
  - Windows GPU `TextAntialiasing = Auto` 在 0.3.29 中已包含 ClearType 修复。

## 同步 Go 版主分支（v0.20.1 之后）

### 1. 可折叠配置侧栏（Go 6198098 / PR #53）

- 标题栏侧栏开关 + 面板内收起按钮 + 左侧边缘拉手；宽度使用 CSS 过渡（280ms，Arc 标准缓动）驱动舞台重新布局。
- `Ctrl/⌘+B` 切换侧栏；手动收起状态经 `workspace.sidebarCollapsed` 持久化，跨启动记住。
- 任务开始时按 `workspace.autoCollapseSidebar` 自动收起，结束后仅当由自动收起触发时恢复；不会覆盖用户手动收起。
- 侧栏收起时舞台工具栏显示紧凑的「停止任务 / 取消」按钮；空闲舞台提示「配置栏已收起」。
- 通知从侧栏底部移到舞台左下角浮动 toast，带图标与关闭按钮；设置页打开时隐藏。
- 最近任务改为单行紧凑卡片（标题 + 模式/页数 + 箭头），完整标题/元信息/首个 URL 放入 Tooltip。
- 无已保存方案时隐藏方案选择/载入/删除行，仅保留「命名并保存」一行；基础/专业模式与批量添加按钮保持 Go 版布局。
- 新增四语言文案（简体/繁體/日本語/English）覆盖设置页、侧栏、面板标题与更新页。

### 2. 整页设置视图（Go 6198098）

- 设置从模态弹窗改为标题栏下的整页覆盖层，左侧偏好导航（外观与语言 / 工作台 / 任务默认选项 / MCP 导航 / 更新，窄宽度自动折叠为图标栏），右侧分节内容 + 固定底部操作栏。
- 外观（语言 / 主题 / 缩放）实时预览并同步到引擎与 UI；取消或返回工作台恢复已保存值；仅在保存时写入偏好。
- 主题选择使用三张缩略预览卡片（跟随系统 / 浅色 / 深色），缩放使用分段控件；底部提供恢复默认、取消/关闭、保存与未保存标记；`Esc` 取消，`Ctrl/⌘+S` 保存（有改动时）。
- 工作台节包含自动收起开关与 `Ctrl/⌘+B` 键帽说明；MCP 节包含警告开关与每行一个主机的 allowlist；任务默认值节包含视图模式、同步节奏、共享存储、仅主页面、录制与验收诊断。
- 更新节显示当前版本（`0.20.1`）并提供「打开发布页」按钮（通过 `Platform.Launcher` 打开 GitHub Release；应用内签名 updater 仍待框架支持）。

### 3. 补齐 Go v0.20.1 遗漏的导航跟随语义

- 新增 `NavFollow.InferPlainBases`：同源但首段路径不同的普通模式页面保留各自首段路径变体，查询参数值不同的键保留每页查询变体；`BuildRequest` 与 MCP `peapod_start` 均接入。
- 新增 `NavFollow.SameFollowUrl` / `SameFollowUrlNormalized`：按文档语义比较 URL（忽略查询参数顺序、保留同键多值顺序、畸形查询仅接受原文相等、偏离判断容忍尾斜杠），替换跟随目标/重定向/导航等待中的字符串相等判断。
- 修复此前 `UPDATE-0.3.16.md` 记录的同源不同路径双页问题（`/a.html` 与 `/b.html` 初始导航时跟随页被映射回主页面路径）；新增 5 项 Core 回归测试（共 231 项）。

## 验证

- `dotnet build src/Peapod.App -c Debug`：0 warning / 0 error。
- `dotnet build src/Peapod.App -c Release`：0 warning / 0 error。
- `dotnet test tests/Peapod.Core.Tests`：**231/231** 通过。
- Windows 桌面交互烟测（真实窗口截图确认）：
  - 默认工作台布局（侧栏标题/配置模式/最近任务紧凑行/页面卡片/顶栏状态与 MCP CopyButton）正常；
  - 标题栏设置入口进入整页设置，五个分节切换正常；切换浅色主题即时预览并出现未保存标记，取消后恢复深色；保存后写入 `preferences.json` 并弹出「设置已保存」toast；
  - 侧栏收起后舞台占满窗口、左缘出现展开拉手、空闲提示显示；点击拉手可恢复；`Ctrl/⌘+B` 快捷键路径已接入；
  - 错误启动（空 URL）时左下角浮动 toast 出现并可关闭；
  - MCP `peapod_start` 启动后侧栏按默认设置自动收起并在舞台工具栏显示紧凑「停止任务」按钮，`peapod_stop` 后自动展开。
- Windows MCP 烟测：`initialize` → `peapod_start`（本地同源 `/a.html` 与 `/b.html`，自定义 UA）→ `peapod_status` 两页均 `ready` 且 URL 保留各自路径（验证同源跟随修复）→ `peapod_verify` 生成逐页报告并正确标记跨页差异 → `peapod_stop` 回到 `idle`。

## 升级后分析

### 新版本直接带来的改善

1. Windows GPU ClearType 修复已进入 NuGet 0.3.29，`TextAntialiasing = Auto` 在 D3D11 路径下生效；D3D11/Win32 窗口与互操作修复一并收录。
2. 0.3.28 字体回退修复改善非中文系统下的 CJK 显式字体族匹配，文本排版更稳定。
3. Arc 0.3.11 的组件性能与修复（Select/Switch/Tooltip 等）直接提升设置页与侧栏交互；`CopyButton` 提供了新的可复用交互组件。

### 仍待框架支持

见 [`FRAMEWORK-NEEDS.md`](FRAMEWORK-NEEDS.md) 的 5 项框架级分析与 [`AWAUI-FIXES.md`](AWAUI-FIXES.md) 的 G5/G9/G10/G11 缺口表。Linux / macOS 本轮仍未真机复测。
