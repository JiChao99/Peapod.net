using System;
using System.Collections.Generic;
using System.Linq;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;
using ArcSelect = AwA.Arc.Select;
using ArcTextarea = AwA.Arc.Textarea;

namespace Peapod;

public sealed record SettingsValues(
    string Lang,
    string Theme,
    string Scale,
    string ViewMode,
    bool ShareStorage,
    bool Record,
    bool PrimaryOnly,
    bool Diagnostics,
    string SyncDelay,
    bool McpWarnPrivate,
    string McpAllowlist,
    bool AutoCollapseSidebar);

/// <summary>
/// 整页设置视图：左侧偏好导航 + 右侧分节内容 + 固定底部操作栏。外观选项实时预览，
/// 取消会恢复已保存值，保存后才写入偏好（对齐 Go 版 0.20.x 整页设置体验）。
/// </summary>
public sealed partial class SettingsPage : Component
{
    private const float NavWidth = 236f;
    private const float NavCompact = 64f;
    private const float ContentMax = 760f;

    // 当前实时预览中的外观（由父级传入，用于本地化与主题预览后的重建）。
    public string Lang { get; set; } = "zh";
    public string Theme { get; set; } = "system";
    public string Scale { get; set; } = "100";

    // 已保存值：取消时恢复，脏状态比较基准。
    public string SavedLang { get; set; } = "zh";
    public string SavedTheme { get; set; } = "system";
    public string SavedScale { get; set; } = "100";
    public string ViewMode { get; set; } = "desktop";
    public bool ShareStorage { get; set; }
    public bool Record { get; set; }
    public bool PrimaryOnly { get; set; }
    public bool Diagnostics { get; set; }
    public string SyncDelay { get; set; } = "100";
    public bool McpWarnPrivate { get; set; } = true;
    public string McpAllowlist { get; set; } = string.Empty;
    public bool AutoCollapseSidebar { get; set; } = true;
    public string Version { get; set; } = string.Empty;

    public Action<string, string, string>? OnPreview { get; set; }
    public Action<SettingsValues>? OnSave { get; set; }
    public Action? OnCancel { get; set; }

    private readonly State<int> _section = new(0);
    private readonly State<string> _lang = new("zh");
    private readonly State<string> _theme = new("system");
    private readonly State<string> _scale = new("100");
    private readonly State<string> _viewMode = new("desktop");
    private readonly State<bool> _shareStorage = new(false);
    private readonly State<bool> _record = new(false);
    private readonly State<bool> _primaryOnly = new(false);
    private readonly State<bool> _diagnostics = new(false);
    private readonly State<string> _syncDelay = new("100");
    private readonly State<bool> _mcpWarnPrivate = new(true);
    private readonly State<string> _mcpAllowlist = new(string.Empty);
    private readonly State<bool> _autoCollapse = new(true);
    private bool _init;
    private UIRoot? _keyRoot;
    private static readonly KeyGesture SaveGesture = KeyGesture.Parse("Mod+S");

    private sealed record SectionDef(AwAUI.Svg.SvgDocument Icon, string TitleKey, string DescKey);

    private static readonly SectionDef[] Sections =
    [
        new(ArcIcons.Palette, "ui.settings.appearance", "ui.settings.appearanceDesc"),
        new(ArcIcons.PanelLeft, "ui.settings.workspace", "ui.settings.workspaceDesc"),
        new(ArcIcons.ListTodo, "ui.settings.defaults", "ui.settings.defaultsHint"),
        new(ArcIcons.ShieldCheck, "ui.settings.mcp", "ui.settings.mcpDesc"),
        new(ArcIcons.RefreshCw, "ui.settings.updates", "ui.settings.updatesDesc"),
    ];

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override void OnMount()
    {
        if (!_init)
        {
            _init = true;
            _lang.Value = SavedLang;
            _theme.Value = SavedTheme;
            _scale.Value = SavedScale;
            _viewMode.Value = ViewMode;
            _shareStorage.Value = ShareStorage;
            _record.Value = Record;
            _primaryOnly.Value = PrimaryOnly;
            _diagnostics.Value = Diagnostics;
            _syncDelay.Value = SyncDelay;
            _mcpWarnPrivate.Value = McpWarnPrivate;
            _mcpAllowlist.Value = McpAllowlist;
            _autoCollapse.Value = AutoCollapseSidebar;
        }
        _keyRoot = Root;
        if (_keyRoot is not null)
        {
            _keyRoot.Input.PreviewKeyDown += OnKeyDown;
        }
    }

