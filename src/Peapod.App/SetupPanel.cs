using System;
using System.Linq;
using AwA.Arc;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;
using ArcInput = AwA.Arc.Input;
using ArcSelect = AwA.Arc.Select;

namespace Peapod;

/// <summary>
/// 左侧设置面板：基础模式保留视图模式、界面缩放与页面列表；专业模式再展开模板、UA、存储/录制与截图。
/// 所有控件优先使用 AwA.Arc 现成组件（Field / Input / NumberField / Select / Switch / Tooltip / ScrollArea）。
/// </summary>
public sealed partial class SetupPanel : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public AppState State { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public Action? OnStart { get; set; }
    public Action? OnStop { get; set; }
    public Action? OnCancelStart { get; set; }
    public Action<string>? OnScaleChange { get; set; }
    public Action? Changed { get; set; }
    public Action? OnToggleSidebar { get; set; }

    private readonly State<string> _mode = new("basic");
    private readonly State<bool> _bulkOpen = new(false);
    private readonly State<string> _bulkText = new(string.Empty);
    private readonly State<List<string>> _profiles = new(new List<string>());
    private readonly State<string> _profileSel = new(string.Empty);
    private readonly State<string> _profileName = new(string.Empty);
    private readonly State<List<RecentTask>> _recents = new(new List<RecentTask>());
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);

    protected override void OnMount()
    {
        _profiles.Value = ProfileStore.List();
        _recents.Value = RecentTaskStore.Load();
    }

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        _ = _mode.Value;
        _ = _bulkOpen.Value;
        _ = _bulkText.Value;
        _ = _profileSel.Value;
        _ = _profileName.Value;
        _ = _recents.Value;
        bool pro = _mode.Value == "pro";
        var running = State.Status is "running" or "starting" or "stopping";
        var templateMode = !string.IsNullOrWhiteSpace(Engine.Template);
        var children = new NodeList();

        // ---- 配置模式（对齐 Go 版基础/专业分层，避免首屏堆满高级参数） ----
        children.Add(new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:10px;",
            Children =
            [
                SectionLabel(Tr("ui.mode")),
                new Div
                {
                    Style = "width:124px;display:flex;",
                    Children =
                    [
                        new SegmentedControl
                        {
                            Value = _mode.Value,
                            FullWidth = true,
                            Size = ControlSize.Small,
                            Options =
                            [
                                new SegmentedOption("basic", Tr("ui.mode.basic")),
                                new SegmentedOption("pro", Tr("ui.mode.pro")),
                            ],
                            ValueChanged = v =>
                            {
                                _mode.Value = v;
                                Refresh();
                            },
                        },
                    ],
                },
            ],
        });

        // ---- 视图模式 ----
        children.Add(SectionLabelWithHelp(Tr("ui.viewMode"), Tr("ui.viewMode.hint")));
        children.Add(new SegmentedControl
        {
            Value = Engine.ViewMode,
            FullWidth = true,
            Size = ControlSize.Small,
            Options =
            [
                new SegmentedOption("desktop", Tr("ui.viewMode.desktop")),
                new SegmentedOption("mobile", Tr("ui.viewMode.mobile")),
                new SegmentedOption("free", Tr("ui.viewMode.free")),
            ],
            ValueChanged = v =>
            {
                Engine.ViewMode = v;
                Engine.ResW = v == "mobile" ? 390 : 1280;
                Engine.ResH = v == "mobile" ? 844 : 800;
                foreach (var cfg in Engine.Configs)
                {
                    cfg.ResW = Engine.ResW;
                    cfg.ResH = Engine.ResH;
                }
                Refresh();
            },
        });

        // ---- 界面缩放（AwAUI UIHost.ContentScale，对应 Go 版 100/125/150%） ----
        children.Add(SectionLabel(Tr("ui.scale")));
        children.Add(new SegmentedControl
        {
            Value = Engine.ScalePct,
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
                Engine.ScalePct = v;
                OnScaleChange?.Invoke(v);
                Refresh();
            },
        });

        // ---- 最近 MCP 调用 ----
        var mcpCalls = Engine.McpCallsSnapshot();
        if (mcpCalls.Count > 0)
        {
            children.Add(SectionLabel(Tr("ui.mcpLog")));
            foreach (var call in mcpCalls.AsEnumerable().Reverse().Take(5))
            {
                children.Add(new Div
                {
                    Style = "display:flex;align-items:center;gap:6px;padding:4px 8px;border:1px solid var(--arc-border);border-radius:8px;font-size:11px;background-color:var(--arc-surface);",
                    Children =
                    [
                        new Text(call.At) { Style = "color:var(--arc-text-muted);" },
                        new Text(call.Name) { Style = "font-weight:600;white-space:nowrap;" },
                        new Badge
                        {
                            Key = "mcp-" + call.At + "-" + call.Name,
                            Variant = call.Ok ? BadgeVariant.Success : BadgeVariant.Danger,
                            Children = [new Text(call.Ok ? "OK" : "ERR")],
                        },
                        new Text(call.Detail) { Style = "flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;color:var(--arc-text-muted);" },
                    ],
                });
            }
        }

        // ---- 最近任务 ----
        if (_recents.Value.Count > 0)
        {
            children.Add(SectionLabel(Tr("ui.recent")));
            foreach (var recent in _recents.Value)
            {
                var title = recent.Title;
                var modeLabel = recent.Profile.ViewMode switch
                {
                    "mobile" => Tr("ui.viewMode.mobile"),
                    "free" => Tr("ui.viewMode.free"),
                    _ => Tr("ui.viewMode.desktop"),
                };
                var pageCount = recent.Profile.Pages.Count;
                var meta = pageCount == 1 ? Tr("ui.recent.metaOne", modeLabel) : Tr("ui.recent.meta", pageCount, modeLabel);
                var tip = title;
                if (meta.Length > 0)
                {
                    tip += " · " + meta;
                }
                if (recent.Profile.Pages.Count > 0 && recent.Profile.Pages[0].Url.Length > 0)
                {
                    tip += " · " + recent.Profile.Pages[0].Url;
                }
                var card = new Card
                {
                    Key = "recent-" + recent.SavedAt + "-" + title,
                    Interactive = true,
                    OnClick = _ =>
                    {
                        var err = Engine.ApplyRecentTask(recent);
                        if (err is not null)
                        {
                            Engine.SetNotice(err);
                        }
                        else
                        {
                            _collapsed.Clear();
                            Engine.SetNotice(Tr("notice.recentLoaded", title));
                            Refresh();
                        }
                    },
                    Rest = new AttributeDictionary { ["style"] = "flex:1;min-width:0;" },
                    Children =
                    [
                        new Div
                        {
                            Style = "min-height:34px;box-sizing:border-box;padding:7px 10px;display:flex;align-items:center;gap:8px;",
                            Children =
                            [
                                new Icon(ArcIcons.Clock3) { Key = "recent-icon-" + recent.SavedAt, Size = "14px" },
                                new Text(title)
                                {
                                    Style = "font-size:13px;font-weight:600;max-width:140px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex:0 0 auto;",
                                },
                                new Text("· " + meta)
                                {
                                    Style = "font-size:11px;color:var(--arc-text-muted);flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                                },
                                new Icon(ArcIcons.ChevronRight) { Key = "recent-chevron-" + recent.SavedAt, Size = "14px" },
                            ],
                        },
                    ],
                };
                children.Add(new Tooltip
                {
                    Key = "recent-tooltip-" + recent.SavedAt,
                    Content = tip,
                    Side = AwAUI.Controls.Primitives.Side.Bottom,
                    DelayMs = 300,
                    Children = [card],
                });
            }
        }

        // ---- 页面列表 ----
        children.Add(new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:8px;margin-top:2px;",
            Children =
            [
                SectionLabelWithHelp(Tr("ui.pages", Engine.Configs.Count), templateMode ? Tr("ui.pages.hintTemplate") : Tr("ui.pages.hint")),
                new Div
                {
                    Style = "display:flex;align-items:center;gap:4px;",
                    Children =
                    [
                        pro && Engine.Configs.Count > 1
                            ? new ArcButton
                            {
                                Variant = ButtonVariant.Ghost,
                                Size = ControlSize.Small,
                                OnClick = _ =>
                                {
                                    var collapse = Engine.Configs.Any(c => !_collapsed.Contains(c.Id));
                                    foreach (var c in Engine.Configs)
                                    {
                                        if (collapse)
                                        {
                                            _collapsed.Add(c.Id);
                                        }
                                        else
                                        {
                                            _collapsed.Remove(c.Id);
                                        }
                                    }
                                    Refresh();
                                },
                                Children = [new Text(Tr(Engine.Configs.Any(c => !_collapsed.Contains(c.Id)) ? "ui.page.collapseAll" : "ui.page.expandAll"))],
                            }
                            : new Div(),
                        new ArcButton
                        {
                            Variant = ButtonVariant.Ghost,
                            Size = ControlSize.Small,
                            Disabled = running || templateMode || Engine.Configs.Count >= 10,
                            OnClick = _ => _bulkOpen.Value = !_bulkOpen.Value,
                            Children = [new Text(Tr("ui.bulk.open"))],
                        },
                        Ui.IconButton(
                            ArcIcons.Plus,
                            Tr("ui.addPage"),
                            _ =>
                            {
                                Engine.AddPage();
                                Refresh();
                            },
                            disabled: running || Engine.Configs.Count >= 10),
                    ],
                },
            ],
        });
        if (_bulkOpen.Value && !templateMode)
        {
            children.Add(BulkAddCard(running));
        }
        for (var i = 0; i < Engine.Configs.Count; i++)
        {
            children.Add(PageRow(Engine.Configs[i], i, templateMode, running, pro));
        }

        if (pro)
        {
            children.Add(ProfileCard(running));

            // ---- URL 模板 ----
            children.Add(new Field
            {
                Label = Tr("ui.template"),
                Description = Tr("ui.template.hint"),
                Size = ControlSize.Small,
                Children =
                [
                    new ArcInput
                    {
                        Value = Engine.Template,
                        Placeholder = Tr("ui.template.placeholder"),
                        Size = ControlSize.Small,
                        ValueChanged = v => Engine.Template = v,
                        OnChange = _ =>
                        {
                            if (!string.IsNullOrWhiteSpace(Engine.Template) && Engine.MigrateConfigsIntoTemplate())
                            {
                                Engine.SetNotice(Tr("notice.templateMigrated"));
                            }
                            Refresh();
                        },
                    },
                ],
            });

            // ---- User-Agent ----
            children.Add(new Field
            {
                Label = Tr("ui.ua"),
                Description = Tr("ui.ua.hint"),
                Size = ControlSize.Small,
                Children =
                [
                    new ArcSelect
                    {
                        Value = Engine.UaPreset,
                        Size = ControlSize.Small,
                        Options = UserAgents.Presets
                            .Select(p => new SelectOption(p.Key, Tr("ui.ua." + p.Key)))
                            .ToList(),
                        ValueChanged = v =>
                        {
                            Engine.UaPreset = v;
                            Refresh();
                        },
                    },
                ],
            });
            if (Engine.UaPreset == UserAgents.Custom)
            {
                children.Add(new ArcInput
                {
                    Value = Engine.UaCustom,
                    Placeholder = Tr("ui.ua.custom.placeholder"),
                    Size = ControlSize.Small,
                    ValueChanged = v => Engine.UaCustom = v,
                });
            }

            // ---- 同步节奏 ----
            children.Add(new Field
            {
                Label = Tr("ui.syncDelay"),
                Description = Tr("ui.syncDelay.hint"),
                Size = ControlSize.Small,
                Children =
                [
                    new ArcSelect
                    {
                        Value = Engine.SyncDelay,
                        Size = ControlSize.Small,
                        Disabled = running,
                        Options = PeapodEngine.SyncDelayOptions
                            .Select(v => new SelectOption(v, Tr("ui.syncDelay." + v)))
                            .ToList(),
                        ValueChanged = v =>
                        {
                            Engine.SyncDelay = v;
                            Refresh();
                        },
                    },
                ],
            });

            // ---- 存储与录制 ----
            children.Add(new Card
            {
                Children =
                [
                    new Div
                    {
                        Style = "padding:10px;display:flex;flex-direction:column;gap:10px;",
                        Children =
                        [
                            OptionSwitch(
                                Tr("ui.shareStorage"),
                                Tr("ui.shareStorage.hint"),
                                Engine.ShareStorage,
                                running,
                                v => Engine.ShareStorage = v),
                            OptionSwitch(
                                Tr("ui.primaryOnly"),
                                Tr("ui.primaryOnly.hint"),
                                Engine.PrimaryOnly,
                                running,
                                v => Engine.PrimaryOnly = v),
                            OptionSwitch(
                                Tr("ui.record"),
                                Tr("ui.record.hint"),
                                Engine.Record,
                                running,
                                v => Engine.Record = v),
                            OptionSwitch(
                                Tr("ui.diagnostics"),
                                Tr("ui.diagnostics.hint"),
                                Engine.Diagnostics,
                                running,
                                v => Engine.Diagnostics = v),
                        ],
                    },
                ],
            });

            // ---- 批量截图 ----
            children.Add(new Field
            {
                Label = Tr("ui.shot"),
                Description = Tr("ui.shot.hint"),
                Size = ControlSize.Small,
                Children =
                [
                    new Div
                    {
                        Style = "display:flex;gap:8px;align-items:center;",
                        Children =
                        [
                            new Div
                            {
                                Style = "flex:1;min-width:0;display:flex;",
                                Children =
                                [
                                    new ArcInput
                                    {
                                        Value = Engine.ShotName,
                                        Placeholder = Tr("ui.shot.placeholder"),
                                        Size = ControlSize.Small,
                                        Disabled = State.Status != "running",
                                        ValueChanged = v => Engine.ShotName = v,
                                    },
                                ],
                            },
                            new ArcButton
                            {
                                Variant = ButtonVariant.Secondary,
                                Size = ControlSize.Small,
                                Disabled = State.Status != "running",
                                OnClick = _ => Engine.ScreenshotAll(),
                                Children =
                                [
                                    new Icon(ArcIcons.Camera) { Size = "15px" },
                                    new Text(Tr("ui.shot.button")),
                                ],
                            },
                        ],
                    },
                ],
            });
        }

        var footerChildren = new NodeList
        {
            State.Status switch
            {
                "idle" => new ArcButton
                {
                    Variant = ButtonVariant.Primary,
                    Size = ControlSize.Large,
                    OnClick = _ => OnStart?.Invoke(),
                    Rest = new AttributeDictionary { ["style"] = "width:100%;" },
                    Children = [new Icon(ArcIcons.Play) { Size = "16px" }, new Text(Tr("ui.start"))],
                },
                "starting" => new ArcButton
                {
                    Variant = ButtonVariant.Danger,
                    Size = ControlSize.Large,
                    OnClick = _ => OnCancelStart?.Invoke(),
                    Rest = new AttributeDictionary { ["style"] = "width:100%;" },
                    Children = [new Icon(ArcIcons.X) { Size = "16px" }, new Text(Tr("ui.cancel"))],
                },
                "cleanup-error" => new ArcButton
                {
                    Variant = ButtonVariant.Danger,
                    Size = ControlSize.Large,
                    Disabled = true,
                    Rest = new AttributeDictionary { ["style"] = "width:100%;" },
                    Children = [new Text(Tr("status.cleanupError"))],
                },
                _ => new ArcButton
                {
                    Variant = ButtonVariant.Danger,
                    Size = ControlSize.Large,
                    OnClick = _ => OnStop?.Invoke(),
                    Rest = new AttributeDictionary { ["style"] = "width:100%;" },
                    Children = [new Icon(ArcIcons.Square) { Size = "15px" }, new Text(State.Status == "stopping" ? Tr("ui.stopping") : Tr("ui.stop"))],
                },
            },
        };
        if (State.Status == "starting")
        {
            footerChildren.Add(Hint(Tr("ui.starting")));
        }
        if (State.Message.Length > 0)
        {
            footerChildren.Add(new Text(State.Message)
            {
                Style = "font-size:12px;color:var(--arc-danger);",
            });
        }

        var primaryModifier = Shortcuts.UseMacConventions ? "⌘" : "Ctrl";
        var collapseHint = Tr("ui.sidebar.collapseHint", primaryModifier);
        var runningNow = State.Status is "running" or "starting" or "stopping";
        var header = new Div
        {
            Style = "height:42px;flex:0 0 auto;display:flex;align-items:center;gap:8px;padding:4px 12px 2px 18px;",
            Children =
            [
                new Icon(runningNow ? ArcIcons.Gauge : ArcIcons.SlidersHorizontal) { Size = "14px" },
                new Text(Tr(runningNow ? "ui.panel.runtime" : "ui.panel.config"))
                {
                    Style = "font-size:12px;font-weight:600;color:var(--arc-text-secondary);flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                },
                new Tooltip
                {
                    Content = collapseHint,
                    Side = AwAUI.Controls.Primitives.Side.Bottom,
                    DelayMs = 250,
                    Children =
                    [
                        new ArcButton
                        {
                            Variant = ButtonVariant.Ghost,
                            Size = ControlSize.Small,
                            OnClick = _ => OnToggleSidebar?.Invoke(),
                            Rest = new AttributeDictionary
                            {
                                ["aria-label"] = collapseHint,
                                ["style"] = "width:28px;height:28px;min-height:28px;padding:0;justify-content:center;border-radius:var(--arc-radius-control);color:var(--arc-text-muted);",
                            },
                            Children = [new Icon(ArcIcons.PanelLeft) { Size = "15px" }],
                        },
                    ],
                },
            ],
        };

        return new Div
        {
            Style = $"width:380px;flex:0 0 380px;min-height:0;display:flex;flex-direction:column;border-right:1px solid var(--arc-border);background-color:var(--arc-surface);{Ui.ScrollbarStyle}",
            Children =
            [
                header,
                new ScrollArea
                {
                    Orientation = ScrollOrientation.Vertical,
                    Rest = new AttributeDictionary
                    {
                        ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;border-radius:0;",
                    },
                    Children =
                    [
                        new Div
                        {
                            Style = "padding:12px;display:flex;flex-direction:column;gap:10px;",
                            Children = children,
                        },
                    ],
                },
                new Div
                {
                    Style = "flex:0 0 auto;padding:10px 12px;border-top:1px solid var(--arc-border);background-color:var(--arc-surface);display:flex;flex-direction:column;gap:6px;",
                    Children = footerChildren,
                },
            ],
        };
    }

    private Node ProfileCard(bool running)
    {
        var options = new List<SelectOption> { new(string.Empty, Tr("ui.profiles.none")) };
        foreach (var name in _profiles.Value)
        {
            options.Add(new SelectOption(name, name));
        }
        var body = new NodeList
        {
            SectionLabel(Tr("ui.profiles")),
        };
        // 没有已保存方案时只保留紧凑的“命名并保存”一行，避免空选择器占位（对齐 Go 版）。
        if (_profiles.Value.Count > 0)
        {
            body.Add(new Div
            {
                Style = "display:flex;gap:6px;align-items:center;",
                Children =
                [
                    new Div
                    {
                        Style = "flex:1;min-width:0;display:flex;",
                        Children =
                        [
                            new ArcSelect
                            {
                                Value = _profileSel.Value,
                                Size = ControlSize.Small,
                                Disabled = running,
                                Options = options,
                                ValueChanged = v => _profileSel.Value = v,
                            },
                        ],
                    },
                    new ArcButton
                    {
                        Variant = ButtonVariant.Secondary,
                        Size = ControlSize.Small,
                        Disabled = running || _profileSel.Value.Length == 0,
                        OnClick = _ =>
                        {
                            var name = _profileSel.Value;
                            var err = Engine.LoadProfile(name);
                            if (err is not null)
                            {
                                Engine.SetNotice(err);
                            }
                            else
                            {
                                _collapsed.Clear();
                                Engine.SetNotice(Tr("notice.profileLoaded", name));
                                Refresh();
                            }
                        },
                        Children = [new Text(Tr("ui.profiles.load"))],
                    },
                    new ArcButton
                    {
                        Variant = ButtonVariant.Ghost,
                        Size = ControlSize.Small,
                        Disabled = running || _profileSel.Value.Length == 0,
                        OnClick = _ =>
                        {
                            var name = _profileSel.Value;
                            if (ProfileStore.Delete(name))
                            {
                                _profileSel.Value = string.Empty;
                                _profiles.Value = ProfileStore.List();
                                Engine.SetNotice(Tr("notice.profileDeleted", name));
                            }
                        },
                        Children = [new Text(Tr("ui.profiles.delete"))],
                    },
                ],
            });
        }
        body.Add(new Div
        {
            Style = "display:flex;gap:6px;align-items:center;",
            Children =
            [
                new Div
                {
                    Style = "flex:1;min-width:0;display:flex;",
                    Children =
                    [
                        new ArcInput
                        {
                            Value = _profileName.Value,
                            Placeholder = Tr("ui.profiles.namePlaceholder"),
                            Size = ControlSize.Small,
                            Disabled = running,
                            ValueChanged = v => _profileName.Value = v,
                        },
                    ],
                },
                new ArcButton
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    Disabled = running || _profileName.Value.Trim().Length == 0,
                    OnClick = _ =>
                    {
                        var name = _profileName.Value.Trim();
                        if (name.Length == 0)
                        {
                            Engine.SetNotice(Tr("err.profileEmpty"));
                            return;
                        }
                        var err = Engine.SaveProfile(name);
                        if (err is not null)
                        {
                            Engine.SetNotice(err);
                            return;
                        }
                        _profileName.Value = string.Empty;
                        _profileSel.Value = name;
                        _profiles.Value = ProfileStore.List();
                        Engine.SetNotice(Tr("notice.profileSaved", name));
                    },
                    Children = [new Text(Tr("ui.profiles.save"))],
                },
            ],
        });
        return new Card
        {
            Children =
            [
                new Div
                {
                    Style = "padding:10px;display:flex;flex-direction:column;gap:8px;",
                    Children = body,
                },
            ],
        };
    }

    private Node BulkAddCard(bool running)
    {
        var lines = PeapodEngine.ParseUrlLines(_bulkText.Value);
        var existing = Engine.Configs.Count;
        var replace = Engine.Configs.All(c =>
            string.IsNullOrWhiteSpace(c.Name) && string.IsNullOrWhiteSpace(c.Url) &&
            string.IsNullOrWhiteSpace(c.Vars) && string.IsNullOrWhiteSpace(c.InjectJS) &&
            c.ResW == Engine.ResW && c.ResH == Engine.ResH);
        if (replace)
        {
            existing = 0;
        }
        var over = existing + lines.Count > 10;
        var preview = over
            ? Tr("err.bulkTooMany", lines.Count, existing)
            : Tr("ui.bulk.preview", lines.Count, existing);
        return new Card
        {
            Children =
            [
                new Div
                {
                    Style = "padding:10px;display:flex;flex-direction:column;gap:8px;",
                    Children =
                    [
                        new Textarea
                        {
                            Value = _bulkText.Value,
                            Placeholder = Tr("ui.bulk.placeholder"),
                            Rows = 3,
                            Disabled = running,
                            ValueChanged = v =>
                            {
                                _bulkText.Value = v;
                                Refresh();
                            },
                        },
                        new Text(Tr("ui.bulk.hint"))
                        {
                            Style = "font-size:11px;line-height:1.45;color:var(--arc-text-muted);",
                        },
                        new Text(preview)
                        {
                            Style = $"font-size:11px;color:{(over ? "var(--arc-danger)" : "var(--arc-text-muted)")};",
                        },
                        new Div
                        {
                            Style = "display:flex;justify-content:flex-end;gap:6px;",
                            Children =
                            [
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Ghost,
                                    Size = ControlSize.Small,
                                    OnClick = _ => _bulkOpen.Value = false,
                                    Children = [new Text(Tr("ui.cancel"))],
                                },
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Primary,
                                    Size = ControlSize.Small,
                                    Disabled = running || lines.Count == 0 || over,
                                    OnClick = _ =>
                                    {
                                        var (n, err) = Engine.BulkAddUrls(_bulkText.Value);
                                        if (err is not null)
                                        {
                                            Engine.SetNotice(err);
                                            return;
                                        }
                                        _bulkText.Value = string.Empty;
                                        _bulkOpen.Value = false;
                                        Engine.SetNotice(Tr("notice.bulkDone", n));
                                        Refresh();
                                    },
                                    Children = [new Text(Tr("ui.bulk.generate"))],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }

    private Node PageRow(PageConfig cfg, int index, bool templateMode, bool running, bool pro)
    {
        var label = index == 0 ? Tr("ui.page.primary") : Tr("ui.page.n", index + 1);
        var name = string.IsNullOrWhiteSpace(cfg.Name) ? label : cfg.Name;
        var collapsed = pro && _collapsed.Contains(cfg.Id);
        var cardChildren = new NodeList
        {
            new Div
            {
                Style = "display:flex;align-items:center;justify-content:space-between;gap:8px;",
                Children =
                [
                    new Div
                    {
                        Style = "display:flex;align-items:center;gap:6px;min-width:0;",
                        Children =
                        [
                            new Icon(index == 0 ? ArcIcons.House : ArcIcons.Globe) { Size = "14px" },
                            new Text(name)
                            {
                                Style = "font-size:12px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                            },
                            index == 0
                                ? new Badge { Variant = BadgeVariant.Accent, Children = [new Text(Tr("ui.primaryTag"))] }
                                : new Div(),
                        ],
                    },
                    new Div
                    {
                        Style = "display:flex;align-items:center;gap:2px;",
                        Children =
                        [
                            Engine.Configs.Count < 10
                                ? Ui.IconButton(
                                    ArcIcons.Copy,
                                    Tr("ui.page.copy"),
                                    _ =>
                                    {
                                        Engine.DuplicatePage(cfg.Id);
                                        Refresh();
                                    },
                                    disabled: running)
                                : new Div(),
                            index == 0
                                ? new Div()
                                : Ui.IconButton(
                                    ArcIcons.Trash2,
                                    Tr("ui.page.remove"),
                                    _ =>
                                    {
                                        Engine.RemovePage(cfg.Id);
                                        Refresh();
                                    },
                                    disabled: running || Engine.Configs.Count <= 1),
                            pro
                                ? Ui.IconButton(
                                    collapsed ? ArcIcons.ChevronDown : ArcIcons.ChevronUp,
                                    Tr(collapsed ? "ui.page.expand" : "ui.page.collapse"),
                                    _ =>
                                    {
                                        if (!_collapsed.Remove(cfg.Id))
                                        {
                                            _collapsed.Add(cfg.Id);
                                        }
                                        Refresh();
                                    })
                                : new Div(),
                        ],
                    },
                ],
            },
        };
        if (collapsed)
        {
            var summary = string.IsNullOrWhiteSpace(cfg.Url)
                ? (index == 0 ? Tr("ui.page.urlPrimary") : Tr("ui.page.urlInherit"))
                : (templateMode ? Engine.TemplatePreview(cfg) : cfg.Url);
            cardChildren.Add(new Div
            {
                Style = "display:flex;align-items:center;gap:8px;font-size:11px;color:var(--arc-text-muted);",
                Children =
                [
                    new Text(summary) { Style = "flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;" },
                    new Text($"{PeapodEngine.ClampRes(cfg.ResW, Engine.ResW):0}x{PeapodEngine.ClampRes(cfg.ResH, Engine.ResH):0}")
                    {
                        Style = "flex:0 0 auto;",
                    },
                ],
            });
            return new Card
            {
                Key = cfg.Id,
                Children =
                [
                    new Div
                    {
                        Style = "padding:9px 10px;display:flex;flex-direction:column;gap:4px;",
                        Children = cardChildren,
                    },
                ],
            };
        }
        cardChildren.Add(new ArcInput
        {
            Value = cfg.Name,
            Placeholder = Tr("ui.page.name"),
            Size = ControlSize.Small,
            Disabled = running,
            ValueChanged = v => cfg.Name = v,
        });
        if (templateMode)
        {
            cardChildren.Add(new Text(Tr("ui.page.path"))
            {
                Style = "font-size:11px;color:var(--arc-text-muted);",
            });
        }
        cardChildren.Add(new ArcInput
        {
            Value = cfg.Url,
            Placeholder = templateMode
                ? Tr("ui.page.path")
                : (index == 0 ? Tr("ui.page.urlPrimary") : Tr("ui.page.urlInherit")),
            Size = ControlSize.Small,
            Disabled = running,
            ValueChanged = v => cfg.Url = v,
            OnChange = _ => { if (templateMode) Refresh(); },
        });
        if (templateMode)
        {
            cardChildren.Add(new ArcInput
            {
                Value = cfg.Vars,
                Placeholder = Tr("ui.vars.placeholder"),
                Size = ControlSize.Small,
                Disabled = running,
                ValueChanged = v => cfg.Vars = v,
                OnChange = _ => Refresh(),
            });
            cardChildren.Add(new Text(Engine.TemplatePreview(cfg))
            {
                Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;",
            });
        }
        if (pro)
        {
            cardChildren.Add(new Field
            {
                Label = Tr("ui.injectJS"),
                Size = ControlSize.Small,
                Children =
                [
                    new Textarea
                    {
                        Value = cfg.InjectJS,
                        Placeholder = Tr("ui.injectJS.placeholder"),
                        Rows = 2,
                        Disabled = running,
                        ValueChanged = v => cfg.InjectJS = v,
                    },
                ],
            });
            cardChildren.Add(new Div
            {
                Style = "display:flex;gap:8px;min-width:0;",
                Children =
                [
                    new Field
                    {
                        Label = Tr("ui.res.w"),
                        Size = ControlSize.Small,
                        Rest = new AttributeDictionary { ["style"] = "flex:1;min-width:0;" },
                        Children =
                        [
                            new NumberField
                            {
                                Value = cfg.ResW,
                                Min = 200,
                                Max = 3840,
                                Step = 10,
                                Size = ControlSize.Small,
                                Disabled = running,
                                ValueChanged = v => cfg.ResW = v,
                            },
                        ],
                    },
                    new Field
                    {
                        Label = Tr("ui.res.h"),
                        Size = ControlSize.Small,
                        Rest = new AttributeDictionary { ["style"] = "flex:1;min-width:0;" },
                        Children =
                        [
                            new NumberField
                            {
                                Value = cfg.ResH,
                                Min = 200,
                                Max = 3840,
                                Step = 10,
                                Size = ControlSize.Small,
                                Disabled = running,
                                ValueChanged = v => cfg.ResH = v,
                            },
                        ],
                    },
                ],
            });
        }

        return new Card
        {
            Key = cfg.Id,
            Children =
            [
                new Div
                {
                    Style = "padding:10px;display:flex;flex-direction:column;gap:8px;",
                    Children = cardChildren,
                },
            ],
        };
    }

    private Node OptionSwitch(string label, string hint, bool value, bool disabled, Action<bool> changed)
    {
        return new Div
        {
            Style = "display:flex;flex-direction:column;gap:4px;",
            Children =
            [
                new Switch
                {
                    Checked = value,
                    Label = label,
                    Disabled = disabled,
                    CheckedChanged = changed,
                },
                new Text(hint)
                {
                    Style = "font-size:11px;line-height:1.45;color:var(--arc-text-muted);padding-left:42px;",
                },
            ],
        };
    }

    private Node SectionLabel(string text, string? help = null)
    {
        var children = new NodeList
        {
            new Text(text)
            {
                Style = "font-size:11px;font-weight:600;text-transform:uppercase;letter-spacing:0.06em;color:var(--arc-text-muted);",
            },
        };
        if (!string.IsNullOrEmpty(help))
        {
            children.Add(Ui.InfoHint(help));
        }
        return new Div
        {
            Style = "display:flex;align-items:center;gap:6px;",
            Children = children,
        };
    }

    private Node SectionLabelWithHelp(string text, string? help = null) => SectionLabel(text, help);

    private static Node Hint(string text) => new Text(text)
    {
        Style = "font-size:11px;line-height:1.5;color:var(--arc-text-muted);",
    };

    private void Refresh() => Changed?.Invoke();
}
