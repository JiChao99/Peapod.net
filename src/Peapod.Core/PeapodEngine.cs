using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;

namespace Peapod.Core;

/// <summary>创建一页所需的全部信息（引擎 → 平台宿主工厂）。</summary>
public sealed class PageCreateRequest
{
    public required PageRecord Page { get; init; }
    public required StartRequest Request { get; init; }
    /// <summary>该页的 origin，用于 IPC 白名单与可信来源校验。</summary>
    public required string Origin { get; init; }
    /// <summary>本任务是否共享存储（共享时所有页共用同一 profile）。</summary>
    public required bool ShareStorage { get; init; }
    /// <summary>共享存储时本任务专用的临时 profile 目录（停任务时由引擎清理）。</summary>
    public string ProfileDirectory { get; init; } = string.Empty;
}

/// <summary>
/// 一页被测页面的宿主抽象。引擎只依赖这些能力，WebView / 无头后端都可实现，
/// 因此同步、导航跟随、录制回放都能在没有 GUI 的情况下测试。
/// </summary>
public interface IPageHost : IDisposable
{
    void LoadUrl(string url);
    void Reload();
    /// <summary>在页面里执行脚本并返回其 JSON 结果；超时或解析失败返回 null。</summary>
    Task<JsonElement?> EvalAsync(string script, TimeSpan timeout);
    Task<byte[]?> CaptureAsync(CancellationToken ct);
    /// <summary>清掉该页会话数据（Cookie、缓存等），停止任务时调用。</summary>
    Task ClearSessionAsync();
}

/// <summary>截图超时：页面没有在渲染（窗口最小化/被遮挡）。</summary>
public sealed class CaptureTimeoutException(TimeSpan timeout)
    : TimeoutException(
        $"screenshot timed out after {timeout.TotalSeconds:0.#}s: the page is not rendering " +
        "(the Peapod window may be minimized or hidden, or this page is stacked behind the active one). " +
        "Restore the Peapod window and retry, or make this page active first.");

/// <summary>一页的运行期状态。除 Host 外的字段都由引擎在锁内维护。</summary>
public sealed class PageRecord
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    /// <summary>变体前缀：普通模式是 origin，模板模式是渲染出的模板基址。</summary>
    public string Base { get; set; } = string.Empty;
    public double ResW { get; set; }
    public double ResH { get; set; }
    public double CanvasX { get; set; }
    public double CanvasY { get; set; }
    public double CanvasW { get; set; }
    public string InjectJS { get; set; } = string.Empty;
    public bool Diagnostics { get; set; }
    public readonly List<InjectedEvent> InjectedEvents = [];
    public IPageHost? Host;
    /// <summary>loading | ready | error | closed | paused</summary>
    public string Status { get; set; } = "loading";
    public bool SyncOn { get; set; } = true;
    public bool IsPrimary { get; set; }
    public bool Closed { get; set; }
    public SyncError? LastError;
    public NavFailure? NavError;
    public NavigationWarning? NavWarning;
    /// <summary>本次加载尝试已失败；Linux WebKitGTK 在 load-failed 后仍会发 FINISHED，靠它避免误判成功。</summary>
    public bool NavFailed;
    public readonly OperationQueue Queue;
    public readonly Channel<bool> NavSignal = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    /// <summary>已入队“可能引发导航”的操作的时刻；导航跟随据此让该页自己导航。</summary>
    public DateTime NavPendingAt;
    public bool Replaying;
    /// <summary>该页忙于回放时被跳过的最新跟随目的地，回放安全后调和。</summary>
    public string PendingNav = string.Empty;
    /// <summary>主页面最近一次已在导航开始时触发跟随的 URL（避免完成时重复跟随）。</summary>
    public string FollowedAt = string.Empty;
    /// <summary>宿主侧最近一次导航的 HTTP 状态码（页内 responseStatus 不可用时兜底）。</summary>
    public int HttpStatus;
    public CaptureFlight? Capture;

    public PageRecord(TimeSpan syncDelay)
    {
        Queue = new OperationQueue(syncDelay);
    }

    public PageRecord() : this(TimeSpan.Zero)
    {
    }
}

