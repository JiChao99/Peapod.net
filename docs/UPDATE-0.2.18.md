# AwAUI 0.2.18 / NuGet 迁移与 UI 刷新（2026-12-15）

## 1. 从 vendor 源码切换到标准 NuGet

- 移除 `vendor/AwAUI`、`vendor/AwA.Arc` 与 `vendor/LOCK.md`，删除本地 origin 补丁 `docs/patches/awaui-win32-origin-normalize.patch`。
- `Peapod.App` 改为 NuGet `PackageReference`：
  - `AwAUI` / `AwAUI.Desktop.Windows` / `AwAUI.Desktop.macOS` / `AwAUI.Desktop.Linux` / `AwAUI.DevTools`：**0.2.18**
  - `AwAUI.WebView.Win32` / `AwAUI.WebView.MacOS` / `AwAUI.WebView.Linux`：按目标平台择一引用 **0.2.18**。NuGet 的 `AwAUI.WebView.Desktop` 目前只绑定了 Linux 后端，因此 Peapod 在 `Program.cs` 中按编译平台显式注册对应的 WebView 后端（Linux 仍保留 Wayland GTK 宿主切换）。
  - `AwAUI.Arc` / `AwAUI.Arc.Core` / `AwAUI.Arc.Themes.Corners` / `AwAUI.Arc.Fonts`：**0.1.9**
- AwAUI 0.2.16 已包含此前 fork 的两项修复：`#32` Win32/Linux 原生快照、`#33` Win32 WebMessage origin 规范化，因此不再需要 vendor 本地补丁。

## 2. 不再使用 AwAUI.Generators 源生成器

截至 AwAUI 0.2.18，NuGet 上没有 `AwAUI.Generators` 包；`AwAUI.Markup` 只包含 `.awaui` 标记编译器，不包含
`ComponentGlueGenerator` / `ReactiveMembersGenerator`。Peapod 没有 `.awaui` 文件，因此直接移除生成器依赖，
在 5 个手写 C# 组件中显式实现 `PropsEqual` / `AdoptProps`：

- `PeapodShell`
- `TopBar`
- `SetupPanel`
- `Stage`
- `RecordingsBrowser`

## 3. 应用侧 UI 使用 Arc 最佳实践

- 窗口改为 `WindowDecorations.None`，顶栏使用 Arc `TitleBar` + `WindowCaptionButtons`，通过 `IWindowChrome` 接管拖动/窗口按钮。
- 全应用使用 Arc `Compact` 密度。
- 设置面板分「基础 / 专业」模式；控件使用 Arc `Field` / `Input` / `NumberField` / `Select` / `Switch` / `ScrollArea` / `Tooltip` / `Card` / `Badge`。
- 舞台增加头部状态汇总与工具栏图标按钮，空状态改为轻量居中提示。
- 左侧滚动区域使用紧凑深色滚动条配色（`scrollbar-color` / `scrollbar-width`）。

## 4. 验证

- `dotnet build src/Peapod.App`：0 warning / 0 error
- `dotnet test tests/Peapod.Core.Tests`：147/147 通过
- Windows 真机：NuGet 版本可启动、双页任务可启动与停止、标题栏与舞台状态随引擎更新；基础/专业模式界面截图确认。
