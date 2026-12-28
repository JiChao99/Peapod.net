using System;
using System.Linq;
using System.Threading;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;

namespace Peapod;

/// <summary>
/// 根外壳：顶栏 + 可折叠侧栏 + 舞台（通知浮动层）+ 整页设置，并订阅引擎状态变化触发重绘。
/// </summary>
public sealed partial class PeapodShell : Component
{
    private const float SidebarWidth = 380f;

    private readonly State<int> _rev = new(0);
    private readonly State<string> _lang;
    private readonly State<string> _themeMode;
    /// <summary>系统当前的深浅外观（仅在 themeMode=system 时生效）。</summary>
    private readonly State<bool> _systemDark = new(false);
    private IAppearancePreference? _appearance;
    private readonly State<bool> _showRecordings = new(false);
    private readonly State<string?> _panel = new((string?)null);
    private readonly State<bool> _showSettings = new(false);
    private readonly State<bool> _sidebarCollapsed = new(false);
    private AppServices? _services;
    private bool _subscribed;
    private string _savedLang = "zh";
    private string _savedTheme = "system";
    private string _savedScale = "100";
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
    private bool _autoCollapseSidebar = true;
    private bool _sidebarAutoCollapsed;
    private string _lastStatus = "idle";
    private bool _defaultsApplied;
    private UIRoot? _keyRoot;