/// <summary>一次进行中的截图：并发调用合并到同一个 flight 上。</summary>
public sealed class CaptureFlight
{
    public readonly TaskCompletionSource<(byte[]? Png, Exception? Err)> Result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>注入脚本通过 window.peapod.emit 上报的受限事件。</summary>
public sealed record InjectedEvent(
    [property: System.Text.Json.Serialization.JsonPropertyName("at")] string At,
    [property: System.Text.Json.Serialization.JsonPropertyName("name")] string Name,
    [property: System.Text.Json.Serialization.JsonPropertyName("payload")] string Payload);

/// <summary>
/// 任务状态机：多页创建、主页面操作广播、导航跟随、同步回放、录制与回放、批量截图。
/// 对应 Go 版 app.go + synchronizer.go + follow.go + navstatus.go + replay.go。
/// mu 保护任务/页面字段；设置表单字段只由 UI 线程写。
/// </summary>
public sealed partial class PeapodEngine
{
    /// <summary>导航跟随宽限：入队的操作仍可能让跟随页自己导航，此期间跳过该页的跟随加载。</summary>
    public static readonly TimeSpan NavFollowGrace = TimeSpan.FromSeconds(2);
    /// <summary>导航屏障最多等待跟随页提交目标导航的时间。</summary>
    public static readonly TimeSpan NavBarrierTimeout = TimeSpan.FromSeconds(8);
    /// <summary>锚点解析预算。</summary>
    public static readonly TimeSpan ResolveTimeout = TimeSpan.FromSeconds(12);
    /// <summary>回放脚本执行预算。</summary>
    public static readonly TimeSpan ReplayEvalTimeout = TimeSpan.FromSeconds(5);
    /// <summary>单页截图默认预算。</summary>
    public static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(10);
    /// <summary>启动倒计时（测试可改为 0）。</summary>
    internal TimeSpan StartDelay { get; set; } = TimeSpan.FromSeconds(3);

    private readonly object _mu = new();

    internal string _status = "idle";
    internal string _taskId = string.Empty;
    internal string _message = string.Empty;
    internal string _notice = string.Empty;
    internal readonly Dictionary<string, PageRecord> _pages = [];
    internal readonly List<string> _order = [];
    internal string _activeId = string.Empty;
    internal string _primaryId = string.Empty;
    private CancellationTokenSource? _startCts;
    private int _seq;
    private string _taskViewMode = string.Empty;

    internal Recorder? _rec;
    internal ReplayRun? _replay;
    private string _sharedProfileDir = string.Empty;

    private string _lang = I18n.DefaultLang;
    private string _langPublished = I18n.DefaultLang;
    private NavigationPolicy _navPolicy = NavigationPolicy.Default;
    public bool McpWarnPrivate { get; private set; } = true;
    public string McpPrivateAllowlist { get; private set; } = string.Empty;

    private readonly List<McpCallEntry> _mcpCalls = [];
    private readonly object _mcpCallsGate = new();

    public void RecordMcpCall(string name, bool ok, string detail)
    {
        var clipped = (detail ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        if (clipped.Length > 160)
        {
            clipped = clipped[..160];
        }
        lock (_mcpCallsGate)
        {
            _mcpCalls.Add(new McpCallEntry(
                DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                name, ok, clipped));
            if (_mcpCalls.Count > 20)
            {
                _mcpCalls.RemoveRange(0, _mcpCalls.Count - 20);
            }
        }
        PushState();
    }

    public List<McpCallEntry> McpCallsSnapshot()
    {
        lock (_mcpCallsGate)
        {
            return _mcpCalls.ToList();
        }
    }

    public void SetNavigationPolicy(bool warnPrivate, string? allowlist)
    {
        var normalized = (allowlist ?? string.Empty).Trim();
        var policy = new NavigationPolicy(warnPrivate, NavigationPolicy.NormalizeAllowlist(normalized));
        lock (_mu)
        {
            McpWarnPrivate = warnPrivate;
            McpPrivateAllowlist = normalized;
            _navPolicy = policy;
            foreach (var p in _pages.Values)
            {
                if (!p.Closed)
                {
                    p.NavWarning = policy.ForUrl(p.Url);
                }
            }
        }
        PushState();
    }

    public List<NavigationWarning> WarningsForUrls(IEnumerable<string> urls)
    {
        NavigationPolicy policy;
        lock (_mu)
        {
            policy = _navPolicy;
        }
        var output = new List<NavigationWarning>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var url in urls)
        {
            var warning = policy.ForUrl(url);
            if (warning is not null && seen.Add(warning.Url + "|" + warning.Host + "|" + warning.Reason))
            {
                output.Add(warning);
            }
        }
        return output;
    }
    /// <summary>最近一次成功建页用的请求，供 session.json 使用。</summary>
    private StartRequest? _lastRequest;

