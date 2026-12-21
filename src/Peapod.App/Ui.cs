using AwA.Arc;
using AwAUI.Svg;
using AwAUI.UI;
using ArcButton = AwA.Arc.Button;

namespace Peapod;

/// <summary>Small composition helpers built on public AwA.Arc / AwAUI primitives.</summary>
internal static class Ui
{
    public const string ScrollbarStyle =
        "scrollbar-color: var(--arc-border-strong) var(--arc-surface); scrollbar-width: thin;";

    /// <summary>Compact icon-only button using ArcIcons and a Tooltip.</summary>
    public static Node IconButton(
        SvgDocument icon,
        string label,
        Action<PointerEvent> onClick,
        bool disabled = false,
        ButtonVariant variant = ButtonVariant.Ghost,
        ControlSize size = ControlSize.Small)
    {
        var button = new ArcButton
        {
            Variant = variant,
            Size = size,
            Disabled = disabled,
            OnClick = onClick,
            Rest = new AttributeDictionary
            {
                ["type"] = "button",
                ["aria-label"] = label,
                ["style"] = "width: 30px; min-width: 30px; padding-left: 0; padding-right: 0;",
            },
            Children = [new Icon(icon) { Size = "15px" }],
        };
        return new Tooltip
        {
            Content = label,
            Side = AwAUI.Controls.Primitives.Side.Bottom,
            DelayMs = 300,
            Children = [button],
        };
    }

    /// <summary>Inline label + info tooltip, matching the compact left panel sections.</summary>
    public static Node InfoHint(string help) => new Tooltip
    {
        Content = help,
        Side = AwAUI.Controls.Primitives.Side.Bottom,
        DelayMs = 300,
        Children =
        [
            new Div
            {
                Style = "display:inline-flex;align-items:center;color:var(--arc-text-muted);cursor:help;",
                Children = [new Icon(ArcIcons.CircleHelp) { Size = "13px" }],
            },
        ],
    };

    public static Node InlineIcon(SvgDocument icon, string? color = null, string size = "14px") => new Div
    {
        Style = $"display:inline-flex;align-items:center;flex:0 0 auto;{(color is null ? "" : "color:" + color + ";")}",
        Children = [new Icon(icon) { Size = size }],
    };

    /// <summary>把后台任务结果切回 UI 线程再写 State。</summary>
    public static void OnUi(Component component, Action action)
    {
        var dispatcher = component.Root?.Host?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }
        dispatcher.Post(action);
    }
}