    private static readonly KeyGesture SidebarGesture = KeyGesture.Parse("Mod+B");
    private static readonly KeyGesture PrimaryActionGesture = KeyGesture.Parse("Mod+Enter");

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
        _savedLang = lang;
        _savedTheme = theme;
        _savedScale = scale;
        _scalePct = scale;
        _sidebarCollapsed = new(LoadPreference("workspace.sidebarCollapsed", "false") == "true");
        _autoCollapseSidebar = LoadPreference("workspace.autoCollapseSidebar", "true") != "false";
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
            _lastStatus = _services.Engine.Status;
            _services.Engine.SetLang(_lang.Value);
            _services.Engine.ScalePct = _scalePct;
            _services.Engine.ThemeMode = _themeMode.Value;
            ApplyDefaultsToEngine(_services.Engine);
        }
    }

    private static PreferencesStore? LoadPreferences()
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

    private PreferencesStore? CurrentPreferences()
    {
        try
        {
            return Root?.Platform.Preferences ?? DesktopServices.Preferences;
        }
        catch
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
    }

    private static string LoadPreference(string key, string fallback)
    {
        try
        {
            return LoadPreferences() is { } prefs ? prefs.GetString(key, fallback) ?? fallback : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private void PersistPreference(string key, string value)
    {
        if (CurrentPreferences() is not { } prefs)
        {
            return;
        }
        try
        {
            if (!string.Equals(prefs.GetString(key), value, StringComparison.Ordinal))
            {
                prefs.SetString(key, value);
            }
        }
        catch
        {
            // 偏好写入失败不影响当前会话。
        }
    }

    private void PersistSidebarCollapsed() =>
        PersistPreference("workspace.sidebarCollapsed", _sidebarCollapsed.Value ? "true" : "false");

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
        _savedScale = pct;
        if (_services is not null)
        {
            _services.Engine.ScalePct = pct;
        }
        ApplyUiScale();
        PersistPreference("scale", pct);
        _rev.Value++;
    }

    private void ToggleSidebar()
    {
        _sidebarCollapsed.Value = !_sidebarCollapsed.Value;
        _sidebarAutoCollapsed = false;
        PersistSidebarCollapsed();
        _rev.Value++;
    }

    private void OnTaskStatusChange(string prev, string next)
    {
        static bool Active(string s) => s is "starting" or "running" or "stopping";
        if (!Active(prev) && next is "starting" or "running")
        {
            if (_autoCollapseSidebar && !_sidebarCollapsed.Value)
            {
                _sidebarCollapsed.Value = true;
                _sidebarAutoCollapsed = true;
            }
        }
        if (next is "idle" or "cleanup-error" && _sidebarAutoCollapsed)
        {
            _sidebarCollapsed.Value = false;
            _sidebarAutoCollapsed = false;
        }
    }

    private void OpenSettings()
    {
        _showSettings.Value = true;
        _rev.Value++;
    }

    private void PreviewAppearance(string lang, string theme, string scale)
    {
        var normalizedLang = I18n.Normalize(lang) is { Length: > 0 } l ? l : I18n.DefaultLang;
        var normalizedTheme = theme is "system" or "light" or "dark" ? theme : "system";
        var normalizedScale = scale is "100" or "125" or "150" ? scale : "100";
        _lang.Value = normalizedLang;
        _themeMode.Value = normalizedTheme;
        _scalePct = normalizedScale;
        if (_services is not null)
        {
            _services.Engine.SetLang(normalizedLang);
            _services.Engine.ThemeMode = normalizedTheme;
            _services.Engine.ScalePct = normalizedScale;
        }
        ApplyTheme();
        ApplyUiScale();
        _rev.Value++;
    }

    private void CancelSettings()
    {
        if (!_showSettings.Value)
        {
            return;
        }
        _showSettings.Value = false;
        _lang.Value = _savedLang;
        _themeMode.Value = _savedTheme;
        _scalePct = _savedScale;
        if (_services is not null)
        {
            _services.Engine.SetLang(_savedLang);
            _services.Engine.ThemeMode = _savedTheme;
            _services.Engine.ScalePct = _savedScale;
        }
        ApplyTheme();
        ApplyUiScale();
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
            _keyRoot = root;
            _keyRoot.Input.PreviewKeyDown += OnPreviewKeyDown;
            // 系统深浅外观：优先使用 0.3 统一 Platform 服务，退回旧窗口特性。
            if ((Platform.Get<IAppearancePreference>() ?? root.Host?.Window.GetFeature<IAppearancePreference>()) is { } appearance)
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
        _lastStatus = _services.Engine.Status;
        _services.Engine.SetLang(_lang.Value);
        _services.Engine.ScalePct = _scalePct;
        _services.Engine.ThemeMode = _themeMode.Value;
        ApplyDefaultsToEngine(_services.Engine);
        return _services;
    }

    protected override void OnUnmount()
    {
        if (_keyRoot is not null)
        {
            _keyRoot.Input.PreviewKeyDown -= OnPreviewKeyDown;
            _keyRoot = null;
        }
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

    private void OnPreviewKeyDown(KeyEvent e)
    {
        if (e.DefaultPrevented)
        {
            return;
        }
        if (SidebarGesture.Matches(e))
        {
            if (!_showSettings.Value)
            {
                e.PreventDefault();
                ToggleSidebar();
            }
            return;
        }
        if (PrimaryActionGesture.Matches(e))
        {
            if (_showSettings.Value || _services is null)
            {
                return;
            }
            e.PreventDefault();
            switch (_services.Engine.Status)
            {
                case "idle":
                    _services.Engine.StartTask();
                    break;
                case "running":
                    _services.Engine.StopTask();
                    break;
                case "starting":
                    _services.Engine.CancelStart();
                    break;
            }
        }
    }

    private void OnEngineChanged()
    {
        var dispatcher = Root?.Host?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            HandleEngineChangedOnUi();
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
            HandleEngineChangedOnUi();
        });
    }

    private void HandleEngineChangedOnUi()
    {
        if (_services is { } services)
        {
            var next = services.Engine.Status;
            OnTaskStatusChange(_lastStatus, next);
            _lastStatus = next;
        }
        _rev.Value++;
    }

    protected override Node Build()
    {
        _ = _rev.Value;
        _ = _panel.Value;
        _ = _showSettings.Value;
        _ = _sidebarCollapsed.Value;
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
            SidebarCollapsed = _sidebarCollapsed.Value,
            OnSelect = engine.SetActive,
            OnToggleRecordings = () => _showRecordings.Value = !_showRecordings.Value,
            OnOpenPanel = p =>
            {
                _showRecordings.Value = false;
                _panel.Value = p;
            },
            OnStop = () => engine.StopTask(),
            OnCancelStart = engine.CancelStart,
        };

        var setupPanel = new SetupPanel
        {
            Engine = engine,
            State = state,
            Lang = lang,
            OnStart = engine.StartTask,
            OnStop = () => engine.StopTask(),
            OnCancelStart = engine.CancelStart,
            OnScaleChange = ChangeScale,
            Changed = () => _rev.Value++,
            OnToggleSidebar = ToggleSidebar,
        };

        var stageWrap = new Div
        {
            Style = "flex:1;min-width:0;min-height:0;display:flex;position:relative;",
            Children = [stage],
        };
        if (!_showSettings.Value && state.Notice.Length > 0)
        {
            stageWrap.Children.Add(BuildNoticeToast(engine, state.Notice, lang));
        }

        var sidebarWidth = _sidebarCollapsed.Value ? 0f : SidebarWidth;
        var sidebarWrap = new Div
        {
            Key = "sidebar-wrap",
            Style = $"width:{sidebarWidth:0.#}px;flex:0 0 auto;min-width:0;min-height:0;display:flex;align-items:stretch;overflow:hidden;transition:width 280ms cubic-bezier(0.22, 1, 0.36, 1);",
            Children = [setupPanel],
        };

        var workspaceRow = new Div
        {
            Style = "flex:1;min-width:0;min-height:0;display:flex;align-items:stretch;position:relative;overflow:hidden;",
            Children = [sidebarWrap, stageWrap],
        };

        var contentStyle = "flex:1;min-width:0;min-height:0;position:relative;display:flex;flex-direction:column;overflow:hidden;";
        if (_showSettings.Value)
        {
            contentStyle += "pointer-events:none;";
        }
        var content = new Div
        {
            Style = contentStyle,
            AriaHidden = _showSettings.Value ? true : null,
            Children =
            [
                workspaceRow,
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
        if (_showSettings.Value)
        {
            content.Attributes["inert"] = "true";
        }

        var workspace = new Div
        {
            Style = "flex:1;min-width:0;min-height:0;position:relative;display:flex;flex-direction:column;overflow:hidden;",
            Children = [content],
        };

        if (_sidebarCollapsed.Value && !_showSettings.Value)
        {
            workspace.Children.Add(BuildSidebarReveal(lang));
        }
        if (_showSettings.Value)
        {
            workspace.Children.Add(new SettingsPage
            {
                Lang = _lang.Value,
                Theme = _themeMode.Value,
                Scale = _scalePct,
                SavedLang = _savedLang,
                SavedTheme = _savedTheme,
                SavedScale = _savedScale,
                ViewMode = _defaultViewMode,
                ShareStorage = _defaultShareStorage,
                Record = _defaultRecord,
                PrimaryOnly = _defaultPrimaryOnly,
                Diagnostics = _defaultDiagnostics,
                SyncDelay = _defaultSyncDelay,
                McpWarnPrivate = _mcpWarnPrivate,
                McpAllowlist = _mcpAllowlist,
                AutoCollapseSidebar = _autoCollapseSidebar,
                Version = Cli.AppVersion,
                OnPreview = PreviewAppearance,
                OnSave = SaveSettings,
                OnCancel = CancelSettings,
            });
        }

        var topBar = new TopBar
        {
            State = state,
            Lang = lang,
            McpUrl = services.Mcp?.Url,
            IsSettingsOpen = _showSettings.Value,
            SidebarCollapsed = _sidebarCollapsed.Value,
            OnToggleSidebar = ToggleSidebar,
            OnOpenSettings = OpenSettings,
            OnCloseSettings = CancelSettings,
        };

        return new Div
        {
            Style = $"width:100%;height:100%;display:flex;flex-direction:column;background-color:var(--arc-background, #141414);color:var(--arc-foreground, #f2f2f2);{Ui.ScrollbarStyle}",
            Children = [topBar, workspace],
        };
    }

    private Node BuildNoticeToast(PeapodEngine engine, string notice, string lang)
    {
        var dismissLabel = I18n.Tr(lang, "ui.dismiss");
        return new Div
        {
            Style = "position:absolute;left:16px;right:16px;bottom:16px;display:flex;justify-content:flex-start;pointer-events:none;z-index:160;",
            Children =
            [
                new Div
                {
                    Key = "notice-toast",
                    Style = "pointer-events:auto;max-width:560px;display:flex;align-items:center;gap:10px;padding:10px 12px;border-radius:var(--arc-radius-panel);background-color:var(--arc-surface-raised);border:1px solid var(--arc-border);box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "width:28px;height:28px;border-radius:14px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-accent-subtle);flex:0 0 auto;",
                            Children = [new Icon(ArcIcons.Info) { Size = "15px" }],
                        },
                        new Text(notice)
                        {
                            Style = "font-size:13px;line-height:1.45;color:var(--arc-foreground);flex:1;min-width:0;white-space:normal;word-break:break-word;",
                        },
                        new Tooltip
                        {
                            Content = dismissLabel,
                            Side = AwAUI.Controls.Primitives.Side.Bottom,
                            DelayMs = 250,
                            Children =
                            [
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Ghost,
                                    Size = ControlSize.Small,
                                    OnClick = _ => engine.SetNotice(string.Empty),
                                    Rest = new AttributeDictionary
                                    {
                                        ["aria-label"] = dismissLabel,
                                        ["style"] = "width:24px;height:24px;min-height:24px;padding:0;justify-content:center;flex:0 0 auto;border-radius:var(--arc-radius-control);",
                                    },
                                    Children = [new Icon(ArcIcons.X) { Size = "13px" }],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }

    private Node BuildSidebarReveal(string lang)
    {
        var label = I18n.Tr(lang, "ui.sidebar.expandHint", Shortcuts.UseMacConventions ? "⌘" : "Ctrl");
        return new Div
        {
            Style = "position:absolute;left:0;top:50%;transform:translateY(-50%);z-index:40;",
            Children =
            [
                new Tooltip
                {
                    Content = label,
                    Side = AwAUI.Controls.Primitives.Side.Right,
                    DelayMs = 250,
                    Children =
                    [
                        new ArcButton
                        {
                            Variant = ButtonVariant.Secondary,
                            Size = ControlSize.Small,
                            OnClick = _ => ToggleSidebar(),
                            Rest = new AttributeDictionary
                            {
                                ["aria-label"] = label,
                                ["style"] = "width:24px;height:72px;min-height:72px;padding:0;justify-content:center;border-radius:0 var(--arc-radius-panel) var(--arc-radius-panel) 0;border-left:0;box-shadow:var(--arc-shadow-raised);",
                            },
                            Children = [new Icon(ArcIcons.PanelLeft) { Size = "16px" }],
                        },
                    ],
                },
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
        var lang = I18n.Normalize(v.Lang) is { Length: > 0 } normalizedLang ? normalizedLang : I18n.DefaultLang;
        var theme = v.Theme is "system" or "light" or "dark" ? v.Theme : "system";
        var scale = v.Scale is "100" or "125" or "150" ? v.Scale : "100";
        _savedLang = lang;
        _savedTheme = theme;
        _savedScale = scale;
        _lang.Value = lang;
        _themeMode.Value = theme;
        _scalePct = scale;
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
        _autoCollapseSidebar = v.AutoCollapseSidebar;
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
        if (CurrentPreferences() is not { } prefs)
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
            prefs.SetString("workspace.autoCollapseSidebar", _autoCollapseSidebar ? "true" : "false");
        }
        catch
        {
        }
    }
}