    // ---- 设置表单字段：只由 UI 线程写 ----
    public List<PageConfig> Configs { get; } = [];
    public int ConfigSeq { get; private set; }
    public string Template { get; set; } = string.Empty;
    public string ViewMode { get; set; } = "desktop";
    public string LastViewMode { get; set; } = "desktop";
    public double ResW { get; set; } = 1280;
    public double ResH { get; set; } = 800;
    public string UaPreset { get; set; } = UserAgents.Default;
    public string UaCustom { get; set; } = string.Empty;
    public bool ShareStorage { get; set; }
    public bool Record { get; set; }
    public bool PrimaryOnly { get; set; }
    public bool Diagnostics { get; set; }
    public string SyncDelay { get; set; } = "100";
    public string ThemeMode { get; set; } = "system";
    public string ScalePct { get; set; } = "100";
    public string ShotName { get; set; } = string.Empty;

    /// <summary>页面宿主工厂：由平台层注入（WebView / 无头）。</summary>
    public Func<PageCreateRequest, Task<IPageHost>>? PageFactory { get; set; }

    /// <summary>单页截图实现：由平台层注入；返回 PNG 字节。</summary>
    public Func<PageRecord, Task<byte[]?>>? CaptureFn { get; set; }

    /// <summary>状态变化通知（面板重绘）。任意线程可触发。</summary>
    public event Action? Changed;

    public PeapodEngine()
    {
        for (var i = 0; i < 3; i++)
        {
            AddPage();
        }
    }

    // ---------------------------------------------------------------- 语言与通知

    public void SetLang(string lang)
    {
        var normalized = I18n.Normalize(lang);
        if (normalized.Length == 0)
        {
            return;
        }
        lock (_mu)
        {
            _lang = normalized;
            _langPublished = normalized;
        }
    }

    public string CurrentLang
    {
        get
        {
            lock (_mu)
            {
                return _langPublished.Length > 0 ? _langPublished : I18n.DefaultLang;
            }
        }
    }

    public string Tr(string key, params object?[] args) => I18n.Tr(CurrentLang, key, args);

    public string TrLang(string lang, string key, params object?[] args) => I18n.Tr(lang, key, args);

    private void PushState() => Changed?.Invoke();

    public void SetNotice(string msg)
    {
        lock (_mu)
        {
            _notice = msg;
        }
        PushState();
    }

    // ---------------------------------------------------------------- 设置表单

    /// <summary>追加一行设置，最多十页。</summary>
    public void AddPage()
    {
        lock (_mu)
        {
            if (Configs.Count >= 10)
            {
                return;
            }
            ConfigSeq++;
            Configs.Add(new PageConfig
            {
                Id = "c" + ConfigSeq.ToString(CultureInfo.InvariantCulture),
                ResW = ResW,
                ResH = ResH,
            });
        }
    }

    /// <summary>删除一行设置：至少保留一行，且不删主页面。</summary>
    public void RemovePage(string id)
    {
        lock (_mu)
        {
            if (Configs.Count <= 1)
            {
                return;
            }
            var idx = Configs.FindIndex(c => c.Id == id);
            if (idx > 0)
            {
                Configs.RemoveAt(idx);
            }
        }
    }

    private string CfgName(PageConfig cfg, int i)
    {
        if (!string.IsNullOrWhiteSpace(cfg.Name))
        {
            return cfg.Name.Trim();
        }
        return i == 0 ? Tr("ui.page.primary") : Tr("ui.page.n", i + 1);
    }

    public const int MaxInjectJSBytes = 64 << 10;
    public static readonly string[] SyncDelayOptions = ["0", "100", "250", "500"];

    /// <summary>把表单里的同步节奏选择解析为毫秒；非法值回落到默认 100ms。</summary>
    public static int ParseSyncDelay(string? value)
    {
        if (int.TryParse(value, out var ms))
        {
            return Math.Clamp(ms, 0, 2000);
        }
        return 100;
    }

