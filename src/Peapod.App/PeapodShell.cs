using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>
/// 根外壳：顶栏 + 设置面板 + 舞台 + 状态栏，并订阅引擎状态变化触发重绘。
/// </summary>
public sealed partial class PeapodShell : Component
{
    private readonly State<int> _rev = new(0);
    private readonly State<string> _lang;
    private readonly State<string> _themeMode;
    /// <summary>系统当前的深浅外观（仅在 themeMode=system 时生效）。</summary>
    private readonly State<bool> _systemDark = new(false);
    private IAppearancePreference? _appearance;
    private readonly State<bool> _showRecordings = new(false);
    private readonly State<string?> _panel = new((string?)null);
    private readonly State<bool> _showSettings = new(false);
    private AppServices? _services;
    private bool _subscribed;
    private string _scalePct = "100";
    private int _refreshPending;
    private string _defaultViewMode = "desktop";
    private bool _defaultShareStorage;
    private bool _defaultRecord;
    private bool _defaultPrimaryOnly;
    private bool _defaultDiagnostics;
    private string _defaultSyncDelay = "100";
    private bool _mcpWarnPrivate = true;
    private string _mcpAllowlist = string.Empty;
    private bool _defaultsApplied;

    public PeapodShell()
    {
        // 在构造阶段读取偏好，避免首帧 Build 里写 State 触发 AW1005 与额外重建。
        var lang = I18n.Normalize(LoadPreference("language", I18n.DefaultLang));
        if (lang.Length == 0)
        {
            lang = I18n.DefaultLang;
        }
        var theme = LoadPreference("theme", "system");
        if (theme is not ("system" or "light" or "dark"))
        {
            theme = "system";
        }
        var scale = LoadPreference("scale", "100");
        if (scale is not ("100" or "125" or "150"))
        {
            scale = "100";
        }
        _lang = new(lang);
        _themeMode = new(theme);
        _scalePct = scale;
        var viewMode = LoadPreference("defaults.viewMode", "desktop");
        _defaultViewMode = viewMode is "mobile" or "free" ? viewMode : "desktop";
        _defaultShareStorage = LoadPreference("defaults.shareStorage", "false") == "true";
        _defaultRecord = LoadPreference("defaults.record", "false") == "true";
        _defaultPrimaryOnly = LoadPreference("defaults.primaryOnly", "false") == "true";
        _defaultDiagnostics = LoadPreference("defaults.diagnostics", "false") == "true";
        var syncDelay = LoadPreference("defaults.syncDelay", "100");
        _defaultSyncDelay = PeapodEngine.SyncDelayOptions.Contains(syncDelay) ? syncDelay : "100";
        _mcpWarnPrivate = LoadPreference("mcp.warnPrivate", "true") != "false";
        _mcpAllowlist = LoadPreference("mcp.allowlist", string.Empty);
    }

    private void ApplyDefaultsToEngine(PeapodEngine engine)
    {
        if (_defaultsApplied)
        {
            return;
        }
        _defaultsApplied = true;
        engine.ViewMode = _defaultViewMode;
        engine.LastViewMode = _defaultViewMode;
        engine.ResW = _defaultViewMode == "mobile" ? 390 : 1280;
        engine.ResH = _defaultViewMode == "mobile" ? 844 : 800;
        foreach (var cfg in engine.Configs)
        {
            if (cfg.ResW == 1280 && cfg.ResH == 800)
            {
                cfg.ResW = engine.ResW;
                cfg.ResH = engine.ResH;
            }
        }
        engine.ShareStorage = _defaultShareStorage;
        engine.Record = _defaultRecord;
        engine.PrimaryOnly = _defaultPrimaryOnly;
        engine.Diagnostics = _defaultDiagnostics;
        engine.SyncDelay = _defaultSyncDelay;
        engine.SetNavigationPolicy(_mcpWarnPrivate, _mcpAllowlist);
    }

    public AppServices? Services { get; set; }

    // PropsEqual 由 AwAUI.Generators 生成；AdoptProps 需要额外维护引擎事件订阅，因此保留自定义实现。
    protected override void AdoptProps(Component other)
    {
        if (other is not PeapodShell o || ReferenceEquals(Services, o.Services))
        {
            return;
        }
        if (_subscribed && _services is not null)
        {
            _services.Engine.Changed -= OnEngineChanged;
            _subscribed = false;
        }
        Services = o.Services;
        _services = o.Services;
        if (_services is not null)
        {
            _services.Engine.Changed += OnEngineChanged;
            _subscribed = true;
            _services.Engine.SetLang(_lang.Value);
            _services.Engine.ScalePct = _scalePct;
            _services.Engine.ThemeMode = _themeMode.Value;
            ApplyDefaultsToEngine(_services.Engine);
        }
    }

