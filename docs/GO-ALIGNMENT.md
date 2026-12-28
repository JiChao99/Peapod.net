# Go 版对齐迭代记录（第 2 轮，2026-12-21）

本轮按“当前 AwAUI 0.2.26 + AwA.Arc 0.1.17 能支持”的范围，继续把 Go + MyGo 版 Peapod 的功能迁移到 `.NET / AwAUI` 版，分批提交（不 push）。

## 已完成功能（21 项）

### 批次 1：设置与同步

1. **同步节奏**：`syncDelayMs` / `SyncDelay` 支持即时、100、250、500 ms；`OperationQueue` 合并连续 input/scroll 尾部并按间隔节流，离散操作立即出队。
2. **仅允许操作主页面**：`PrimaryOnly` 开关、MCP `primaryOnly`；跟随页注入 `PrimaryOnlyGuard` 拦截可信用户输入并显示只读提示，同步回放与自动化不受影响。
3. **每页 JS 注入**：`injectJS`（最多 64 KiB）在文档开始执行，提供 `window.peapod.emit(name, payload)` 事件桥；`peapod_diagnostics` 返回 `injectedEvents`（限流 + 每页 50 条环形缓冲）。
4. **批量添加 URL**：每行一个 URL，空白默认行替换 / 否则追加，最多 10 页；自动按 locale 或 host/path 命名并去重，全部校验通过才写入。
5. **复制页面**：克隆 URL、变量、注入脚本与分辨率，插入到源行之后并追加“副本”后缀。
6. **运行中修改 URL**：页面卡片可展开详情，在当前页面内跳转并保留会话/Cookie。

### 批次 2：验证与证据

7. **验证检查引擎**：支持 text / dom / url / http / console，最多 5 条，按页等待条件、评估 PASS/FAIL、跨页差异、截图与本地 HTML/JSON 报告（`Pictures/Peapod/verifications`）。
8. **自然语言断言**：中英文解析（包含/不包含/等于、URL、HTTP 状态、Console 无错误、元素可见/存在），支持 `而且`/`并且`/分号/换行分句。
9. **MCP `peapod_verify`**：新增第 11 个 MCP 工具，与面板验证共用同一引擎。
10. **页面差异**：按标题、规范化正文行和截图对比主页面，高亮新增/变化行，支持“只看有差异”。
11. **流程时间线**：实时记录操作与主导航步骤、每页 URL/状态/同步/偏离信息，并关联录制步骤截图。
12. **证据面板**：合并截图批次、录制会话与验证报告，按时间倒序展示。

### 批次 3：录制弹窗、方案与设置

13. **录制弹窗捕获**：`CapturePreload` 包装原生 `alert/confirm/prompt`（回放时返回默认答案避免阻塞），录制任务额外注入 DOM 弹窗/浮动提示 `MutationObserver`；写入 `dialogs.jsonl` 与 `dialogs/` 截图。
14. **录制浏览器增强**：加载 `dialogs.jsonl`，在步骤旁展示弹窗类型、页面、文本与截图，HTML 报告同步内嵌。
15. **配置方案**：保存/载入/删除命名方案到 `Pictures/Peapod/profiles`（页面、模板、视图模式、UA、开关、同步节奏、注入脚本、自由画布布局），原子写入并校验不可信输入。
16. **最近任务**：启动时记录最近 3 个任务到 `Pictures/Peapod/recent-tasks.json`，首页一键恢复（去重、剥离注入脚本）。
17. **MCP 导航警告**：对 localhost / 回环 / 私网 / 链路本地 / mDNS / 共享地址 / 广播 / 组播地址返回 `warnings`，只警告不阻断；支持免警告主机/IP 名单。
18. **设置对话框**：Arc `Tabs` + `Input`/`Textarea`/`Select`/`Switch`/`SegmentedControl`，包含外观、任务默认值、MCP 导航警告策略，通过 `PreferencesStore` 持久化。

### 批次 4：自由画布与 MCP 观测

19. **自由画布**：第三种视图模式 `free`；默认网格布局，支持拖动标题栏、按比例缩放右下角、吸附对齐与参考线、一键适应窗口；布局写入配置与方案。
20. **整张画布截图**：按自由画布排列合成 `canvas.png`，每页带标题栏；抓取失败时绘制带页面名称的占位图。
21. **MCP 活动日志**：记录最近 20 次 MCP 工具调用（时间、工具名、成功/失败、摘要），在左侧面板展示最近 5 条。

## 验证

- `dotnet build src/Peapod.App`：0 warning / 0 error。
- `dotnet test tests/Peapod.Core.Tests`：183/183 通过。
- Windows MCP 烟雾：`viewMode:"free"` + `syncDelayMs:0` + `diagnostics:true` 启动双页 → `peapod_status` 两页 `ready` → `peapod_verify` PASS → `peapod_status` 含 `warnings` → `peapod_stop`，stderr 无输出。

## 第 3 轮：同步 Go v0.20.1（2026-12-24）