    protected override void OnUnmount()
    {
        if (_keyRoot is not null)
        {
            _keyRoot.Input.PreviewKeyDown -= OnKeyDown;
            _keyRoot = null;
        }
    }

    private void OnKeyDown(KeyEvent e)
    {
        if (e.DefaultPrevented)
        {
            return;
        }
        if (e.PhysicalKey == PhysicalKey.Escape)
        {
            e.PreventDefault();
            OnCancel?.Invoke();
            return;
        }
        if (SaveGesture.Matches(e) && IsDirty())
        {
            e.PreventDefault();
            Submit();
        }
    }

    private bool IsDirty() =>
        !string.Equals(_lang.Value, SavedLang, StringComparison.Ordinal) ||
        !string.Equals(_theme.Value, SavedTheme, StringComparison.Ordinal) ||
        !string.Equals(_scale.Value, SavedScale, StringComparison.Ordinal) ||
        !string.Equals(_viewMode.Value, ViewMode, StringComparison.Ordinal) ||
        _shareStorage.Value != ShareStorage ||
        _record.Value != Record ||
        _primaryOnly.Value != PrimaryOnly ||
        _diagnostics.Value != Diagnostics ||
        !string.Equals(_syncDelay.Value, SyncDelay, StringComparison.Ordinal) ||
        _mcpWarnPrivate.Value != McpWarnPrivate ||
        !string.Equals(_mcpAllowlist.Value, McpAllowlist, StringComparison.Ordinal) ||
        _autoCollapse.Value != AutoCollapseSidebar;

    private void PreviewAppearance() => OnPreview?.Invoke(_lang.Value, _theme.Value, _scale.Value);

    private void Submit() => OnSave?.Invoke(new SettingsValues(
        _lang.Value,
        _theme.Value,
        _scale.Value,
        _viewMode.Value,
        _shareStorage.Value,
        _record.Value,
        _primaryOnly.Value,
        _diagnostics.Value,
        _syncDelay.Value,
        _mcpWarnPrivate.Value,
        _mcpAllowlist.Value,
        _autoCollapse.Value));

    private void ResetDraft()
    {
        _lang.Value = "zh";
        _theme.Value = "system";
        _scale.Value = "100";
        _viewMode.Value = "desktop";
        _shareStorage.Value = false;
        _record.Value = false;
        _primaryOnly.Value = false;
        _diagnostics.Value = false;
        _syncDelay.Value = "100";
        _mcpWarnPrivate.Value = true;
        _mcpAllowlist.Value = string.Empty;
        _autoCollapse.Value = true;
        PreviewAppearance();
    }

    private void SelectSection(int index)
    {
        if (_section.Value == index)
        {
            return;
        }
        _section.Value = index;
    }

    protected override Node Build()
    {
        _ = _section.Value;
        _ = _lang.Value;
        _ = _theme.Value;
        _ = _scale.Value;
        _ = _viewMode.Value;
        _ = _shareStorage.Value;
        _ = _record.Value;
        _ = _primaryOnly.Value;
        _ = _diagnostics.Value;
        _ = _syncDelay.Value;
        _ = _mcpWarnPrivate.Value;
        _ = _mcpAllowlist.Value;
        _ = _autoCollapse.Value;

        var index = Math.Clamp(_section.Value, 0, Sections.Length - 1);
        var section = Sections[index];
        var winW = AvailableWidth();
        var compact = winW < 860f;
        var navW = compact ? NavCompact : NavWidth;
        var contentW = Math.Min(ContentMax, Math.Max(300f, winW - navW - 72f));
        var dirty = IsDirty();

        return new Div
        {
            Style = "position:absolute;inset:0;z-index:230;display:flex;align-items:stretch;background-color:var(--arc-background);",
            Children =
            [
                BuildNav(section, compact, navW, dirty),
                BuildPane(section, contentW, dirty),
            ],
        };
    }

    private float AvailableWidth()
    {
        var host = Root?.Host;
        if (host is null)
        {
            return 1200f;
        }
        var scale = host.ContentScale;
        if (scale <= 0.05)
        {
            scale = 1;
        }
        return (float)(host.Window.ClientSize.Width / scale);
    }