    /// <summary>分辨率夹到 200–3840，未设置时回落到预设值。</summary>
    public static double ClampRes(double v, double fallback)
    {
        if (v <= 0)
        {
            v = fallback;
        }
        return Math.Min(Math.Max(v, 200), 3840);
    }

    /// <summary>
    /// 解析设置表单。普通模式要求主页面 URL，非主页面留空继承主页面；
    /// 模板模式用共享模板 + 各页变量渲染变体基址，URL 字段变成追加到基址的可选路径。
    /// </summary>
    public (StartRequest Req, string? Error) BuildRequest()
    {
        lock (_mu)
        {
            return BuildRequestLocked();
        }
    }

    private (StartRequest Req, string? Error) BuildRequestLocked()
    {
        if (Configs.Count < 1 || Configs.Count > 10)
        {
            return (new StartRequest(), Tr("err.pageCount"));
        }
        var tmpl = Template.Trim();
        var primaryUrl = string.Empty;
        if (tmpl.Length == 0)
        {
            primaryUrl = Configs[0].Url.Trim();
            var err = Urls.Validate(primaryUrl, CurrentLang);
            if (err is not null)
            {
                return (new StartRequest(), Tr("err.primaryURL", err));
            }
        }
        var pages = new List<ResolvedPage>(Configs.Count);
        var plainUrls = tmpl.Length == 0 ? new List<string>(Configs.Count) : null;
        for (var i = 0; i < Configs.Count; i++)
        {
            var cfg = Configs[i];
            string raw, bas;
            if (tmpl.Length == 0)
            {
                raw = cfg.Url.Trim();
                if (i > 0 && raw.Length == 0)
                {
                    raw = primaryUrl;
                }
                var err = Urls.Validate(raw, CurrentLang);
                if (err is not null)
                {
                    return (new StartRequest(), Tr("err.pageURL", CfgName(cfg, i), err));
                }
                bas = Urls.OriginOf(raw);
                plainUrls?.Add(raw);
            }
            else
            {
                var rawPath = (cfg.Url ?? string.Empty).Trim();
                if (rawPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    rawPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return (new StartRequest(), Tr("err.templatePathURL"));
                }
                var (vars, bad) = Core.Template.ParseVars(cfg.Vars);
                if (bad.Length > 0)
                {
                    return (new StartRequest(), Tr("err.vars", CfgName(cfg, i), bad));
                }
                var (b, missing) = Core.Template.Render(tmpl, vars);
                if (missing.Count > 0)
                {
                    return (new StartRequest(), Tr("err.template", CfgName(cfg, i), string.Join(", ", missing)));
                }
                var err = Urls.Validate(b, CurrentLang);
                if (err is not null)
                {
                    return (new StartRequest(), Tr("err.pageURL", CfgName(cfg, i), err));
                }
                var (clean, ok) = Core.Template.CleanBase(b);
                if (!ok)
                {
                    return (new StartRequest(), Tr("err.templateBase", CfgName(cfg, i)));
                }
                bas = clean;
                try
                {
                    raw = Core.Template.AppendPath(clean, rawPath);
                }
                catch (FormatException)
                {
                    return (new StartRequest(), Tr("err.pageURL", CfgName(cfg, i), Tr("err.urlInvalid")));
                }
                err = Urls.Validate(raw, CurrentLang);
                if (err is not null)
                {
                    return (new StartRequest(), Tr("err.pageURL", CfgName(cfg, i), err));
                }
            }
            var injectJS = cfg.InjectJS ?? string.Empty;
            if (System.Text.Encoding.UTF8.GetByteCount(injectJS) > MaxInjectJSBytes)
            {
                return (new StartRequest(), Tr("err.injectTooLong", MaxInjectJSBytes));
            }
            pages.Add(new ResolvedPage(CfgName(cfg, i), raw, bas, ClampRes(cfg.ResW, ResW), ClampRes(cfg.ResH, ResH), injectJS,
                cfg.CanvasX, cfg.CanvasY, cfg.CanvasW));
        }
        if (plainUrls is not null)
        {
            var bases = NavFollow.InferPlainBases(plainUrls);
            for (var i = 0; i < pages.Count; i++)
            {
                pages[i] = pages[i] with { Base = bases[i] };
            }
        }
        var req = new StartRequest
        {
            Pages = pages,
            ShareStorage = ShareStorage,
            ViewMode = ViewMode,
            UserAgent = UserAgents.Resolve(UaPreset, UaCustom, ViewMode),
            Record = Record,
            PrimaryOnly = PrimaryOnly,
            Diagnostics = Diagnostics,
            SyncDelayMs = ParseSyncDelay(SyncDelay),
        };
        return (req, null);
    }