    private static PreferencesStore? TryPreferences()
    {
        try
        {
            return DesktopServices.Preferences;
        }
        catch
        {
            return null;
        }
    }

    private static string LoadPreference(string key, string fallback)
    {
        try
        {
            return DesktopServices.Preferences.GetString(key, fallback) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private void PersistAppearance()
    {
        if (TryPreferences() is not { } prefs)
        {
            return;
        }
        try
        {
            if (!string.Equals(prefs.GetString("language"), _lang.Value, StringComparison.Ordinal))
            {
                prefs.SetString("language", _lang.Value);
            }
            if (!string.Equals(prefs.GetString("theme"), _themeMode.Value, StringComparison.Ordinal))
            {
                prefs.SetString("theme", _themeMode.Value);
            }
            if (!string.Equals(prefs.GetString("scale"), _scalePct, StringComparison.Ordinal))
            {
                prefs.SetString("scale", _scalePct);
            }
        }
        catch
        {
            // 偏好写入失败不影响当前会话。
        }
    }

    /// <summary>AwAUI 0.2.20+ 的 UIHost.ContentScale 提供整界面缩放（对应 Go 版 100/125/150%）。</summary>
    private void ApplyUiScale()
    {
        var host = Root?.Host;
        if (host is null)
        {
            return;
        }
        host.SetContentScale(int.TryParse(_scalePct, out var pct) ? pct / 100.0 : 1.0);
    }

    private void ChangeScale(string pct)
    {
        if (pct is not ("100" or "125" or "150"))
        {
            pct = "100";
        }
        _scalePct = pct;
        if (_services is not null)
        {
            _services.Engine.ScalePct = pct;
        }
        ApplyUiScale();
        PersistAppearance();
        _rev.Value++;
    }

    protected override void OnMount()
    {
        EnsureServices();
        if (Root is { } root)
        {
            AppServices.UiDispatcher = root.Host?.Dispatcher;
            ArcTheme.Attach(root);
            ApplyUiScale();
            // 系统深浅外观：框架提供 IAppearancePreference（Win32/macOS 有，无时保持浅色）。
            if (root.Host?.Window.GetFeature<IAppearancePreference>() is { } appearance)
            {
                _appearance = appearance;
                _systemDark.Value = appearance.PrefersDark;
                appearance.PrefersDarkChanged += OnSystemAppearanceChanged;
            }
            ApplyTheme();
        }
        // Arc 主题变量在 OnMount 才挂上：强制重绘一次，让首帧之后的绘制带上 --arc-* 变量。
        _rev.Value++;
    }

    private bool EffectiveDark => _themeMode.Value switch
    {
        "dark" => true,
        "light" => false,
        _ => _systemDark.Value,
    };

    private void ApplyTheme()
    {
        if (Root is not { } root)
        {
            return;
        }
        ArcTheme.Attach(root);
        // 桌面工具型界面使用 Compact 密度（28/34/40px），比默认 Comfortable 更接近 MyGo 版的紧凑观感。
        ArcTheme.Apply(t => t.Dark(EffectiveDark).Compact());
    }

    private void OnSystemAppearanceChanged(bool prefersDark)
    {
        void Update()
        {
            _systemDark.Value = prefersDark;
            if (_themeMode.Value != "system")
            {
                return;
            }
            ApplyTheme();
            _rev.Value++;
        }

        var dispatcher = Root?.Host?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(Update);
        }
        else
        {
            Update();
        }
    }

    /// <summary>system → light → dark → system。</summary>
    private static string NextThemeMode(string mode) => mode switch
    {
        "system" => "light",
        "light" => "dark",
        _ => "system",
    };

    /// <summary>首次 Build 可能早于 OnMount，因此服务解析与订阅在两处都会执行。</summary>
    private AppServices? EnsureServices()
    {
        _services ??= Services ?? AppServices.Instance;
        if (_services is null || _subscribed)
        {
            return _services;
        }
        _services.Engine.Changed += OnEngineChanged;
        _subscribed = true;
        _services.Engine.SetLang(_lang.Value);
        _services.Engine.ScalePct = _scalePct;
        _services.Engine.ThemeMode = _themeMode.Value;
        ApplyDefaultsToEngine(_services.Engine);
        return _services;
    }

    protected override void OnUnmount()
    {
        if (_subscribed && _services is not null)
        {
            _services.Engine.Changed -= OnEngineChanged;
            _subscribed = false;
        }
        if (_appearance is { } appearance)
        {
            appearance.PrefersDarkChanged -= OnSystemAppearanceChanged;
            _appearance = null;
        }
    }

    private void OnEngineChanged()
    {
        var dispatcher = Root?.Host?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            _rev.Value++;
            return;
        }
        // 引擎从回放/导航/录制等后台线程连续上报时合并成一次 UI 刷新，避免逐条 Post 造成整壳重复重建。
        if (Interlocked.Exchange(ref _refreshPending, 1) != 0)
        {
            return;
        }
        dispatcher.Post(() =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            _rev.Value++;
        });
    }

    protected override Node Build()
    {
        _ = _rev.Value;
        _ = _panel.Value;
        _ = _showSettings.Value;
        if (EnsureServices() is not { } services)
        {
            return new Text("Peapod: services unavailable");
        }
        _services = services;
        var engine = services.Engine;
        var (state, pages) = engine.SnapshotWithPages();
        var lang = _lang.Value;

        var stage = new Stage
        {
            Engine = engine,
            State = state,
            Pages = pages,
            Lang = lang,
            OnSelect = engine.SetActive,
            OnToggleRecordings = () => _showRecordings.Value = !_showRecordings.Value,
            OnOpenPanel = p =>
            {
                _showRecordings.Value = false;
                _panel.Value = p;
            },
        };

        var body = new Div
        {
            Style = "flex:1;min-width:0;min-height:0;width:100%;display:flex;position:relative;overflow:hidden;",
            Children =
            [
                new SetupPanel
                {
                    Engine = engine,
                    State = state,
                    Lang = lang,
                    OnStart = engine.StartTask,
                    OnStop = () => engine.StopTask(),
                    OnCancelStart = engine.CancelStart,
                    OnScaleChange = ChangeScale,
                    Changed = () => _rev.Value++,
                },
                stage,
                _showRecordings.Value
                    ? new RecordingsBrowser
                    {
                        Engine = engine,
                        Lang = lang,
                        Recording = state.Recording,
                        RecordDir = state.RecordDir,
                        OnClose = () => _showRecordings.Value = false,
                    }
                    : new Div(),
                _panel.Value switch
                {
                    "verify" => new VerificationPanel
                    {
                        Engine = engine,
                        Lang = lang,
                        OnClose = () => _panel.Value = null,
                    },
                    "pagediff" => new PageDiffPanel
                    {
                        Engine = engine,
                        Lang = lang,
                        OnClose = () => _panel.Value = null,
                    },
                    "flow" => new FlowPanel
                    {
                        Engine = engine,
                        Lang = lang,
                        Revision = _rev.Value,
                        OnClose = () => _panel.Value = null,
                    },
                    "evidence" => new EvidencePanel
                    {
                        Lang = lang,
                        Revision = _rev.Value,
                        OnClose = () => _panel.Value = null,
                    },
                    _ => new Div(),
                },
            ],
        };

        var runtimeHint = state.Pages.Count == 1
            ? Tr(lang, "ui.runtime.hint.single")
            : Tr(lang, "ui.runtime.hint", state.Pages.Count);
        var mcpLine = services.Mcp is { } mcp
            ? $"MCP {mcp.Url} · {runtimeHint}"
            : runtimeHint;

        var statusBar = new Div
        {
            Style = "flex:0 0 auto;display:flex;align-items:center;justify-content:space-between;gap:16px;padding:6px 14px;border-top:1px solid var(--arc-border);background-color:var(--arc-surface);font-size:11px;color:var(--arc-text-muted);",
            Children =
            [
                new Text(state.Notice.Length > 0 ? state.Notice : mcpLine)
                {
                    Style = "white-space:nowrap;overflow:hidden;text-overflow:ellipsis;min-width:0;",
                },
                new Text(Tr(lang, "status." + StatusKey(state.Status)))
                {
                    Style = "flex:0 0 auto;font-weight:600;color:var(--arc-foreground);",
                },
            ],
        };

        return new Div
        {
            Style = $"width:100%;height:100%;display:flex;flex-direction:column;background-color:var(--arc-background, #141414);color:var(--arc-foreground, #f2f2f2);{Ui.ScrollbarStyle}",
            Children =
            [
                new TopBar
                {
                    State = state,
                    Lang = lang,
                    Theme = _themeMode.Value,
                    McpUrl = services.Mcp?.Url,
                    OnLangChange = v =>
                    {
                        _lang.Value = v;
                        engine.SetLang(v);
                        PersistAppearance();
                        _rev.Value++;
                    },
                    OnCycleTheme = () =>
                    {
                        _themeMode.Value = NextThemeMode(_themeMode.Value);
                        engine.ThemeMode = _themeMode.Value;
                        ApplyTheme();
                        PersistAppearance();
                        _rev.Value++;
                    },
                    OnToggleRecordings = () => _showRecordings.Value = !_showRecordings.Value,
                    OnOpenSettings = () => _showSettings.Value = true,
                },
                body,
                statusBar,
                _showSettings.Value
                    ? new SettingsDialog
                    {
                        Lang = lang,
                        Theme = _themeMode.Value,
                        Scale = _scalePct,
                        ViewMode = engine.ViewMode,
                        ShareStorage = engine.ShareStorage,
                        Record = engine.Record,
                        PrimaryOnly = engine.PrimaryOnly,
                        Diagnostics = engine.Diagnostics,
                        SyncDelay = engine.SyncDelay,
                        McpWarnPrivate = engine.McpWarnPrivate,
                        McpAllowlist = engine.McpPrivateAllowlist,
                        OnClose = () => _showSettings.Value = false,
                        OnSave = SaveSettings,
                    }
                    : new Div(),
            ],
        };
    }

    private void SaveSettings(SettingsValues v)
    {
        if (_services is not { } services)
        {
            return;
        }
        var engine = services.Engine;
        _lang.Value = I18n.Normalize(v.Lang) is { Length: > 0 } normalizedLang ? normalizedLang : I18n.DefaultLang;
        _themeMode.Value = v.Theme is "system" or "light" or "dark" ? v.Theme : "system";
        _scalePct = v.Scale is "100" or "125" or "150" ? v.Scale : "100";
        var previousViewMode = _defaultViewMode;
        var nextViewMode = v.ViewMode is "mobile" or "free" ? v.ViewMode : "desktop";
        var modeChanged = previousViewMode != nextViewMode;
        var oldDefaultW = previousViewMode == "mobile" ? 390 : 1280;
        var oldDefaultH = previousViewMode == "mobile" ? 844 : 800;
        _defaultViewMode = nextViewMode;
        _defaultShareStorage = v.ShareStorage;
        _defaultRecord = v.Record;
        _defaultPrimaryOnly = v.PrimaryOnly;
        _defaultDiagnostics = v.Diagnostics;
        _defaultSyncDelay = PeapodEngine.SyncDelayOptions.Contains(v.SyncDelay) ? v.SyncDelay : "100";
        _mcpWarnPrivate = v.McpWarnPrivate;
        _mcpAllowlist = v.McpAllowlist ?? string.Empty;
        engine.SetLang(_lang.Value);
        engine.ScalePct = _scalePct;
        engine.ThemeMode = _themeMode.Value;
        engine.ViewMode = _defaultViewMode;
        engine.LastViewMode = _defaultViewMode;
        engine.ResW = _defaultViewMode == "mobile" ? 390 : 1280;
        engine.ResH = _defaultViewMode == "mobile" ? 844 : 800;
        if (modeChanged)
        {
            // 仅在默认视图模式真正改变时更新仍沿用旧默认分辨率的页面，保留自定义分辨率。
            foreach (var cfg in engine.Configs)
            {
                if (cfg.ResW == oldDefaultW && cfg.ResH == oldDefaultH)
                {
                    cfg.ResW = engine.ResW;
                    cfg.ResH = engine.ResH;
                }
            }
        }
        engine.ShareStorage = _defaultShareStorage;
        engine.Record = _defaultRecord;
        engine.PrimaryOnly = _defaultPrimaryOnly;
        engine.Diagnostics = _defaultDiagnostics;
        engine.SyncDelay = _defaultSyncDelay;
        engine.SetNavigationPolicy(_mcpWarnPrivate, _mcpAllowlist);
        ApplyTheme();
        ApplyUiScale();
        PersistSettings(v);
        engine.SetNotice(I18n.Tr(_lang.Value, "notice.settingsSaved"));
        _showSettings.Value = false;
        _rev.Value++;
    }

    private void PersistSettings(SettingsValues v)
    {
        if (TryPreferences() is not { } prefs)
        {
            return;
        }
        try
        {
            prefs.SetString("language", _lang.Value);
            prefs.SetString("theme", _themeMode.Value);
            prefs.SetString("scale", _scalePct);
            prefs.SetString("defaults.viewMode", _defaultViewMode);
            prefs.SetString("defaults.shareStorage", _defaultShareStorage ? "true" : "false");
            prefs.SetString("defaults.record", _defaultRecord ? "true" : "false");
            prefs.SetString("defaults.primaryOnly", _defaultPrimaryOnly ? "true" : "false");
            prefs.SetString("defaults.diagnostics", _defaultDiagnostics ? "true" : "false");
            prefs.SetString("defaults.syncDelay", _defaultSyncDelay);
            prefs.SetString("mcp.warnPrivate", _mcpWarnPrivate ? "true" : "false");
            prefs.SetString("mcp.allowlist", _mcpAllowlist);
        }
        catch
        {
        }
    }

    private static string StatusKey(string status) => status switch
    {
        "running" => "running",
        "starting" => "starting",
        "stopping" => "stopping",
        "cleanup-error" => "cleanupError",
        _ => "idle",
    };

    private static string Tr(string lang, string key, params object?[] args) => I18n.Tr(lang, key, args);
}
