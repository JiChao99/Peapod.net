using System;
using System.Collections.Generic;
using System.Linq;
using AwA.Arc;
using AwAUI.UI;
using AwAUI.WebView;
using Peapod.Core;

namespace Peapod;

/// <summary>
/// 右侧舞台：运行中页面卡片（桌面模式叠放、移动模式并排）及顶部状态/工具栏。
/// </summary>
public sealed partial class Stage : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public AppState State { get; set; } = new();
    public List<PageRecord> Pages { get; set; } = [];
    public string Lang { get; set; } = "zh";
    public Action<string>? OnSelect { get; set; }
    public Action? OnToggleRecordings { get; set; }

    protected override bool PropsEqual(Component other)
    {
        if (other is not Stage o) return false;
        return ReferenceEquals(Engine, o.Engine)
            && EqualityComparer<AppState>.Default.Equals(State, o.State)
            && ReferenceEquals(Pages, o.Pages)
            && EqualityComparer<string>.Default.Equals(Lang, o.Lang)
            && EqualityComparer<Action<string>?>.Default.Equals(OnSelect, o.OnSelect)
            && EqualityComparer<Action?>.Default.Equals(OnToggleRecordings, o.OnToggleRecordings);
    }

    protected override void AdoptProps(Component other)
    {
        if (other is not Stage o) return;
        Engine = o.Engine;
        State = o.State;
        Pages = o.Pages;
        Lang = o.Lang;
        OnSelect = o.OnSelect;
        OnToggleRecordings = o.OnToggleRecordings;
    }

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        var pages = Pages;
        if (State.Status is "idle" or "cleanup-error" || pages.Count == 0)
        {
            return new Div
            {
                Style = "flex:1;min-width:0;min-height:0;width:100%;max-width:100%;overflow:hidden;display:flex;align-items:center;justify-content:center;background-color:var(--arc-background);",
                Children =
                [
                    new Div
                    {
                        Style = "display:flex;flex-direction:column;align-items:center;justify-content:center;gap:10px;color:var(--arc-text-muted);padding:24px;text-align:center;",
                        Children =
                        [
                            new Icon(ArcIcons.Globe) { Size = "44px" },
                            new Text(State.Status == "cleanup-error" && State.Message.Length > 0
                                ? State.Message
                                : Tr("ui.stage.empty"))
                            {
                                Style = "font-size:13px;line-height:1.5;max-width:420px;",
                            },
                        ],
                    },
                ],
            };
        }

        var mobile = State.Status == "running" && Engine.TaskViewMode == "mobile";
        var children = new NodeList();
        var z = 1;
        foreach (var page in pages)
        {
            if (page.Host is not WebViewPageHost host)
            {
                continue;
            }
            var isActive = page.Id == State.ActiveId;
            var wrapperStyle = mobile
                ? "display:flex;flex-direction:column;min-width:0;min-height:0;border:1px solid var(--arc-border);border-radius:14px;overflow:hidden;background-color:var(--arc-surface);"
                : $"position:absolute;inset:0;z-index:{(isActive ? 100 : z)};display:flex;flex-direction:column;min-height:0;overflow:hidden;border:1px solid var(--arc-border);border-radius:14px;background-color:var(--arc-surface);";
            z++;

            children.Add(new Div
            {
                Key = page.Id,
                Style = wrapperStyle,
                Children =
                [
                    CardHeader(page, isActive, mobile),
                    new Div
                    {
                        Style = mobile
                            ? "flex:1;min-height:360px;position:relative;border-top:1px solid var(--arc-border);"
                            : "flex:1;min-height:0;position:relative;",
                        Children =
                        [
                            new WebView
                            {
                                Key = "web-" + page.Id,
                                Controller = host.Controller,
                                Source = host.InitialUri,
                                AutoFreezeOnOverlay = true,
                                Style = mobile
                                    ? "position:absolute;inset:0;width:100%;height:100%;"
                                    : "flex:1;width:100%;min-height:0;border-top:1px solid var(--arc-border);",
                            },
                        ],
                    },
                    page.LastError is not null ? ErrorRow(page.LastError) : new Div(),
                    page.NavError is not null ? NavErrorRow(page.NavError) : new Div(),
                ],
            });
        }

        var readyCount = pages.Count(p => p.Status == "ready");
        var allReady = readyCount == pages.Count && pages.Count > 0;
        var header = new Div
        {
            Style = "flex:0 0 auto;display:flex;align-items:center;justify-content:space-between;gap:12px;padding:8px 14px;border-bottom:1px solid var(--arc-border);background-color:var(--arc-surface);",
            Children =
            [
                new Text(mobile ? Tr("ui.mobile.title", pages.Count) : Tr("ui.desktop.title"))
                {
                    Style = "font-size:13px;font-weight:600;color:var(--arc-foreground);",
                },
                new Div
                {
                    Style = "display:flex;align-items:center;gap:6px;",
                    Children =
                    [
                        new Badge
                        {
                            Variant = allReady ? BadgeVariant.Success : BadgeVariant.Warning,
                            ShowDot = true,
                            Children = [new Text(Tr("ui.stage.ready", readyCount, pages.Count))],
                        },
                        Ui.IconButton(
                            ArcIcons.Camera,
                            Tr("ui.shot.button"),
                            _ => Engine.ScreenshotAll(),
                            disabled: State.Status != "running"),
                        Ui.IconButton(
                            ArcIcons.Database,
                            Tr("ui.rec.toggle"),
                            _ => OnToggleRecordings?.Invoke()),
                    ],
                },
            ],
        };

        var containerStyle = mobile
            ? "flex:1;min-width:0;max-width:100%;min-height:0;overflow:auto;padding:12px;display:grid;grid-template-columns:repeat(auto-fit,minmax(420px,1fr));grid-auto-rows:minmax(360px,1fr);gap:12px;align-content:stretch;"
            : "flex:1;min-width:0;max-width:100%;min-height:0;position:relative;overflow:hidden;padding:12px;";

        return new Div
        {
            Style = "flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;background-color:var(--arc-background);",
            Children =
            [
                header,
                new Div
                {
                    Style = containerStyle,
                    Children = children,
                },
            ],
        };
    }

    private Node CardHeader(PageRecord page, bool isActive, bool mobile)
    {
        var (label, variant) = page.Status switch
        {
            "ready" => (Tr("page.ready"), BadgeVariant.Success),
            "error" => (Tr("page.error"), BadgeVariant.Danger),
            "paused" => (Tr("page.paused"), BadgeVariant.Warning),
            "closed" => (Tr("page.closed"), BadgeVariant.Outline),
            _ => (Tr("page.loading"), BadgeVariant.Secondary),
        };

        var titleRow = new Div
        {
            Style = "display:flex;align-items:center;gap:7px;min-width:0;",
            Children =
            [
                new Icon(page.IsPrimary ? ArcIcons.House : ArcIcons.Globe) { Size = "14px" },
                new Text(page.Name) { Style = "font-size:13px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;" },
                page.IsPrimary
                    ? new Badge { Variant = BadgeVariant.Accent, Children = [new Text(Tr("ui.primaryTag"))] }
                    : new Div(),
                new Badge { Variant = variant, ShowDot = true, Children = [new Text(label)] },
                new Text(page.Url)
                {
                    Style = "font-size:11px;color:var(--arc-text-muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex:1;min-width:0;",
                },
            ],
        };

        var actions = new Div
        {
            Style = "display:flex;align-items:center;gap:4px;flex:0 0 auto;",
            Children =
            [
                page.IsPrimary
                    ? new Div()
                    : new Switch
                    {
                        Checked = page.SyncOn,
                        Label = Tr("ui.sync"),
                        CheckedChanged = v => Engine.SetSync(page.Id, v),
                    },
                Ui.IconButton(
                    ArcIcons.RefreshCw,
                    Tr("ui.reload"),
                    _ => Engine.ReloadPage(page.Id)),
            ],
        };

        return new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:10px;padding:7px 10px;background-color:var(--arc-surface);cursor:pointer;",
            OnClick = _ => OnSelect?.Invoke(page.Id),
            Children = [titleRow, actions],
        };
    }

    private static Node ErrorRow(SyncError error) => new Div
    {
        Style = "padding:6px 10px;font-size:11px;background-color:var(--arc-danger-subtle);color:var(--arc-danger);border-top:1px solid var(--arc-border);",
        Children =
        [
            new Text($"{error.Operation} · {error.Code}: {error.Message}"),
        ],
    };

    private static Node NavErrorRow(NavFailure failure) => new Div
    {
        Style = "padding:6px 10px;font-size:11px;background-color:var(--arc-warning-subtle);color:var(--arc-warning);border-top:1px solid var(--arc-border);word-break:break-all;",
        Children =
        [
            new Text($"{failure.Name} · {failure.Url} {failure.Description}"),
        ],
    };
}
