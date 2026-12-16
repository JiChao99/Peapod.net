using System;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;
using ArcSelect = AwA.Arc.Select;

namespace Peapod;

/// <summary>
/// 顶部自绘标题栏：Arc TitleBar 负责一体化外观与窗口按钮，左侧是品牌，右侧操作区放状态、MCP 指示、
/// 语言/主题/录制记录入口。拖动与双击由宿主窗口的 IWindowChrome 接管。
/// </summary>
public sealed partial class TopBar : Component
{
    public AppState State { get; set; } = new();
    public string Lang { get; set; } = "zh";
    /// <summary>主题模式：system | light | dark。</summary>
    public string Theme { get; set; } = "system";
    public string? McpUrl { get; set; }
    public Action<string>? OnLangChange { get; set; }
    public Action? OnCycleTheme { get; set; }
    public Action? OnToggleRecordings { get; set; }

    private readonly State<int> _chromeRev = new(0);

    protected override bool PropsEqual(Component other)
    {
        if (other is not TopBar o) return false;
        return EqualityComparer<AppState>.Default.Equals(State, o.State)
            && EqualityComparer<string>.Default.Equals(Lang, o.Lang)
            && EqualityComparer<string>.Default.Equals(Theme, o.Theme)
            && EqualityComparer<string?>.Default.Equals(McpUrl, o.McpUrl)
            && EqualityComparer<Action<string>?>.Default.Equals(OnLangChange, o.OnLangChange)
            && EqualityComparer<Action?>.Default.Equals(OnCycleTheme, o.OnCycleTheme)
            && EqualityComparer<Action?>.Default.Equals(OnToggleRecordings, o.OnToggleRecordings);
    }

    protected override void AdoptProps(Component other)
    {
        if (other is not TopBar o) return;
        State = o.State;
        Lang = o.Lang;
        Theme = o.Theme;
        McpUrl = o.McpUrl;
        OnLangChange = o.OnLangChange;
        OnCycleTheme = o.OnCycleTheme;
        OnToggleRecordings = o.OnToggleRecordings;
    }

    protected override Node Build()
    {
        _ = _chromeRev.Value;
        var tr = (string key, params object?[] args) => I18n.Tr(Lang, key, args);
        var status = State.Status;
        var (statusLabel, statusVariant) = status switch
        {
            "running" => (tr("status.running"), BadgeVariant.Success),
            "starting" => (tr("status.starting"), BadgeVariant.Warning),
            "stopping" => (tr("status.stopping"), BadgeVariant.Warning),
            "cleanup-error" => (tr("status.cleanupError"), BadgeVariant.Danger),
            _ => (tr("status.idle"), BadgeVariant.Outline),
        };

        var logo = new Div
        {
            Style = "width:22px;height:22px;border-radius:7px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-foreground);color:var(--arc-background);font-weight:700;font-size:11px;flex:0 0 auto;",
            Children = [new Text("P")],
        };

        Node mcpIndicator = !string.IsNullOrEmpty(McpUrl)
            ? new Tooltip
              {
                  Content = "MCP · " + McpUrl,
                  Side = AwAUI.Controls.Primitives.Side.Bottom,
                  DelayMs = 200,
                  Children =
                  [
                      new Div
                      {
                          Style = "display:flex;align-items:center;justify-content:center;padding:0 4px;",
                          Children =
                          [
                              new Div
                              {
                                  Style = "width:8px;height:8px;border-radius:999px;background-color:var(--arc-success);",
                              },
                          ],
                      },
                  ],
              }
            : new Div();

        var themeIcon = Theme switch
        {
            "light" => ArcIcons.Sun,
            "dark" => ArcIcons.Moon,
            _ => ArcIcons.SunMoon,
        };

        var actions = new NodeList
        {
            new Badge
            {
                Variant = statusVariant,
                ShowDot = true,
                Children = [new Text(statusLabel)],
            },
            mcpIndicator,
            State.Recording
                ? new Badge
                {
                    Variant = BadgeVariant.Danger,
                    ShowDot = true,
                    Children = [new Text(tr("ui.record.tag", State.RecordSteps))],
                }
                : new Div(),
            new Div
            {
                Style = "min-width:118px;display:flex;",
                Children =
                [
                    new ArcSelect
                    {
                        Value = Lang,
                        Size = ControlSize.Small,
                        Options =
                        [
                            new SelectOption("zh", "简体中文"),
                            new SelectOption("en", "English"),
                        ],
                        ValueChanged = v => OnLangChange?.Invoke(v),
                    },
                ],
            },
            new ArcButton
            {
                Variant = ButtonVariant.Ghost,
                Size = ControlSize.Small,
                OnClick = _ => OnCycleTheme?.Invoke(),
                Children =
                [
                    new Icon(themeIcon) { Size = "15px" },
                    new Text(tr("ui.theme." + Theme)),
                ],
            },
            new ArcButton
            {
                Variant = ButtonVariant.Ghost,
                Size = ControlSize.Small,
                OnClick = _ => OnToggleRecordings?.Invoke(),
                Children =
                [
                    new Icon(ArcIcons.Database) { Size = "15px" },
                    new Text(tr("ui.rec.toggle")),
                ],
            },
        };

        var titleBar = new TitleBar
        {
            Title = "Peapod",
            Leading = logo,
            Actions = actions,
            Compact = true,
            ShowCaptionButtons = true,
            CaptionStyle = OperatingSystem.IsMacOS() ? WindowCaptionStyle.MacOS : WindowCaptionStyle.Windows,
            IsMaximized = HostWindow?.IsMaximized ?? false,
            OnMinimize = () =>
            {
                HostWindow?.Minimize();
                _chromeRev.Value++;
            },
            OnMaximizeRestore = () =>
            {
                HostWindow?.ToggleMaximize();
                _chromeRev.Value++;
            },
            OnClose = () => HostWindow?.Close(),
        };

        return new Div
        {
            Style = "flex:0 0 auto;width:100%;",
            OnPointerDown = OnTitlePointerDown,
            Children = [titleBar],
        };
    }

    private void OnTitlePointerDown(PointerEvent e)
    {
        if (e.Button != PointerButtons.Left) return;
        for (var el = e.Target; el is not null; el = el.Parent)
        {
            var tag = el.Tag;
            if (string.Equals(tag, "button", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "input", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "textarea", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "select", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (ReferenceEquals(el, e.CurrentTarget)) break;
        }
        HostWindow?.BeginDragMove();
    }
}
