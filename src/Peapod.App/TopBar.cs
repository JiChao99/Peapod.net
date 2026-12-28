using System;
using System.Linq;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;

namespace Peapod;

/// <summary>
/// 顶部自绘标题栏：Arc TitleBar 负责一体化外观与窗口按钮。工作台状态显示侧栏切换、品牌、状态、MCP 指示与设置入口；
/// 设置页状态显示返回按钮、品牌与设置标题，和整页设置内容形成稳定的两级导航。
/// </summary>
public sealed partial class TopBar : Component
{
    public AppState State { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public string? McpUrl { get; set; }
    public bool IsSettingsOpen { get; set; }
    public bool SidebarCollapsed { get; set; }
    public Action? OnToggleSidebar { get; set; }
    public Action? OnOpenSettings { get; set; }
    public Action? OnCloseSettings { get; set; }

    private readonly State<int> _chromeRev = new(0);

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    private static string PrimaryModifier() => Shortcuts.UseMacConventions ? "⌘" : "Ctrl";

    protected override Node Build()
    {
        _ = _chromeRev.Value;
        var status = State.Status;
        var (statusLabel, statusVariant) = status switch
        {
            "running" => (Tr("status.running"), BadgeVariant.Success),
            "starting" => (Tr("status.starting"), BadgeVariant.Warning),
            "stopping" => (Tr("status.stopping"), BadgeVariant.Warning),
            "cleanup-error" => (Tr("status.cleanupError"), BadgeVariant.Danger),
            _ => (Tr("status.idle"), BadgeVariant.Outline),
        };

        var logo = new Div
        {
            Style = "width:22px;height:22px;border-radius:7px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-foreground);color:var(--arc-background);font-weight:700;font-size:11px;flex:0 0 auto;",
            Children = [new Text("P")],
        };
        var brand = new Div
        {
            Style = "display:flex;align-items:center;gap:8px;flex:0 0 auto;",
            Children = [logo, new Text("Peapod") { Style = "font-size:13px;font-weight:700;color:var(--arc-foreground);" }],
        };

        var leading = new Div
        {
            Style = "display:flex;align-items:center;gap:4px;min-width:0;",
        };
        var actions = new NodeList();

        if (IsSettingsOpen)
        {
            var backLabel = Tr("ui.settings.back");
            leading.Children.Add(new Tooltip
            {
                Content = backLabel,
                Side = AwAUI.Controls.Primitives.Side.Bottom,
                DelayMs = 250,
                Children =
                [
                    new ArcButton
                    {
                        Variant = ButtonVariant.Ghost,
                        Size = ControlSize.Small,
                        OnClick = _ => OnCloseSettings?.Invoke(),
                        Rest = new AttributeDictionary
                        {
                            ["aria-label"] = backLabel,
                            ["style"] = "height:34px;padding:0 8px;gap:6px;",
                        },
                        Children =
                        [
                            new Icon(ArcIcons.ArrowLeft) { Size = "16px" },
                            new Text(backLabel) { Style = "font-size:13px;font-weight:500;" },
                        ],
                    },
                ],
            });
            leading.Children.Add(brand);
            leading.Children.Add(new Div
            {
                Style = "width:1px;height:18px;background-color:var(--arc-border);margin-left:6px;flex:0 0 auto;",
            });
            leading.Children.Add(new Div
            {
                Style = "display:flex;align-items:center;gap:6px;",
                Children =
                [
                    new Icon(ArcIcons.Settings) { Size = "15px" },
                    new Text(Tr("ui.settings")) { Style = "font-size:13px;font-weight:600;color:var(--arc-foreground);" },
                ],
            });
        }
        else
        {
            var toggleLabel = SidebarCollapsed
                ? Tr("ui.sidebar.expandHint", PrimaryModifier())
                : Tr("ui.sidebar.collapseHint", PrimaryModifier());
            var toggleStyle = "width:36px;height:36px;min-height:36px;padding:0;justify-content:center;border-radius:var(--arc-radius-control);";
            toggleStyle += SidebarCollapsed
                ? "background-color:var(--arc-accent-subtle);color:var(--arc-accent);"
                : "color:var(--arc-text-secondary);";
            leading.Children.Add(new Tooltip
            {
                Content = toggleLabel,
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
                            ["aria-label"] = toggleLabel,
                            ["aria-expanded"] = SidebarCollapsed ? "false" : "true",
                            ["style"] = toggleStyle,
                        },
                        Children = [new Icon(ArcIcons.PanelLeft) { Size = "17px" }],
                    },
                ],
            });
            leading.Children.Add(brand);
            actions.Add(new Badge
            {
                Variant = statusVariant,
                ShowDot = true,
                Children = [new Text(statusLabel)],
            });
            if (State.Recording)
            {
                actions.Add(new Badge
                {
                    Variant = BadgeVariant.Danger,
                    ShowDot = true,
                    Children = [new Text(Tr("ui.record.tag", State.RecordSteps))],
                });
            }
            if (!string.IsNullOrEmpty(McpUrl))
            {
                actions.Add(BuildMcpIndicator());
            }
            var settingsLabel = Tr("ui.settings");
            actions.Add(new ArcButton
            {
                Variant = ButtonVariant.Ghost,
                Size = ControlSize.Small,
                OnClick = _ => OnOpenSettings?.Invoke(),
                Rest = new AttributeDictionary
                {
                    ["aria-label"] = settingsLabel,
                    ["style"] = "height:34px;padding:0 10px;gap:6px;",
                },
                Children =
                [
                    new Icon(ArcIcons.Settings) { Size = "15px" },
                    new Text(settingsLabel) { Style = "font-size:13px;font-weight:500;" },
                ],
            });
        }

        var titleBar = new TitleBar
        {
            Title = "",
            Leading = leading,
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

    private Node BuildMcpIndicator()
    {
        var url = McpUrl ?? string.Empty;
        var statusLabel = Tr("ui.mcp.on", url);
        var copyLabel = Tr("ui.mcp.copy");
        return new Div
        {
            Style = "display:flex;align-items:center;gap:4px;height:32px;padding:0 2px 0 8px;border-radius:var(--arc-radius-control);",
            Children =
            [
                new Tooltip
                {
                    Content = statusLabel,
                    Side = AwAUI.Controls.Primitives.Side.Bottom,
                    DelayMs = 250,
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;gap:6px;cursor:default;",
                            Children =
                            [
                                new Div
                                {
                                    Style = "width:8px;height:8px;border-radius:4px;background-color:var(--arc-success);flex:0 0 auto;",
                                },
                                new Text("MCP") { Style = "font-size:12px;font-weight:500;color:var(--arc-text-secondary);white-space:nowrap;" },
                            ],
                        },
                    ],
                },
                new Tooltip
                {
                    Content = copyLabel,
                    Side = AwAUI.Controls.Primitives.Side.Bottom,
                    DelayMs = 250,
                    Children =
                    [
                        new CopyButton
                        {
                            Text = url,
                            IconOnly = true,
                            Variant = ButtonVariant.Ghost,
                            Size = ControlSize.Small,
                            Rest = new AttributeDictionary
                            {
                                ["aria-label"] = copyLabel,
                                ["style"] = "width:26px;height:26px;min-height:26px;padding:0;justify-content:center;",
                            },
                        },
                    ],
                },
            ],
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
