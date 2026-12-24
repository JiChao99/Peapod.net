using AwA.Arc;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;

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
    string McpAllowlist);

/// <summary>设置对话框：外观、任务默认值与 MCP 导航警告策略（Arc Tabs / Input / Switch / Select）。</summary>
public sealed partial class SettingsDialog : Component
{
    public string Lang { get; set; } = "zh";
    public string Theme { get; set; } = "system";
    public string Scale { get; set; } = "100";
    public string ViewMode { get; set; } = "desktop";
    public bool ShareStorage { get; set; }
    public bool Record { get; set; }
    public bool PrimaryOnly { get; set; }
    public bool Diagnostics { get; set; }
    public string SyncDelay { get; set; } = "100";
    public bool McpWarnPrivate { get; set; } = true;
    public string McpAllowlist { get; set; } = string.Empty;
    public Action<SettingsValues>? OnSave { get; set; }
    public Action? OnClose { get; set; }

    private bool _init;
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
    private readonly State<string> _tab = new("appearance");

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override void OnMount()
    {
        if (_init)
        {
            return;
        }
        _init = true;
        _lang.Value = Lang;
        _theme.Value = Theme;
        _scale.Value = Scale;
        _viewMode.Value = ViewMode;
        _shareStorage.Value = ShareStorage;
        _record.Value = Record;
        _primaryOnly.Value = PrimaryOnly;
        _diagnostics.Value = Diagnostics;
        _syncDelay.Value = SyncDelay;
        _mcpWarnPrivate.Value = McpWarnPrivate;
        _mcpAllowlist.Value = McpAllowlist;
    }

