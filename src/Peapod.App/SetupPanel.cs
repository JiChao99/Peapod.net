using Button = AwA.Arc.Button;
using Input = AwA.Arc.Input;
using AwA.Arc;
using AwAUI.Controls.Primitives;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>左侧设置面板：视图模式、URL 模板、页面行、UA、存储与录制选项、启动/停止与截图。</summary>
public sealed partial class SetupPanel : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public AppState State { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public Action? OnStart { get; set; }
    public Action? OnStop { get; set; }
    public Action? OnCancelStart { get; set; }

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        var running = State.Status is "running" or "starting" or "stopping";
        var templateMode = !string.IsNullOrWhiteSpace(Engine.Template);
        var children = new NodeList();

        // ---- 视图模式 ----
        children.Add(SectionLabel(Tr("ui.viewMode")));
        children.Add(new SegmentedControl
        {
            Value = Engine.ViewMode,
            FullWidth = true,
            Size = ControlSize.Small,
            Options =
            [
                new SegmentedOption("desktop", Tr("ui.viewMode.desktop")),
                new SegmentedOption("mobile", Tr("ui.viewMode.mobile")),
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

        // ---- URL 模板 ----
        children.Add(SectionLabel(Tr("ui.template")));
        children.Add(new Input
        {
            Value = Engine.Template,
            Placeholder = Tr("ui.template.placeholder"),
            Size = ControlSize.Small,
            ValueChanged = v => Engine.Template = v,
        });
        children.Add(Hint(templateMode ? Tr("ui.pages.hintTemplate") : Tr("ui.template.hint")));

        // ---- 页面行 ----
        children.Add(SectionLabel(Tr("ui.pages", Engine.Configs.Count)));
        for (var i = 0; i < Engine.Configs.Count; i++)
        {
            children.Add(PageRow(Engine.Configs[i], i, templateMode, running));
        }
        children.Add(new Button
        {
            Variant = ButtonVariant.Ghost,
            Size = ControlSize.Small,
            Disabled = running || Engine.Configs.Count >= 10,
            OnClick = _ =>
            {
                Engine.AddPage();
                Refresh();
            },
            Children = [new Text("+ " + Tr("ui.addPage"))],
        });

        // ---- UA ----
        children.Add(SectionLabel(Tr("ui.ua")));
        children.Add(new Select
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
        });
        if (Engine.UaPreset == UserAgents.Custom)
        {
            children.Add(new Input
            {
                Value = Engine.UaCustom,
                Placeholder = Tr("ui.ua.custom.placeholder"),
                Size = ControlSize.Small,
                ValueChanged = v => Engine.UaCustom = v,
            });
        }
        children.Add(Hint(Tr("ui.ua.hint")));

        // ---- 存储与录制 ----
        children.Add(new Switch
        {
            Checked = Engine.ShareStorage,
            Label = Tr("ui.shareStorage"),
            Disabled = running,
            CheckedChanged = v => Engine.ShareStorage = v,
        });
        children.Add(Hint(Tr("ui.shareStorage.hint")));
        children.Add(new Switch
        {
            Checked = Engine.Record,
            Label = Tr("ui.record"),
            Disabled = running,
            CheckedChanged = v => Engine.Record = v,
        });
        children.Add(Hint(Tr("ui.record.hint")));

        // ---- 批量截图 ----
        children.Add(SectionLabel(Tr("ui.shot")));
        children.Add(new Input
        {
            Value = Engine.ShotName,
            Placeholder = Tr("ui.shot.placeholder"),
            Size = ControlSize.Small,
            Disabled = State.Status != "running",
            ValueChanged = v => Engine.ShotName = v,
        });
        children.Add(Hint(Tr("ui.shot.hint")));
        children.Add(new Button
        {
            Variant = ButtonVariant.Secondary,
            Size = ControlSize.Small,
            Disabled = State.Status != "running",
            OnClick = _ => Engine.ScreenshotAll(),
            Children = [new Text(Tr("ui.shot.button"))],
        });

        // ---- 启动 / 停止：固定在面板底部，长表单滚动时也始终可见 ----
        var footerChildren = new NodeList
        {
            new Div
            {
                Style = "display:flex;gap:8px;",
                Children =
                [
                    State.Status switch
                    {
                        "idle" => new Button
                        {
                            Variant = ButtonVariant.Primary,
                            OnClick = _ => OnStart?.Invoke(),
                            Children = [new Text(Tr("ui.start"))],
                        },
                        "starting" => new Button
                        {
                            Variant = ButtonVariant.Danger,
                            OnClick = _ => OnCancelStart?.Invoke(),
                            Children = [new Text(Tr("ui.cancel"))],
                        },
                        "cleanup-error" => new Button
                        {
                            Variant = ButtonVariant.Danger,
                            Disabled = true,
                            Children = [new Text(Tr("status.cleanupError"))],
                        },
                        _ => new Button
                        {
                            Variant = ButtonVariant.Danger,
                            OnClick = _ => OnStop?.Invoke(),
                            Children = [new Text(State.Status == "stopping" ? Tr("ui.stopping") : Tr("ui.stop"))],
                        },
                    },
                ],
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

        return new Div
        {
            Style = "width:360px;flex:0 0 360px;min-height:0;display:flex;flex-direction:column;border-right:1px solid var(--arc-border);background-color:var(--arc-surface);",
            Children =
            [
                new Div
                {
                    Style = "flex:1;min-height:0;overflow-y:auto;padding:14px;display:flex;flex-direction:column;gap:8px;",
                    Children = children,
                },
                new Div
                {
                    Style = "flex:0 0 auto;padding:12px 14px;border-top:1px solid var(--arc-border);background-color:var(--arc-surface);display:flex;flex-direction:column;gap:6px;",
                    Children = footerChildren,
                },
            ],
        };
    }

    private Node PageRow(PageConfig cfg, int index, bool templateMode, bool running)
    {
        var label = index == 0 ? Tr("ui.page.primary") : Tr("ui.page.n", index + 1);
        var name = string.IsNullOrWhiteSpace(cfg.Name) ? label : cfg.Name;
        var children = new NodeList
        {
            new Div
            {
                Style = "display:flex;align-items:center;justify-content:space-between;gap:8px;",
                Children =
                [
                    new Text(name) { Style = "font-size:12px;font-weight:600;" },
                    index == 0
                        ? new Badge { Variant = BadgeVariant.Accent, Children = [new Text(Tr("ui.primaryTag"))] }
                        : new Button
                        {
                            Variant = ButtonVariant.Text,
                            Size = ControlSize.Small,
                            Disabled = running || Engine.Configs.Count <= 2,
                            OnClick = _ =>
                            {
                                Engine.RemovePage(cfg.Id);
                                Refresh();
                            },
                            Children = [new Text(Tr("ui.page.remove"))],
                        },
                ],
            },
            new Input
            {
                Value = cfg.Name,
                Placeholder = Tr("ui.page.name"),
                Size = ControlSize.Small,
                Disabled = running,
                ValueChanged = v => cfg.Name = v,
            },
            new Input
            {
                Value = cfg.Url,
                Placeholder = templateMode
                    ? Tr("ui.page.path")
                    : (index == 0 ? Tr("ui.page.urlPrimary") : Tr("ui.page.urlInherit")),
                Size = ControlSize.Small,
                Disabled = running,
                ValueChanged = v => cfg.Url = v,
            },
        };
        if (templateMode)
        {
            children.Add(new Input
            {
                Value = cfg.Vars,
                Placeholder = Tr("ui.vars.placeholder"),
                Size = ControlSize.Small,
                Disabled = running,
                ValueChanged = v => cfg.Vars = v,
            });
            children.Add(new Text(Engine.TemplatePreview(cfg))
            {
                Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;",
            });
        }
        children.Add(new Div
        {
            Style = "display:flex;gap:6px;align-items:center;",
            Children =
            [
                new Input
                {
                    Value = cfg.ResW.ToString("0"),
                    Placeholder = Tr("ui.res.w"),
                    Size = ControlSize.Small,
                    Disabled = running,
                    ValueChanged = v => cfg.ResW = double.TryParse(v, out var n) ? n : cfg.ResW,
                },
                new Input
                {
                    Value = cfg.ResH.ToString("0"),
                    Placeholder = Tr("ui.res.h"),
                    Size = ControlSize.Small,
                    Disabled = running,
                    ValueChanged = v => cfg.ResH = double.TryParse(v, out var n) ? n : cfg.ResH,
                },
            ],
        });

        return new Div
        {
            // 用内联样式而不是 Tailwind 工具类：本工程未接入 AwAUI.Tailwind，
            // Class 里的工具类不会生效（未接入 AwAUI.Tailwind 入口样式表）。
            Style = "flex:0 0 auto;min-width:0;",
            Children = [new Card { Children = children }],
        };
    }

    private static Node SectionLabel(string text) => new Text(text)
    {
        Style = "font-size:11px;font-weight:600;text-transform:uppercase;letter-spacing:0.06em;color:var(--arc-text-muted);margin-top:8px;",
    };

    private static Node Hint(string text) => new Text(text)
    {
        Style = "font-size:11px;line-height:1.5;color:var(--arc-text-muted);",
    };

    private void Refresh() => Changed?.Invoke();

    /// <summary>面板自身需要重绘时（增删页面、切换模板模式）触发。</summary>
    public Action? Changed { get; set; }
}
