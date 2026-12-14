using Button = AwA.Arc.Button;
using Input = AwA.Arc.Input;
using AwA.Arc;
using AwAUI.Controls.Primitives;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>顶栏：品牌、任务状态、语言与主题切换、录制记录入口。</summary>
public sealed partial class TopBar : Component
{
    public AppState State { get; set; } = new();
    public string Lang { get; set; } = "zh";
    /// <summary>主题模式：system | light | dark。</summary>
    public string Theme { get; set; } = "system";
    public Action<string>? OnLangChange { get; set; }
    public Action? OnCycleTheme { get; set; }
    public Action? OnToggleRecordings { get; set; }

    protected override Node Build()
    {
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

        var brand = new Div
        {
            Style = "display:flex;align-items:center;gap:10px;",
            Children =
            [
                new Div
                {
                    Style = "width:28px;height:28px;border-radius:9px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-foreground);color:var(--arc-background);font-weight:700;font-size:13px;",
                    Children = [new Text("P")],
                },
                new Text("Peapod") { Style = "font-size:15px;font-weight:600;letter-spacing:-0.01em;" },
                new Badge { Variant = BadgeVariant.Secondary, Children = [new Text("AwAUI")] },
                new Badge { Variant = statusVariant, ShowDot = true, Children = [new Text(statusLabel)] },
            ],
        };

        var controls = new Div
        {
            Style = "display:flex;align-items:center;gap:8px;",
            Children =
            [
                State.Recording
                    ? new Badge
                    {
                        Variant = BadgeVariant.Danger,
                        ShowDot = true,
                        Children = [new Text(tr("ui.record.tag", State.RecordSteps))],
                    }
                    : new Div(),
                // 宽度写在包裹的 intrinsic 元素上：本工程未接入 AwAUI.Tailwind，
                // 组件的 Class 工具类不生效（未接入 AwAUI.Tailwind 入口样式表）。
                new Div
                {
                    Style = "min-width:130px;display:flex;",
                    Children =
                    [
                        new Select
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
                new Button
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    OnClick = _ => OnCycleTheme?.Invoke(),
                    Children = [new Text(tr("ui.theme." + Theme))],
                },
                new Button
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    OnClick = _ => OnToggleRecordings?.Invoke(),
                    Children = [new Text(tr("ui.rec.toggle"))],
                },
            ],
        };

        return new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:16px;padding:10px 16px;border-bottom:1px solid var(--arc-border);background-color:var(--arc-surface);flex:0 0 auto;",
            Children = [brand, controls],
        };
    }
}
