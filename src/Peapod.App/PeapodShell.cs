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
    private readonly State<string> _lang = new(I18n.DefaultLang);
    /// <summary>主题模式：system | light | dark（与 Go 版 themeMode 一致）。</summary>
    private readonly State<string> _themeMode = new("system");
    /// <summary>系统当前的深浅外观（仅在 themeMode=system 时生效）。</summary>
    private readonly State<bool> _systemDark = new(false);
    private IAppearancePreference? _appearance;
    private readonly State<bool> _showRecordings = new(false);
    private AppServices? _services;
    private bool _subscribed;
    private int _refreshPending;

    public AppServices? Services { get; set; }

    protected override bool PropsEqual(Component other)
    {
        if (other is not PeapodShell o) return false;
        return EqualityComparer<AppServices?>.Default.Equals(Services, o.Services);
    }

    protected override void AdoptProps(Component other)
    {
        if (other is not PeapodShell o || ReferenceEquals(Services, o.Services)) return;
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
        }
    }

    protected override void OnMount()
    {
        EnsureServices();
        if (Root is { } root)
        {
            AppServices.UiDispatcher = root.Host?.Dispatcher;
            ArcTheme.Attach(root);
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
                    Changed = () => _rev.Value++,
                },
                stage,
                _showRecordings.Value
                    ? new RecordingsBrowser
                    {
                        Engine = engine,
                        Lang = lang,
                        OnClose = () => _showRecordings.Value = false,
                    }
                    : new Div(),
            ],
        };

        var mcpLine = services.Mcp is { } mcp
            ? $"MCP {mcp.Url} · {Tr(lang, "ui.runtime.hint", state.Pages.Count)}"
            : Tr(lang, "ui.runtime.hint", state.Pages.Count);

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
                        _rev.Value++;
                    },
                    OnCycleTheme = () =>
                    {
                        _themeMode.Value = NextThemeMode(_themeMode.Value);
                        ApplyTheme();
                        _rev.Value++;
                    },
                    OnToggleRecordings = () => _showRecordings.Value = !_showRecordings.Value,
                },
                body,
                statusBar,
            ],
        };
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
