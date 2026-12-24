using System.Text.Json.Serialization;

namespace Peapod.Core;

/// <summary>设置表单里的一行：名称与可选 URL。非主页面留空则继承主页面 URL。</summary>
public sealed class PageConfig
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    /// <summary>模板模式下的占位符赋值（"host=a, lang=en"）。</summary>
    public string Vars { get; set; } = string.Empty;
    public double ResW { get; set; } = 1280;
    public double ResH { get; set; } = 800;
    /// <summary>页面文档开始时注入的用户脚本（最多 64 KiB）。</summary>
    public string InjectJS { get; set; } = string.Empty;
    /// <summary>自由画布布局（0 表示未设置）。</summary>
    public double CanvasX { get; set; }
    public double CanvasY { get; set; }
    public double CanvasW { get; set; }
}

/// <summary>设置表单解析后的一行：名称、URL、变体基址与分辨率。</summary>
public sealed record ResolvedPage(string Name, string Url, string Base, double ResW, double ResH, string InjectJS = "",
    double CanvasX = 0, double CanvasY = 0, double CanvasW = 0);

/// <summary>启动一个任务所需的全部参数（面板与 MCP 共用）。</summary>
public sealed class StartRequest
{
    public IReadOnlyList<ResolvedPage> Pages { get; init; } = [];
    public bool ShareStorage { get; init; }
    public string ViewMode { get; init; } = "desktop";
    /// <summary>应用到每个页面的 UA；空 = 引擎默认。</summary>
    public string UserAgent { get; init; } = string.Empty;
    /// <summary>在文档开始时注入诊断收集器（peapod_diagnostics 也能按需安装）。</summary>
    public bool Diagnostics { get; init; }
    /// <summary>记录派发的操作 + 每步截图。</summary>
    public bool Record { get; init; }
    /// <summary>连续 input/scroll 的同步节奏（毫秒，0 = 即时，默认 100）。</summary>
    public int SyncDelayMs { get; init; } = 100;
    /// <summary>仅允许操作主页面：跟随页禁止手工操作，但同步回放与自动化仍工作。</summary>
    public bool PrimaryOnly { get; init; }
}

/// <summary>面板/MCP 看到的一页只读视图。json 字段名是 peapod_status 契约（docs/mcp.md）。</summary>
public sealed record PageState(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("syncOn")] bool SyncOn,
    [property: JsonPropertyName("isPrimary")] bool IsPrimary,
    [property: JsonPropertyName("error")] SyncError? Error,
    [property: JsonPropertyName("navError")] NavFailure? NavError,
    [property: JsonPropertyName("warnings")] IReadOnlyList<NavigationWarning>? Warnings = null);

/// <summary>一次回放的进度视图：active 变 false 后读 done/total 与 error。</summary>
public sealed record ReplayState(
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("done")] int Done,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("skipped")] int Skipped,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("failed")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Failed = 0);

/// <summary>面板里显示的最近 MCP 调用记录。</summary>
public sealed record McpCallEntry(
    [property: System.Text.Json.Serialization.JsonPropertyName("at")] string At,
    [property: System.Text.Json.Serialization.JsonPropertyName("name")] string Name,
    [property: System.Text.Json.Serialization.JsonPropertyName("ok")] bool Ok,
    [property: System.Text.Json.Serialization.JsonPropertyName("detail")] string Detail);

/// <summary>面板渲染与 peapod_status 载荷的全部状态。</summary>
public sealed class AppState
{
    /// <summary>idle | starting | running | stopping | cleanup-error</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "idle";

    [JsonPropertyName("pages")]
    public List<PageState> Pages { get; set; } = [];

    [JsonPropertyName("activeId")]
    public string ActiveId { get; set; } = string.Empty;

    [JsonPropertyName("errors")]
    public List<SyncError> Errors { get; set; } = [];

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("notice")]
    public string Notice { get; set; } = string.Empty;

    [JsonPropertyName("recording")]
    public bool Recording { get; set; }

    [JsonPropertyName("primaryOnly")]
    public bool PrimaryOnly { get; set; }

    [JsonPropertyName("syncDelayMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SyncDelayMs { get; set; }

    [JsonPropertyName("recordSteps")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RecordSteps { get; set; }

    [JsonPropertyName("recordDir")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RecordDir { get; set; }

    [JsonPropertyName("replay")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReplayState? Replay { get; set; }
}