    /// <summary>面板里的模板实时预览。</summary>
    public string TemplatePreview(PageConfig cfg) => Core.Template.Preview(Template, cfg.Vars, cfg.Url, CurrentLang);

    /// <summary>
    /// 进入模板模式时把现有完整页面 URL 原地迁移为模板变量与可选路径
    /// （对应 Go 版 migrateConfigsIntoTemplate）；返回是否改写了任意一行。
    /// </summary>
    public bool MigrateConfigsIntoTemplate()
    {
        lock (_mu)
        {
            var tmpl = (Template ?? string.Empty).Trim();
            if (tmpl.Length == 0)
            {
                return false;
            }
            var changed = false;
            foreach (var cfg in Configs)
            {
                var raw = (cfg.Url ?? string.Empty).Trim();
                if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var (vars, path, ok) = Core.Template.MigrateUrlIntoTemplate(tmpl, raw);
                if (!ok)
                {
                    continue;
                }
                cfg.Vars = vars;
                cfg.Url = path;
                changed = true;
            }
            return changed;
        }
    }

    // ---------------------------------------------------------------- 任务生命周期

    public string Status
    {
        get
        {
            lock (_mu)
            {
                return _status;
            }
        }
    }

    /// <summary>校验表单后进入倒计时，再创建页面。</summary>
    public void StartTask()
    {
        var (req, err) = BuildRequest();
        if (err is not null)
        {
            SetNotice(err);
            return;
        }
        var launchErr = Launch(req);
        if (launchErr is not null)
        {
            SetNotice(launchErr);
            return;
        }
        RememberRecentTask();
    }