    private Node BuildNav(SectionDef current, bool compact, float navW, bool dirty)
    {
        var root = new Div
        {
            Style = $"width:{navW:0.#}px;flex:0 0 {navW:0.#}px;min-height:0;display:flex;flex-direction:column;align-items:stretch;background-color:var(--arc-surface);border-right:1px solid var(--arc-border);",
        };
        if (compact)
        {
            var children = new NodeList
            {
                new Div
                {
                    Style = "height:34px;display:flex;align-items:center;justify-content:center;",
                    Children =
                    [
                        new Tooltip
                        {
                            Key = $"settings-nav-heading-{_section.Value}",
                            Content = Tr("ui.settings.navTitle"),
                            Side = AwAUI.Controls.Primitives.Side.Bottom,
                            DelayMs = 250,
                            Children = [new Icon(ArcIcons.Settings) { Key = "settings-nav-heading-icon", Size = "16px" }],
                        },
                    ],
                },
            };
            for (var i = 0; i < Sections.Length; i++)
            {
                var idx = i;
                var sec = Sections[i];
                var active = idx == _section.Value;
                var title = Tr(sec.TitleKey);
                var style = "width:44px;height:44px;min-height:44px;padding:0;justify-content:center;border-radius:var(--arc-radius-control);";
                if (active)
                {
                    style += "background-color:var(--arc-accent-subtle);color:var(--arc-accent);";
                }
                else
                {
                    style += "color:var(--arc-text-secondary);";
                }
                var item = new ArcButton
                {
                    Key = $"settings-nav-item-{sec.TitleKey}",
                    Variant = ButtonVariant.Ghost,
                    Size = ControlSize.Small,
                    OnClick = _ => SelectSection(idx),
                    Rest = new AttributeDictionary
                    {
                        ["aria-label"] = title,
                        ["aria-pressed"] = active ? "true" : "false",
                        ["style"] = style,
                    },
                    Children = [new Icon(sec.Icon) { Key = $"settings-nav-icon-{sec.TitleKey}", Size = "17px" }],
                };
                children.Add(new Tooltip
                {
                    Key = $"settings-nav-tip-{sec.TitleKey}",
                    Content = title,
                    Side = AwAUI.Controls.Primitives.Side.Bottom,
                    DelayMs = 250,
                    Children = [item],
                });
            }
            root.Children =
            [
                new Div
                {
                    Style = "flex:1;min-height:0;padding:10px 8px;display:flex;flex-direction:column;align-items:center;gap:6px;",
                    Children = children,
                },
            ];
            return root;
        }

        var navList = new NodeList
        {
            new Text(Tr("ui.settings.navTitle"))
            {
                Style = "font-size:11px;font-weight:600;letter-spacing:0.04em;color:var(--arc-text-muted);padding:0 10px 8px 10px;",
            },
        };
        for (var i = 0; i < Sections.Length; i++)
        {
            var idx = i;
            var sec = Sections[i];
            var active = idx == _section.Value;
            var title = Tr(sec.TitleKey);
            var style = "width:100%;height:40px;min-height:40px;padding:0 10px;gap:10px;justify-content:flex-start;border-radius:var(--arc-radius-control);";
            if (active)
            {
                style += "background-color:var(--arc-accent-subtle);color:var(--arc-accent);";
            }
            else
            {
                style += "color:var(--arc-text-secondary);";
            }
            navList.Add(new ArcButton
            {
                Key = $"settings-nav-item-{sec.TitleKey}",
                Variant = ButtonVariant.Ghost,
                Size = ControlSize.Small,
                OnClick = _ => SelectSection(idx),
                Rest = new AttributeDictionary
                {
                    ["aria-current"] = active ? "page" : null,
                    ["style"] = style,
                },
                Children =
                [
                    new Icon(sec.Icon) { Key = $"settings-nav-icon-{sec.TitleKey}", Size = "16px" },
                    new Text(title)
                    {
                        Style = $"font-size:13px;font-weight:{ (active ? 600 : 500) };white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                    },
                ],
            });
        }

        var hintKey = _section.Value == 0 ? "ui.settings.livePreview" : "ui.settings.saveHint";
        root.Children =
        [
            new Div
            {
                Style = "flex:1;min-height:0;padding:22px 12px 12px 12px;display:flex;flex-direction:column;gap:4px;align-items:stretch;",
                Children = navList,
            },
            new Div
            {
                Style = "flex:0 0 auto;padding:20px 20px 18px 20px;display:flex;flex-direction:column;gap:6px;align-items:flex-start;border-top:1px solid var(--arc-border);",
                Children =
                [
                    new Div
                    {
                        Style = "display:flex;gap:7px;align-items:flex-start;",
                        Children =
                        [
                            new Div
                            {
                                Style = "height:16px;display:flex;align-items:center;flex:0 0 auto;",
                                Children = [new Icon(ArcIcons.Info) { Size = "13px" }],
                            },
                            new Text(Tr(hintKey))
                            {
                                Style = "font-size:11px;line-height:1.45;color:var(--arc-text-muted);flex:1;min-width:0;white-space:normal;",
                            },
                        ],
                    },
                    new Text($"Peapod v{Version}")
                    {
                        Style = "font-size:11px;color:var(--arc-text-muted);",
                    },
                ],
            },
        ];
        return root;
    }

    private Node BuildPane(SectionDef section, float contentW, bool dirty)
    {
        var body = new NodeList();
        switch (_section.Value)
        {
            case 0:
                BuildAppearanceSection(body, contentW);
                break;
            case 1:
                BuildWorkspaceSection(body);
                break;
            case 2:
                BuildDefaultsSection(body);
                break;
            case 3:
                BuildMcpSection(body);
                break;
            default:
                BuildUpdatesSection(body);
                break;
        }

        var pane = new Div
        {
            Style = "flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;background-color:var(--arc-background);",
            Role = Role.TabPanel,
            AriaLabel = Tr(section.TitleKey),
        };
        pane.Children.Add(new Div
        {
            Style = "flex:0 0 auto;display:flex;justify-content:center;padding:28px 0 14px 0;",
            Children =
            [
                new Div
                {
                    Style = $"width:{contentW:0.#}px;display:flex;flex-direction:column;gap:6px;align-items:stretch;",
                    Children =
                    [
                        new Text(Tr(section.TitleKey))
                        {
                            Style = "font-size:24px;font-weight:700;color:var(--arc-foreground);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                        },
                        new Text(Tr(section.DescKey))
                        {
                            Style = "font-size:13px;line-height:1.5;color:var(--arc-text-muted);white-space:normal;",
                        },
                    ],
                },
            ],
        });
        pane.Children.Add(new ScrollArea
        {
            Key = "settings-scroll-" + _section.Value,
            Orientation = ScrollOrientation.Vertical,
            ShowFadeMask = true,
            Rest = new AttributeDictionary
            {
                ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;border-radius:0;",
            },
            Children =
            [
                new Div
                {
                    Style = "display:flex;justify-content:center;padding:6px 0 24px 0;",
                    Children =
                    [
                        new Div
                        {
                            Style = $"width:{contentW:0.#}px;display:flex;flex-direction:column;gap:14px;align-items:stretch;",
                            Children = body,
                        },
                    ],
                },
            ],
        });
        pane.Children.Add(BuildFooter(contentW, dirty));
        return pane;
    }

    private Node BuildFooter(float contentW, bool dirty)
    {
        var row = new NodeList();
        var reset = new ArcButton
        {
            Variant = ButtonVariant.Secondary,
            Size = ControlSize.Small,
            Disabled = !dirty,
            OnClick = _ => ResetDraft(),
            Children = [new Text(Tr("ui.settings.reset"))],
        };
        row.Add(reset);
        row.Add(new Div { Style = "flex:1;min-width:0;" });
        if (dirty && contentW >= 500f)
        {
            row.Add(new Div
            {
                Style = "display:flex;align-items:center;gap:6px;padding-right:4px;",
                Children =
                [
                    new Div
                    {
                        Style = "width:6px;height:6px;border-radius:3px;background-color:var(--arc-warning);flex:0 0 auto;",
                    },
                    new Text(Tr("ui.settings.unsaved"))
                    {
                        Style = "font-size:12px;color:var(--arc-text-muted);white-space:nowrap;",
                    },
                ],
            });
        }
        row.Add(new ArcButton
        {
            Variant = ButtonVariant.Ghost,
            Size = ControlSize.Small,
            OnClick = _ => OnCancel?.Invoke(),
            Children = [new Text(Tr(dirty ? "ui.cancel" : "ui.settings.close"))],
        });
        row.Add(new ArcButton
        {
            Variant = ButtonVariant.Primary,
            Size = ControlSize.Small,
            Disabled = !dirty,
            OnClick = _ => Submit(),
            Children = [new Text(Tr("ui.settings.save"))],
        });
        return new Div
        {
            Style = "flex:0 0 auto;display:flex;justify-content:center;border-top:1px solid var(--arc-border);background-color:var(--arc-surface);",
            Children =
            [
                new Div
                {
                    Style = $"width:{contentW:0.#}px;padding:14px 0;display:flex;align-items:center;gap:8px;",
                    Children = row,
                },
            ],
        };
    }

    private static Node Card(NodeList children) => new Div
    {
        Style = "display:flex;flex-direction:column;align-items:stretch;border:1px solid var(--arc-border);border-radius:var(--arc-radius-panel);background-color:var(--arc-surface);overflow:hidden;",
        Children = children,
    };

    private static Node Divider() => new Div
    {
        Style = "height:1px;align-self:stretch;background-color:var(--arc-border);",
    };

    private Node Row(string title, string desc, Node? control = null)
    {
        var labelChildren = new NodeList
        {
            new Text(title)
            {
                Style = "font-size:14px;font-weight:500;color:var(--arc-foreground);white-space:normal;",
            },
        };
        if (!string.IsNullOrEmpty(desc))
        {
            labelChildren.Add(new Text(desc)
            {
                Style = "font-size:12px;line-height:1.45;color:var(--arc-text-muted);white-space:normal;",
            });
        }
        var children = new NodeList
        {
            new Div
            {
                Style = "flex:1;min-width:0;display:flex;flex-direction:column;gap:3px;",
                Children = labelChildren,
            },
        };
        if (control is not null)
        {
            children.Add(new Div
            {
                Style = "flex:0 0 auto;display:flex;align-items:center;",
                Children = [control],
            });
        }
        return new Div
        {
            Style = "align-self:stretch;display:flex;align-items:center;gap:24px;padding:14px 16px;",
            Children = children,
        };
    }

    private Node Block(string title, string desc, Node? body)
    {
        var children = new NodeList
        {
            new Text(title)
            {
                Style = "font-size:14px;font-weight:500;color:var(--arc-foreground);white-space:normal;",
            },
        };
        if (!string.IsNullOrEmpty(desc))
        {
            children.Add(new Text(desc)
            {
                Style = "font-size:12px;line-height:1.45;color:var(--arc-text-muted);white-space:normal;",
            });
        }
        if (body is not null)
        {
            children.Add(new Div
            {
                Style = "align-self:stretch;padding:10px 0 0 0;display:flex;flex-direction:column;",
                Children = [body],
            });
        }
        return new Div
        {
            Style = "align-self:stretch;padding:14px 16px;display:flex;flex-direction:column;gap:4px;",
            Children = children,
        };
    }

    private Node SwitchRow(string title, string desc, bool value, Action<bool> changed) =>
        Row(title, desc, new Switch
        {
            Checked = value,
            CheckedChanged = changed,
            Rest = new AttributeDictionary
            {
                ["aria-label"] = title,
            },
        });

    private Node SelectControl(string value, IReadOnlyList<SelectOption> options, Action<string> changed, float width) =>
        new Div
        {
            Style = $"width:{width:0.#}px;display:flex;",
            Children =
            [
                new ArcSelect
                {
                    Value = value,
                    Size = ControlSize.Small,
                    Options = options,
                    ValueChanged = changed,
                },
            ],
        };

    private void BuildAppearanceSection(NodeList body, float contentW)
    {
        body.Add(Card(new NodeList
        {
            Row(
                Tr("ui.language"),
                Tr("ui.settings.languageHint"),
                SelectControl(
                    _lang.Value,
                    I18n.Languages.Select(l => new SelectOption(l, I18n.LanguageLabel(l))).ToList(),
                    v =>
                    {
                        if (string.Equals(v, _lang.Value, StringComparison.Ordinal))
                        {
                            return;
                        }
                        _lang.Value = v;
                        PreviewAppearance();
                    },
                    200f)),
            Divider(),
            Block(Tr("ui.theme"), Tr("ui.settings.themeHint"), ThemeTiles(contentW)),
            Divider(),
            Row(
                Tr("ui.scale"),
                Tr("ui.settings.scaleHint"),
                new Div
                {
                    Style = "width:220px;display:flex;",
                    Children =
                    [
                        new SegmentedControl
                        {
                            Value = _scale.Value,
                            FullWidth = true,
                            Size = ControlSize.Small,
                            Options =
                            [
                                new SegmentedOption("100", "100%"),
                                new SegmentedOption("125", "125%"),
                                new SegmentedOption("150", "150%"),
                            ],
                            ValueChanged = v =>
                            {
                                if (string.Equals(v, _scale.Value, StringComparison.Ordinal))
                                {
                                    return;
                                }
                                _scale.Value = v;
                                PreviewAppearance();
                            },
                        },
                    ],
                }),
        }));
    }

    private Node ThemeTiles(float contentW)
    {
        var innerW = contentW - 32f;
        var compact = innerW < 470f;
        var tileW = compact ? (innerW - 20f) / 3f : 150f;
        var options = new (string Value, string LabelKey, AwAUI.Svg.SvgDocument Icon)[]
        {
            ("system", "ui.theme.system", ArcIcons.SunMoon),
            ("light", "ui.theme.light", ArcIcons.Sun),
            ("dark", "ui.theme.dark", ArcIcons.Moon),
        };
        var row = new Div
        {
            Style = "display:flex;gap:10px;align-items:stretch;",
        };
        foreach (var opt in options)
        {
            var value = opt.Value;
            var active = string.Equals(_theme.Value, value, StringComparison.Ordinal);
            var label = Tr(opt.LabelKey);
            var previewChildren = new NodeList();
            if (value == "light")
            {
                previewChildren.Add(ThemeMiniPreview(false));
            }
            else if (value == "dark")
            {
                previewChildren.Add(ThemeMiniPreview(true));
            }
            else
            {
                previewChildren.Add(ThemeMiniPreview(false));
                previewChildren.Add(ThemeMiniPreview(true));
            }
            if (compact && active)
            {
                previewChildren.Add(new Div
                {
                    Style = "position:absolute;top:4px;right:4px;width:16px;height:16px;border-radius:8px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-accent);z-index:2;",
                    Children = [new Icon(ArcIcons.Check) { Key = $"theme-compact-check-{value}", Size = "11px" }],
                });
            }

            var labelRow = new Div
            {
                Style = "align-self:stretch;display:flex;align-items:center;gap:6px;" +
                        (compact ? "justify-content:center;" : string.Empty),
            };
            if (compact)
            {
                labelRow.Children.Add(new Text(label)
                {
                    Style = "font-size:12px;font-weight:500;color:var(--arc-foreground);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                });
            }
            else
            {
                labelRow.Children.Add(new Icon(opt.Icon)
                {
                    Key = $"theme-icon-{value}",
                    Size = "13px",
                });
                labelRow.Children.Add(new Text(label)
                {
                    Style = $"font-size:12px;font-weight:{(active ? 600 : 500)};color:var(--arc-foreground);flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                });
                labelRow.Children.Add(new Div
                {
                    Style = "width:16px;height:16px;border-radius:8px;display:flex;align-items:center;justify-content:center;flex:0 0 auto;" +
                            (active ? "background-color:var(--arc-accent);" : "background-color:transparent;"),
                    Children = active
                        ? [new Icon(ArcIcons.Check) { Key = $"theme-check-{value}", Size = "11px" }]
                        : [],
                });
            }

            var tile = new Div
            {
                Style = $"box-sizing:border-box;width:{tileW:0.#}px;height:104px;padding:8px;display:flex;flex-direction:column;align-items:stretch;justify-content:flex-start;gap:8px;border-radius:var(--arc-radius-panel);cursor:pointer;transition:border-color 140ms, background-color 140ms;" +
                        (active
                            ? "border:2px solid var(--arc-accent);background-color:var(--arc-accent-subtle);"
                            : "border:1px solid var(--arc-border);background-color:var(--arc-surface-muted);"),
                Role = Role.Radio,
                AriaLabel = label,
                TabIndex = 0,
                OnClick = _ =>
                {
                    if (!string.Equals(_theme.Value, value, StringComparison.Ordinal))
                    {
                        _theme.Value = value;
                        PreviewAppearance();
                    }
                },
                OnKeyDown = e =>
                {
                    if (e.Key is "Enter" or " ")
                    {
                        e.PreventDefault();
                        if (!string.Equals(_theme.Value, value, StringComparison.Ordinal))
                        {
                            _theme.Value = value;
                            PreviewAppearance();
                        }
                    }
                },
                Children =
                [
                    new Div
                    {
                        Style = "position:relative;height:56px;align-self:stretch;display:flex;overflow:hidden;border-radius:6px;border:1px solid var(--arc-border);",
                        Children = previewChildren,
                    },
                    labelRow,
                ],
            };
            tile.Attributes["aria-checked"] = active ? "true" : "false";
            row.Children.Add(tile);
        }
        return row;
    }

    private static Node ThemeMiniPreview(bool dark)
    {
        var bg = dark ? "#151619" : "#f4f5f7";
        var top = dark ? "#26272c" : "#ffffff";
        var side = dark ? "#1f2024" : "#e9ecf0";
        var bar = dark ? "#565962" : "#cacfd7";
        var barSoft = dark ? "#3e4048" : "#dee1e7";
        var accent = dark ? "#54c470" : "#2c9a48";
        return new Div
        {
            Style = $"flex:1;min-width:0;height:56px;display:flex;flex-direction:column;background-color:{bg};",
            Children =
            [
                new Div
                {
                    Style = $"height:13px;flex:0 0 auto;background-color:{top};display:flex;align-items:center;gap:4px;padding:0 5px;",
                    Children =
                    [
                        new Div
                        {
                            Style = $"width:4px;height:4px;border-radius:2px;background-color:{accent};flex:0 0 auto;",
                        },
                        new Div
                        {
                            Style = $"width:18px;height:4px;border-radius:2px;background-color:{bar};",
                        },
                    ],
                },
                new Div
                {
                    Style = "flex:1;min-height:0;display:flex;align-items:stretch;",
                    Children =
                    [
                        new Div
                        {
                            Style = $"width:21px;flex:0 0 auto;display:flex;flex-direction:column;gap:4px;padding:5px 6px;background-color:{side};",
                            Children =
                            [
                                new Div
                                {
                                    Style = $"height:3px;align-self:stretch;border-radius:2px;background-color:{bar};",
                                },
                                new Div
                                {
                                    Style = $"height:3px;width:55%;border-radius:2px;background-color:{barSoft};",
                                },
                            ],
                        },
                        new Div
                        {
                            Style = "flex:1;min-width:0;display:flex;flex-direction:column;gap:4px;padding:7px 6px 6px 8px;",
                            Children =
                            [
                                new Div
                                {
                                    Style = $"height:5px;width:68%;border-radius:2px;background-color:{bar};",
                                },
                                new Div
                                {
                                    Style = $"height:4px;align-self:stretch;border-radius:2px;background-color:{barSoft};",
                                },
                                new Div
                                {
                                    Style = "display:flex;gap:4px;align-self:stretch;",
                                    Children =
                                    [
                                        new Div
                                        {
                                            Style = $"width:42%;height:9px;border-radius:3px;background-color:{accent};",
                                        },
                                        new Div
                                        {
                                            Style = $"width:26%;height:9px;border-radius:3px;background-color:{barSoft};",
                                        },
                                    ],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }

    private string PrimaryModifier() => Shortcuts.UseMacConventions ? "⌘" : "Ctrl";

    private Node Keycaps(params string[] keys)
    {
        var row = new Div
        {
            Style = "display:flex;gap:4px;align-items:center;",
        };
        foreach (var key in keys)
        {
            row.Children.Add(new Div
            {
                Style = "height:26px;padding:0 8px;display:flex;align-items:center;justify-content:center;border-radius:6px;background-color:var(--arc-background);border:1px solid var(--arc-border);",
                Children =
                [
                    new Text(key)
                    {
                        Style = "font-size:11px;font-weight:500;color:var(--arc-text-secondary);white-space:nowrap;",
                    },
                ],
            });
        }
        return row;
    }

    private void BuildWorkspaceSection(NodeList body)
    {
        body.Add(Card(new NodeList
        {
            SwitchRow(
                Tr("ui.settings.autoCollapse"),
                Tr("ui.settings.autoCollapseHint"),
                _autoCollapse.Value,
                v => _autoCollapse.Value = v),
            Divider(),
            Row(
                Tr("ui.settings.sidebarShortcut"),
                Tr("ui.settings.sidebarShortcutHint"),
                Keycaps(PrimaryModifier(), "B")),
        }));
        body.Add(new Div
        {
            Style = "display:flex;gap:8px;align-items:flex-start;padding:2px 4px;",
            Children =
            [
                new Div
                {
                    Style = "height:18px;display:flex;align-items:center;flex:0 0 auto;",
                    Children = [new Icon(ArcIcons.PanelLeft) { Size = "14px" }],
                },
                new Text(Tr("ui.settings.sidebarTip"))
                {
                    Style = "font-size:12px;line-height:1.45;color:var(--arc-text-muted);flex:1;min-width:0;white-space:normal;",
                },
            ],
        });
    }

    private void BuildDefaultsSection(NodeList body)
    {
        body.Add(Card(new NodeList
        {
            Row(
                Tr("ui.viewMode"),
                Tr("ui.settings.defaultViewModeHint"),
                SelectControl(
                    _viewMode.Value,
                    [
                        new SelectOption("desktop", Tr("ui.viewMode.desktop")),
                        new SelectOption("mobile", Tr("ui.viewMode.mobile")),
                        new SelectOption("free", Tr("ui.viewMode.free")),
                    ],
                    v => _viewMode.Value = v,
                    230f)),
            Divider(),
            Row(
                Tr("ui.syncDelay"),
                Tr("ui.settings.syncDelayHint"),
                SelectControl(
                    _syncDelay.Value,
                    PeapodEngine.SyncDelayOptions
                        .Select(v => new SelectOption(v, Tr("ui.syncDelay." + v)))
                        .ToList(),
                    v => _syncDelay.Value = v,
                    220f)),
        }));
        body.Add(Card(new NodeList
        {
            SwitchRow(Tr("ui.shareStorage"), Tr("ui.shareStorage.hint"), _shareStorage.Value, v => _shareStorage.Value = v),
            Divider(),
            SwitchRow(Tr("ui.primaryOnly"), Tr("ui.primaryOnly.hint"), _primaryOnly.Value, v => _primaryOnly.Value = v),
            Divider(),
            SwitchRow(Tr("ui.record"), Tr("ui.record.hint"), _record.Value, v => _record.Value = v),
            Divider(),
            SwitchRow(Tr("ui.diagnostics"), Tr("ui.diagnostics.hint"), _diagnostics.Value, v => _diagnostics.Value = v),
        }));
    }

    private void BuildMcpSection(NodeList body)
    {
        body.Add(Card(new NodeList
        {
            SwitchRow(
                Tr("ui.settings.mcpWarnPrivate"),
                Tr("ui.settings.mcpWarnPrivateHint"),
                _mcpWarnPrivate.Value,
                v => _mcpWarnPrivate.Value = v),
            Divider(),
            Block(
                Tr("ui.settings.mcpAllowlist"),
                Tr("ui.settings.mcpAllowlistHint"),
                new ArcTextarea
                {
                    Value = _mcpAllowlist.Value,
                    Placeholder = Tr("ui.settings.mcpAllowlistPlaceholder"),
                    Rows = 3,
                    ValueChanged = v => _mcpAllowlist.Value = v,
                    Rest = new AttributeDictionary
                    {
                        ["style"] = "width:100%;box-sizing:border-box;",
                    },
                }),
        }));
    }

    private void BuildUpdatesSection(NodeList body)
    {
        body.Add(Card(new NodeList
        {
            Row(
                Tr("ui.update.current", Version),
                Tr("ui.settings.versionHint"),
                new ArcButton
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    OnClick = _ => OpenReleases(),
                    Children = [new Text(Tr("ui.update.releases"))],
                }),
        }));
    }

    private void OpenReleases() => _ = OpenReleasesAsync();

    private async Task OpenReleasesAsync()
    {
        try
        {
            await Platform.Launcher.LaunchUriAsync(new Uri("https://github.com/JiChao99/Peapod.net/releases"));
        }
        catch
        {
            // 打开浏览器失败不影响设置页。
        }
    }
}