1. **CLI 与内置 agent skill**：`Peapod mcp`、`Peapod skill` / `skill --install`、`--version/help`；`docs/SKILL.md` 作为嵌入资源随可执行文件发布。
2. **惰性 stdio MCP 桥接**：本地回答 `initialize` / `tools/list` / `ping`，只在第一次 `tools/call` 时读取 `mcp.json`、按需启动 Peapod（单实例启动锁）并转发到本机 HTTP 端点；发现文件只接受回环 URL 并原子写入。
3. **单页工作流（1–10 页）**：面板/方案/最近任务/MCP 均允许 1 页，移除页面保留下限由 2 降到 1；单页提示与文案同步。
4. **模板查询参数变体与 URL 迁移**：`https://{host}/?lang={lang}` 等查询模板可用于初始 URL 与导航跟随；已有完整 URL 在输入模板时自动迁移为变量 + 路径，模板模式下在路径框填写完整网址会给出本地化错误。
5. **回放完成语义**：结束前等待所有合格页面的在途/排队操作执行完（含队列在途计数），统计被回放暂停的失败页并在状态与通知中提示；`peapod_status.replay` 增加 `failed`。
6. **设置面板折叠与移动端提示**：专业模式页面行可单独/全部折叠并显示摘要；移动模式显示“主页面操作同步、跟随页不驱动同步”的提示。
7. **四语言界面**：补齐繁體中文与日本語目录（与 Go 版对齐），支持 `zh-TW`/`zh-Hant`/`zh-Hans`/`ja-JP` 等语言别名归一。
8. **MCP 服务端硬化（同步前置）**：鉴权先于方法路由、GET 探活返回 400（兼容桥接探活），请求体上限 1 MiB，严格校对本机跨源 Origin，JSON-RPC id 完整保留且错误参数返回 -32602。

验证：`dotnet build src/Peapod.App` 0 warning / 0 error；`dotnet test tests/Peapod.Core.Tests` 203/203 通过；CLI 烟雾验证 `--version`、`help`、`skill`、`mcp` 本地 `initialize`/`tools/list` 输出。

## 第 4 轮：升级 AwAUI 0.3.16（2026-12-25）

- 框架升级：AwAUI 0.2.26 → 0.3.16，AwAUI.Arc 0.1.17 → 0.3.7；WebView 改用 `AwAUI.WebView.Desktop` 运行期后端选择与 `.UseWebView()`。
- 组合根改用 `.UseDevToolsPanel()` / `Run<PeapodApplication>`，删除过时 API 与平台条件 WebView 注册。
- 已验证：Win32 自定义 User-Agent 生效、原生快照、验证、GPU 与 `--software` 界面渲染、MCP 惰性启停；详见 `UPDATE-0.3.16.md`。

## 第 5 轮：升级 AwAUI 0.3.29 / Arc 0.3.11 + 同步 Go 主分支（2026-12-29）

1. **框架升级**：AwAUI 0.3.16 → 0.3.29，AwAUI.Arc 0.3.7 → 0.3.11，接入 `Platform.Get<IAppearancePreference>()` / `Platform.Preferences` 与 Arc `CopyButton`，GPU ClearType、字体回退、D3D11/Win32 修复随新版生效。
2. **可折叠侧栏**：标题栏开关 + 面板按钮 + 左缘拉手、`Ctrl/⌘+B`、`workspace.sidebarCollapsed` 手动状态持久化、`workspace.autoCollapseSidebar` 运行时自动收起/结束恢复、舞台紧凑停止/取消按钮、空闲收起提示、舞台左下角通知 toast、最近任务紧凑单行与 Tooltip、无方案时隐藏方案选择行。
3. **整页设置**：设置模态改为标题栏下整页覆盖层，左侧五节导航（外观与语言 / 工作台 / 任务默认选项 / MCP 导航 / 更新）；外观实时预览、取消回滚、保存落盘、恢复默认、未保存标记、`Esc` / `Ctrl/⌘+S` 快捷键；工作台自动收起开关与键帽说明；更新页打开发布页（G10 仍待框架）。
4. **导航跟随语义补齐**：移植 Go v0.20.1 的 `inferPlainBases`（同源首段路径变体 + 查询参数变体）与 `sameFollowURL` / `sameFollowURLNormalized` 语义 URL 比较，修复同源不同路径双页初始导航被错误映射到主页面路径的旧问题。
5. **四语言新文案**：设置页、侧栏、面板标题、关闭提示与更新页补齐 zh / zh-Hant / ja / en。

验证：`dotnet build src/Peapod.App`（Debug/Release）0 warning / 0 error；`dotnet test tests/Peapod.Core.Tests` 231/231 通过；Windows 界面与 MCP 烟测见 `UPDATE-0.3.29.md`。

## 仍待处理 / AwAUI 暂不支持

- **每页分辨率驱动实际视口**：AwAUI 0.3.29 WebView 仍没有设备指标覆盖 API（G5），配置分辨率仍只保存/录制。
- **逐页网络模拟**（离线/延迟/带宽）：AwAUI 0.3.29 WebView 没有对应 API，Go 版 Windows WebView2 的该能力暂无法对齐（G9）。
- **应用内签名更新检查**：Go 版依赖 MyGo updater；AwAUI 0.3.29 没有对应签名更新器 API，暂未实现（G10）；设置页目前仅提供打开发布页。
- **配置分辨率/最近帧截图**：0.3.29 `CaptureSnapshotAsync` 仍仅有当前视图 PNG/位图，窗口最小化/隐藏时可能超时（G11）。
- **窗口级命令/快捷键与覆盖层焦点原语**：本轮在应用层手写 `PreviewKeyDown`、`inert`/`aria-hidden`/`pointer-events`，建议框架化（见 `FRAMEWORK-NEEDS.md` 第 5 项）。
- **自由画布细节**：当前支持拖动/缩放/吸附/适应窗口，尚未实现多选、层级快捷键、画布缩放比例控制与更细的对齐吸附。
- **其他**：Linux / macOS 0.3.29 真机仍未复测；5 项框架级改进建议见 `FRAMEWORK-NEEDS.md`。
