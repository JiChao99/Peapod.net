# Windows 发布体积实测（目标机不装 .NET 运行时）

> 实测机器：Win11 x64 · .NET SDK 11.0.101（用户级）· Edge WebView2 Runtime 158.0.4370.61 · 150% 缩放
> 实测命令与结果见 §2，复现步骤见 §4。**AOT 未测出（本机缺 C++ 工具链）**，见 §3。
> 说明：这是预览阶段的历史实测记录，发布形态后续可能调整。

## 1. 一句话结论

- **推荐发布形态：自包含 + 裁剪 + 单文件（压缩）→ `Peapod.exe` 14.5 MB**，目标机**不需要装 .NET**。
- **AOT 预估 8–12 MB**（本机无法实测，见 §3），并需要先补 JSON source-gen，否则 MCP 起不来。
- **真正的大头不是 .NET，而是 WebView2 Runtime**：Win11 自带；Win10 干净机器需要装（在线引导 ~2 MB，离线包 ~150 MB）。
- 因此「下载量」大致是：**14.5 MB（应用，实测）+ 2 MB（WebView2 在线引导）= ~17 MB**；
  如果目标机是 Win10 且无网，则要背 ~150 MB 的 WebView2 离线包。

## 2. 实测结果

| 变体 | `Peapod.exe` | 输出目录 | 目标机需要装什么 | 备注 |
| --- | --- | --- | --- | --- |
| **A. 自包含 + 裁剪 + 单文件 + 压缩** | **14.5 MB** | 16 MB（含 pdb） | 只要 WebView2 Runtime | 启动时解压，首次启动略慢 |
| B. 自包含 + 裁剪 + 单文件 | 19.8 MB | 20 MB | 同上 | 不压缩，启动快一点 |
| C. 自包含 + 不裁剪 + 单文件 | 86.6 MB | 87 MB | 同上 | 含完整 BCL + ICU |
| D. 框架依赖 + 单文件 | 10.8 MB | 11 MB | **.NET 11 桌面运行时**（≈55 MB 安装包）+ WebView2 | 本机只有 10.0.x，等于目标机都没有 → 不实用 |
| E. NativeAOT | 预估 8–12 MB | — | 只要 WebView2 Runtime | **未实测**，见 §3 |

命令（`Peapod.*` 是我们在 `Directory.Build.props` 里加的自定义开关，避免把 `PublishTrimmed`/`PublishAot`
当全局属性传给 `vendor/` 里的分析器项目 —— 那些是 netstandard2.0，会直接报错）：

```bash
# A（推荐）
dotnet publish src/Peapod.App -c Release -r win-x64 --self-contained true \
  -p:PeapodTrim=true -p:PeapodSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none -o artifacts/win-x64
```

裁剪量对比很有说服力：**不裁剪 86.6 MB → 裁剪 19.8 MB → 加压缩 14.5 MB**（−83%）。

### 2.1 裁剪后的实测行为（重要）

A 形态**能正常启动、界面完整渲染**（截图 `docs/images/verify/13-trimmed-publish.png`），但 stderr 有一条：

```
start mcp: Reflection-based serialization has been disabled for this application.
Either use the source generator APIs or explicitly configure the 'JsonSerializerOptions.TypeInfoResolver' property.
```

即：**MCP 服务起不来**。原因是我们用了反射式 `JsonSerializer.Deserialize<T>`（`AppServices.cs:65` 等），
构建时已经有 `IL2026` / `IL3050` 警告。要让裁剪版/AOT 版功能完整，需要给这些类型加 `JsonSerializerContext`：
`CapturePayload`、`Operation`、`StartRequest`、`PageConfig`，以及 MCP 的 JSON-RPC 请求/响应模型。
**预估 1–2 天**（我们 `McpServer`/`McpTools` 用了字典 + `JsonElement`，改写量中等）。

在这件事做完之前，**裁剪版不能当正式发行版**（UI 能用、agent 通道废了）。

## 3. AOT 为什么没测出来

`dotnet publish -p:NativeAot=true` 走完了 `ilc` 编译，最后卡在链接阶段：

```
error : vswhere.exe failed to locate Visual Studio with
        Microsoft.VisualStudio.Component.VC.Tools.x86.x64
```

本机装了 VS 2022 Preview / VS 18 Insiders 的 `cl.exe`，但**没有装 "Desktop development with C++" 工作负载**，
也没有 Windows SDK（`kernel32.lib` 全盘搜不到），所以 `vswhere -requires ...` 返回空。