    protected override Node Build()
    {
        _ = _tab.Value;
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

        var appearance = new Div
        {
            Style = "display:flex;flex-direction:column;gap:10px;padding:12px 0;",
            Children =
            [
                Labeled(Tr("settings.language"), new Select
                {
                    Value = _lang.Value,
                    Size = ControlSize.Small,
                    Options = I18n.Languages.Select(l => new SelectOption(l, I18n.LanguageLabel(l))).ToList(),
                    ValueChanged = v => _lang.Value = v,
                }),
                Labeled(Tr("settings.theme"), new Select
                {
                    Value = _theme.Value,
                    Size = ControlSize.Small,
                    Options =
                    [
                        new SelectOption("system", Tr("ui.theme.system")),
                        new SelectOption("light", Tr("ui.theme.light")),
                        new SelectOption("dark", Tr("ui.theme.dark")),
                    ],
                    ValueChanged = v => _theme.Value = v,
                }),
                Labeled(Tr("settings.scale"), new SegmentedControl
                {
                    Value = _scale.Value,
                    Size = ControlSize.Small,
                    Options =
                    [
                        new SegmentedOption("100", "100%"),
                        new SegmentedOption("125", "125%"),
                        new SegmentedOption("150", "150%"),
                    ],
                    ValueChanged = v => _scale.Value = v,
                }),
            ],
        };
        var defaults = new Div
        {
            Style = "display:flex;flex-direction:column;gap:10px;padding:12px 0;",
            Children =
            [
                Labeled(Tr("settings.defaultViewMode"), new Select
                {
                    Value = _viewMode.Value,
                    Size = ControlSize.Small,
                    Options =
                    [
                        new SelectOption("desktop", Tr("ui.viewMode.desktop")),
                        new SelectOption("mobile", Tr("ui.viewMode.mobile")),
                        new SelectOption("free", Tr("ui.viewMode.free")),
                    ],
                    ValueChanged = v => _viewMode.Value = v,
                }),
                Labeled(Tr("settings.syncDelay"), new Select
                {
                    Value = _syncDelay.Value,
                    Size = ControlSize.Small,
                    Options = PeapodEngine.SyncDelayOptions.Select(v => new SelectOption(v, Tr("ui.syncDelay." + v))).ToList(),
                    ValueChanged = v => _syncDelay.Value = v,
                }),
                Toggle(Tr("settings.shareStorage"), _shareStorage.Value, v => _shareStorage.Value = v),
                Toggle(Tr("settings.record"), _record.Value, v => _record.Value = v),
                Toggle(Tr("settings.primaryOnly"), _primaryOnly.Value, v => _primaryOnly.Value = v),
                Toggle(Tr("settings.diagnostics"), _diagnostics.Value, v => _diagnostics.Value = v),
            ],
        };
        var mcp = new Div
        {
            Style = "display:flex;flex-direction:column;gap:10px;padding:12px 0;",
            Children =
            [
                Toggle(Tr("settings.mcpWarnPrivate"), _mcpWarnPrivate.Value, v => _mcpWarnPrivate.Value = v),
                Labeled(Tr("settings.mcpAllowlist"), new Textarea
                {
                    Value = _mcpAllowlist.Value,
                    Placeholder = Tr("settings.mcpAllowlistPlaceholder"),
                    Rows = 3,
                    ValueChanged = v => _mcpAllowlist.Value = v,
                }),
                new Text(Tr("settings.mcpAllowlistHint")) { Style = "font-size:11px;color:var(--arc-text-muted);" },
            ],
        };

        return new Div
        {
            Style = "position:absolute;inset:0;z-index:240;display:flex;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(680px,92vw);height:min(640px,88vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;justify-content:space-between;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
                            Children =
                            [
                                new Text(Tr("ui.settings")) { Style = "font-size:16px;font-weight:600;" },
                                new ArcButton { Variant = ButtonVariant.Ghost, Size = ControlSize.Small, OnClick = _ => OnClose?.Invoke(), Children = [new Text("✕")] },
                            ],
                        },
                        new Div
                        {
                            Style = "flex:1;min-height:0;display:flex;flex-direction:column;padding:0 18px;",
                            Children =
                            [
                                new ScrollArea
                                {
                                    Orientation = ScrollOrientation.Vertical,
                                    Rest = new AttributeDictionary { ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;" },
                                    Children =
                                    [
                                        new Tabs
                                        {
                                            Value = _tab.Value,
                                            ValueChanged = v => _tab.Value = v,
                                            Children =
                                            [
                                                new TabsList
                                                {
                                                    Children =
                                                    [
                                                        new TabsTrigger { Value = "appearance", Children = [new Text(Tr("settings.appearance"))] },
                                                        new TabsTrigger { Value = "defaults", Children = [new Text(Tr("settings.defaults"))] },
                                                        new TabsTrigger { Value = "mcp", Children = [new Text(Tr("settings.mcp"))] },
                                                    ],
                                                },
                                                new TabsContent { Value = "appearance", Children = [appearance] },
                                                new TabsContent { Value = "defaults", Children = [defaults] },
                                                new TabsContent { Value = "mcp", Children = [mcp] },
                                            ],
                                        },
                                    ],
                                },
                            ],
                        },
                        new Div
                        {
                            Style = "display:flex;justify-content:flex-end;gap:8px;padding:12px 18px;border-top:1px solid var(--arc-border);",
                            Children =
                            [
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Ghost,
                                    Size = ControlSize.Small,
                                    OnClick = _ => OnClose?.Invoke(),
                                    Children = [new Text(Tr("settings.cancel"))],
                                },
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Primary,
                                    Size = ControlSize.Small,
                                    OnClick = _ => OnSave?.Invoke(new SettingsValues(
                                        _lang.Value, _theme.Value, _scale.Value, _viewMode.Value,
                                        _shareStorage.Value, _record.Value, _primaryOnly.Value, _diagnostics.Value,
                                        _syncDelay.Value, _mcpWarnPrivate.Value, _mcpAllowlist.Value)),
                                    Children = [new Text(Tr("settings.save"))],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }

    private static Node Labeled(string label, Node child) => new Div
    {
        Style = "display:flex;flex-direction:column;gap:4px;",
        Children =
        [
            new Text(label) { Style = "font-size:11px;font-weight:600;color:var(--arc-text-muted);" },
            child,
        ],
    };

    private static Node Toggle(string label, bool value, Action<bool> changed) => new Switch
    {
        Checked = value,
        Label = label,
        CheckedChanged = changed,
    };
}
