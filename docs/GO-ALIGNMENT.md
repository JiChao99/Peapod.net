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

## 仍待处理 / AwAUI 暂不支持

- **Win32 WebView2 UserAgent**：AwAUI 0.2.26 仍未在 Windows 应用 `WebViewCreationOptions.UserAgent`（0.3.0-preview.2 #145 才修复，见 `AWAUI-FIXES.md` G4）。
- **每页分辨率驱动实际视口**：AwAUI WebView 没有设备指标覆盖 API（G5），配置分辨率仍只保存/录制。
- **逐页网络模拟**（离线/延迟/带宽）：AwAUI WebView 0.2.26 没有对应 API，Go 版 Windows WebView2 的该能力暂无法对齐。
- **多语言扩展**：当前界面仅 zh / en；Go 版还支持 zh-TW / ja，待补齐完整翻译。
- **应用内签名更新检查**：Go 版依赖 MyGo updater；AwAUI 0.2.26 没有对应签名更新器 API，暂未实现。
- **自由画布细节**：当前支持拖动/缩放/吸附/适应窗口，尚未实现多选、层级快捷键、画布缩放比例控制与更细的对齐吸附。
- **既有框架限制**：`--software` 渲染（F11）、Linux teardown（F9）、WebKitGTK 6 快照（G6）、`AwAUI.WebView.Desktop` 仅 Linux 后端（G3）等仍见 `AWAUI-FIXES.md`。
- Linux / macOS 真机仍未复测。