**要实测需要**：VS Installer 里勾上 Desktop development with C++（含 Windows SDK），或装
`Microsoft.VisualStudio.2022.BuildTools` + VC.Tools + Windows SDK 后再跑 §4 第 3 条。

**估算依据**（标注为估算，不是实测）：AOT 通常比「自包含 + 裁剪 + 单文件不压缩」小 40–60%
（BCL 与运行时被整段裁剪、元数据折叠），19.8 MB → **8–12 MB** 是合理区间；
若再加 `-p:OptimizationPreference=Size`、`IlcGenerateCompleteTypeMetadata=false` 等上游预设还能再小一点。
（我们的 `Directory.Build.props` 已经按上游 `samples/Directory.Build.props` 抄了 `NativeAot`/`SizeOptimized` 映射。）

AOT 的代价（除体积外）：

- 构建时间与内存显著上升（我们这套 190k 行框架 + D3D11 光栅化，预计 5–15 分钟/次）；
- 必须先把 §2.1 的 JSON source-gen 补完，否则运行期直接抛；
- 第三方/AOT 不友好的反射路径（`JsonSerializer`、`Activator`、`XmlSerializer`）都要逐个过一遍；
- 无 JIT，长尾路径（我们没测到的分支）只会在真机暴露。建议 AOT 只在"验证过全流程"后再作为发行形态。

## 4. 复现步骤

```bash
export DOTNET_ROOT="$USERPROFILE/.dotnet"; export PATH="$DOTNET_ROOT:$PATH"   # 用户级 .NET 11 SDK

# 1) 裁剪 + 单文件 + 压缩（实测 14.5 MB）
dotnet publish src/Peapod.App -c Release -r win-x64 --self-contained true \
  -p:PeapodTrim=true -p:PeapodSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none -m:1 -o artifacts/win-x64

# 2) 逐项对比：去掉 EnableCompressionInSingleFile / 去掉 PeapodTrim 各跑一次

# 3) AOT（需要 Desktop development with C++ + Windows SDK）
dotnet publish src/Peapod.App -c Release -r win-x64 \
  -p:NativeAot=true -p:SizeOptimized=true -m:1 -o artifacts/aot
```

> `-m:1` 不是必需的，但能规避我们已知的「同一项目被两条引用路径各建一次」的并发写锁问题
> （`AwAUI.Desktop` 经 `AwAUI.Desktop.Windows` 与 `AwAUI.WebView.Desktop` 两个上下文各构建一次，
> Release 并行时偶发 `CS2012 / MSB3027` 文件占用）。

## 5. 安装包本体的开销（除 exe 外）

| 项 | 体积 | 说明 |
| --- | --- | --- |
| 安装器框架（Inno Setup / NSIS） | +1–2 MB | 压缩后 |
| MSIX 包装 | +5–10 MB | 签名 + 清单，适合商店/企业分发 |
| WebView2 Evergreen 在线引导（`MicrosoftEdgeWebView2Setup.exe`） | ~2 MB | 目标机有网时用；Win11 自带 |
| WebView2 Evergreen **离线** 安装包 | ~150 MB | 目标机无网 / Win10 干净机器才需要 |
| 代码签名证书 | 0（不占体积） | 但 SmartScreen 会拦未签名 exe |

## 6. 建议的发布策略

1. **先发 B/A 形态**（裁剪 + 单文件，14.5–19.8 MB）+ WebView2 在线引导，把 §2.1 的 JSON source-gen 补齐
   （否则 MCP 不可用）。这一步不需要 C++ 工具链，今天就能做。
2. 安装器里判断 `HKLM\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-…}` 是否存在，
   缺了再拉引导程序（Win11 上通常跳过）。
3. **AOT 作为第二阶段**：补齐 source-gen 后，在本机装上 C++ 工作负载实测体积与冷启动，再决定是否切换。
   若 AOT 体积落在 10 MB 上下、冷启动明显快，就切；否则 14.5 MB 的裁剪版更省心（没有 AOT 的长尾风险）。

## 7. 顺带记录的两个构建坑

1. `PublishAot` / `PublishTrimmed` **不能当命令行全局属性**传给本仓库：会传到 `vendor/` 里的
   `AwAUI.Generators`、`AwAUI.Markup.Generator`（netstandard2.0），直接 `NETSDK1207 / NETSDK1124`。
   解法就是我们 `Directory.Build.props` 里的 `NativeAot` / `PeapodTrim` / `PeapodSingleFile` 自定义开关。
2. `Directory.Build.props` 的 XML 注释里不能出现 `--`（我写命令示例时踩了，报 `MSB4024` 且表现为
   `TargetFramework 为空`，很容易误判成项目配置坏了）。