    /// <summary>开始一个已解析的请求：标记 starting 并倒计时后建页。面板与 MCP 共用。</summary>
    public string? Launch(StartRequest req)
    {
        CancellationToken token;
        string taskId;
        string lang;
        lock (_mu)
        {
            if (_status == "cleanup-error")
            {
                return Tr("err.cleanupBlocked");
            }
            if (_status != "idle")
            {
                return Tr("err.notIdle");
            }
            _seq++;
            taskId = "task-" + _seq.ToString(CultureInfo.InvariantCulture);
            _taskId = taskId;
            _status = "starting";
            _message = string.Empty;
            _notice = string.Empty;
            _startCts = new CancellationTokenSource();
            token = _startCts.Token;
            lang = CurrentLang;
        }
        PushState();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(StartDelay, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                lock (_mu)
                {
                    if (_taskId == taskId && _status == "starting")
                    {
                        _status = "idle";
                    }
                }
                PushState();
                return;
            }
            await CreatePagesAsync(taskId, req, lang).ConfigureAwait(false);
        });
        return null;
    }

    /// <summary>取消尚在倒计时、尚未创建任何页面的启动。</summary>
    public void CancelStart()
    {
        lock (_mu)
        {
            if (_status == "starting" && _startCts is not null)
            {
                var cts = _startCts;
                _startCts = null;
                cts.Cancel();
                cts.Dispose();
            }
        }
        PushState();
    }

    /// <summary>
    /// 停止任务：销毁每个页面并清空其会话数据。cleanup-error 状态被拒绝——
    /// 清理已清空 _pages，重跑会把状态重置成 idle 却没有重试失败的擦除。
    /// </summary>
    public string? StopTask()
    {
        List<PageRecord> pages;
        lock (_mu)
        {
            if (_status == "cleanup-error")
            {
                return Tr("err.cleanupBlocked");
            }
            if (_status is "idle" or "stopping")
            {
                return null;
            }
            if (_status == "starting" && _startCts is not null)
            {
                var cts = _startCts;
                _startCts = null;
                cts.Cancel();
                cts.Dispose();
            }
            _status = "stopping";
            pages = [];
            foreach (var id in _order)
            {
                if (_pages.TryGetValue(id, out var p))
                {
                    pages.Add(p);
                }
            }
        }
        PushState();
        var lang = CurrentLang;
        _ = Task.Run(() => CleanupAsync(pages, lang));
        return null;
    }

    /// <summary>切换舞台显示的页面。</summary>
    public void SetActive(string id)
    {
        lock (_mu)
        {
            if (_pages.TryGetValue(id, out var p) && !p.Closed)
            {
                _activeId = id;
            }
        }
        PushState();
    }

    /// <summary>
    /// 重载一页并清除其暂停状态。运行中的跟随页会回到主页面当前 URL 映射到自己变体的地址，
    /// 一次点击即可修复失步的页面。
    /// </summary>
    public void ReloadPage(string id)
    {
        IPageHost? host;
        string resync = string.Empty;
        lock (_mu)
        {
            host = null;
            if (!_pages.TryGetValue(id, out var p) || p.Closed)
            {
                PushState();
                return;
            }
            ResetNavLocked(p);
            // 显式重载/修复会覆盖任何待处理的跟随目的地，否则导航处理器会把修复撤销。
            p.PendingNav = string.Empty;
            p.NavPendingAt = default;
            host = p.Host;
            if (_status == "running" && !p.IsPrimary &&
                _pages.TryGetValue(_primaryId, out var primary) && !primary.Closed)
            {
                resync = NavFollow.MapNavigation(primary.Base, p.Base, primary.Url);
            }
        }
        if (host is not null)
        {
            if (resync.Length > 0)
            {
                host.LoadUrl(resync);
            }
            else
            {
                host.Reload();
            }
        }
        PushState();
    }

    /// <summary>在一页上加载 URL（默认主页面）；主页面移动后跟随页经导航跟随跟进。</summary>
    public string? NavigatePage(string id, string url)
    {
        var err = Urls.Validate(url, CurrentLang);
        if (err is not null)
        {
            return err;
        }
        IPageHost? host;
        lock (_mu)
        {
            if (id.Length == 0)
            {
                id = _primaryId;
            }
            host = null;
            if (!_pages.TryGetValue(id, out var p) || p.Closed)
            {
                return Tr("err.noPages");
            }
            // 仅片段移动不重载文档、部分平台也不发新文档回调，因此保留页面当前状态，
            // 否则状态会卡在 loading。
            if (!NavErrors.SameDocumentUrl(p.Url, url))
            {
                ResetNavLocked(p);
            }
            // 显式导航与 reloadPage 一样覆盖待处理的跟随目的地。
            p.PendingNav = string.Empty;
            p.NavPendingAt = default;
            p.NavWarning = _navPolicy.ForUrl(url);
            host = p.Host;
        }
        if (host is null)
        {
            return "unknown page \"" + id + "\"";
        }
        host.LoadUrl(url);
        return null;
    }

    /// <summary>打开一个跟随页的同步开关。</summary>
    public string? SetSync(string id, bool on)
    {
        lock (_mu)
        {
            if (!_pages.TryGetValue(id, out var p) || p.Closed)
            {
                return "unknown page \"" + id + "\"";
            }
            p.SyncOn = on;
        }
        PushState();
        return null;
    }

    // ---------------------------------------------------------------- 建页与清理

    private async Task CreatePagesAsync(string taskId, StartRequest req, string lang)
    {
        var sharedDir = string.Empty;
        if (req.ShareStorage)
        {
            sharedDir = Path.Combine(Path.GetTempPath(), "peapod-shared-" + taskId + "-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(sharedDir);
            }
            catch
            {
                sharedDir = string.Empty;
            }
            lock (_mu)
            {
                if (_taskId != taskId || _status != "starting")
                {
                    TryDeleteDirectory(sharedDir);
                    return;
                }
                _sharedProfileDir = sharedDir;
            }
        }

        var canvasDefaults = CanvasDefaultLayouts(req);
        for (var i = 0; i < req.Pages.Count; i++)
        {
            lock (_mu)
            {
                if (_taskId != taskId || _status != "starting")
                {
                    var orphan = ClearSharedProfileDirLocked(sharedDir);
                    if (orphan.Length > 0)
                    {
                        TryDeleteDirectory(orphan);
                    }
                    return;
                }
            }
            var rp = req.Pages[i];
            var id = "p" + (i + 1).ToString(CultureInfo.InvariantCulture);
            var layout = canvasDefaults[i];
            var page = new PageRecord(TimeSpan.FromMilliseconds(req.SyncDelayMs))
            {
                Id = id,
                Name = rp.Name,
                Url = rp.Url,
                Base = rp.Base,
                ResW = rp.ResW,
                ResH = rp.ResH,
                CanvasX = layout.X,
                CanvasY = layout.Y,
                CanvasW = layout.W,
                Status = "loading",
                SyncOn = true,
                IsPrimary = i == 0,
                InjectJS = rp.InjectJS,
                Diagnostics = req.Diagnostics,
            };
            lock (_mu)
            {
                page.NavWarning = _navPolicy.ForUrl(rp.Url);
            }

            IPageHost? host = null;
            try
            {
                if (PageFactory is not null)
                {
                    host = await PageFactory.Invoke(new PageCreateRequest
                    {
                        Page = page,
                        Request = req,
                        Origin = Urls.OriginOf(rp.Url),
                        ShareStorage = req.ShareStorage,
                        ProfileDirectory = sharedDir,
                    }).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                lock (_mu)
                {
                    _message = TrLang(lang, "err.createPage", rp.Name, ex.Message);
                }
                continue;
            }
            if (host is null)
            {
                lock (_mu)
                {
                    _message = TrLang(lang, "err.createPage", rp.Name, "no page host");
                }
                continue;
            }
            page.Host = host;
            page.Url = rp.Url;

            lock (_mu)
            {
                if (_taskId != taskId || _status != "starting")
                {
                    host.Dispose();
                    var orphan = ClearSharedProfileDirLocked(sharedDir);
                    if (orphan.Length > 0)
                    {
                        TryDeleteDirectory(orphan);
                    }
                    return;
                }
                _pages[id] = page;
                _order.Add(id);
                if (i == 0)
                {
                    _primaryId = id;
                }
                if (i < Configs.Count && req.ViewMode == "free")
                {
                    Configs[i].CanvasX = page.CanvasX;
                    Configs[i].CanvasY = page.CanvasY;
                    Configs[i].CanvasW = page.CanvasW;
                }
            }
            _ = ReplayWorkerAsync(page);
        }

        // 录制器在仍处于 starting 时挂上：状态一变 running 操作就会派发，不会掉进录制空窗。
        if (req.Record)
        {
            StartRecording(taskId, req, lang);
        }
        lock (_mu)
        {
            if (_taskId != taskId || _status != "starting")
            {
                if (_rec is not null && _rec.TaskId == taskId)
                {
                    StopRecordingLocked();
                }
                return;
            }
            _status = "running";
            _activeId = _primaryId;
            _taskViewMode = req.ViewMode;
            _lastRequest = req;
        }
        PushState();
    }

    /// <summary>清掉每页会话数据并销毁宿主；失败时任务停在 cleanup-error，阻止新任务。</summary>
    private async Task CleanupAsync(List<PageRecord> pages, string lang)
    {
        var failed = false;
        foreach (var p in pages)
        {
            lock (_mu)
            {
                if (!p.Closed)
                {
                    p.Closed = true;
                    p.Queue.Close();
                }
            }
            if (p.Host is not null)
            {
                try
                {
                    await p.Host.ClearSessionAsync().ConfigureAwait(false);
                }
                catch
                {
                    failed = true;
                }
                try
                {
                    p.Host.Dispose();
                }
                catch
                {
                    failed = true;
                }
            }
        }
        string sharedDir;
        lock (_mu)
        {
            sharedDir = _sharedProfileDir;
            _sharedProfileDir = string.Empty;
        }
        if (sharedDir.Length > 0)
        {
            // 先删共享临时 profile，再公布 idle，保证停止任务返回时会话数据已清理。
            await Task.Run(() => TryDeleteDirectory(sharedDir)).ConfigureAwait(false);
        }
        CancellationTokenSource? startCts;
        lock (_mu)
        {
            StopRecordingLocked();
            if (_replay is { Active: true })
            {
                _replay.Quit.Cancel();
            }
            _replay = null;
            _pages.Clear();
            _order.Clear();
            _activeId = string.Empty;
            _primaryId = string.Empty;
            startCts = _startCts;
            _startCts = null;
            _taskViewMode = string.Empty;
            _lastRequest = null;
            if (failed)
            {
                _status = "cleanup-error";
                _message = TrLang(lang, "err.cleanupFailed");
            }
            else
            {
                _status = "idle";
                _message = string.Empty;
            }
        }
        startCts?.Dispose();
        PushState();
    }

    private string ClearSharedProfileDirLocked(string dir)
    {
        if (dir.Length > 0 && string.Equals(_sharedProfileDir, dir, StringComparison.Ordinal))
        {
            _sharedProfileDir = string.Empty;
            return dir;
        }
        return string.Empty;
    }

    private static void TryDeleteDirectory(string dir)
    {
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
                return;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
            Thread.Sleep(200);
        }
    }

    // ---------------------------------------------------------------- 快照

    public AppState Snapshot() => SnapshotWithPages().State;

    /// <summary>
    /// 一次持锁同时取得 UI 用的只读状态与页面宿主列表，避免一次界面刷新里
    /// 分别调用 Snapshot()/PagesSnapshot() 带来的重复加锁和两次分配。
    /// </summary>
    public (AppState State, List<PageRecord> Pages) SnapshotWithPages()
    {
        lock (_mu)
        {
            var st = new AppState
            {
                Status = _status,
                ActiveId = _activeId,
                Message = _message,
                Notice = _notice,
                PrimaryOnly = _lastRequest?.PrimaryOnly ?? PrimaryOnly,
                SyncDelayMs = _lastRequest?.SyncDelayMs ?? 0,
                Pages = new List<PageState>(_order.Count),
                Errors = [],
            };
            var pages = new List<PageRecord>(_order.Count);
            foreach (var id in _order)
            {
                if (!_pages.TryGetValue(id, out var p))
                {
                    continue;
                }
                pages.Add(p);
                var warnings = p.NavWarning is null ? null : new List<NavigationWarning> { p.NavWarning };
                st.Pages.Add(new PageState(p.Id, p.Name, p.Url, p.Status, p.SyncOn, p.IsPrimary, p.LastError, p.NavError, warnings));
                if (p.LastError is not null)
                {
                    st.Errors.Add(p.LastError);
                }
            }
            if (_rec is not null)
            {
                st.Recording = true;
                st.RecordSteps = _rec.Seq;
                st.RecordDir = _rec.Dir;
            }
            if (_replay is not null)
            {
                st.Replay = new ReplayState(_replay.Active, _replay.Done, _replay.Total, _replay.Skipped,
                    _replay.Err.Length > 0 ? _replay.Err : null, _replay.Failed);
            }
            return (st, pages);
        }
    }

    /// <summary>运行中页面的快照，供面板渲染（含宿主引用）。</summary>
    public List<PageRecord> PagesSnapshot() => SnapshotWithPages().Pages;

    /// <summary>任务实际使用的视图模式（MCP 启动的任务也按它布局）。</summary>
    public string TaskViewMode
    {
        get
        {
            lock (_mu)
            {
                return _taskViewMode;
            }
        }
    }

    public string PrimaryUrl
    {
        get
        {
            lock (_mu)
            {
                return _pages.TryGetValue(_primaryId, out var p) ? p.Url : string.Empty;
            }
        }
    }

    /// <summary>给录制器用的页面快照（截图目标）。</summary>
    public List<(string Name, PageRecord Page)> ShotTargets(string taskId)
    {
        lock (_mu)
        {
            var outList = new List<(string, PageRecord)>();
            if (_taskId != taskId || _status != "running")
            {
                return outList;
            }
            foreach (var id in _order)
            {
                if (_pages.TryGetValue(id, out var p) && !p.Closed)
                {
                    outList.Add((p.Name, p));
                }
            }
            return outList;
        }
    }

    /// <summary>录制会话的 session.json 内容（用启动时的真实设置，让证据自洽）。</summary>
    public object BuildRecordingSession()
    {
        lock (_mu)
        {
            var req = _lastRequest ?? new StartRequest();
            var pageList = _order.Select(id =>
            {
                var p = _pages[id];
                return new
                {
                    id = p.Id,
                    name = p.Name,
                    url = p.Url,
                    @base = p.Base,
                    resW = p.ResW,
                    resH = p.ResH,
                    isPrimary = p.IsPrimary,
                };
            }).ToList();
            return new
            {
                taskId = _taskId,
                startedAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
                viewMode = req.ViewMode,
                userAgent = req.UserAgent,
                shareStorage = req.ShareStorage,
                diagnostics = req.Diagnostics,
                primaryOnly = req.PrimaryOnly,
                syncDelayMs = req.SyncDelayMs,
                pages = pageList,
            };
        }
    }
}
