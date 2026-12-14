using Button = AwA.Arc.Button;
using Input = AwA.Arc.Input;
using AwA.Arc;
using AwAUI.UI;
using AwAUI.WebView;
using Peapod.Core;

namespace Peapod;

/// <summary>
/// 右侧舞台：运行中的页面卡片（桌面模式叠放、移动模式并排），每张卡片带状态徽标、
/// 同步开关、重载与错误信息，并挂载各自的 WebView。
/// </summary>
public sealed partial class Stage : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public AppState State { get; set; } = new();
    /// <summary>由外壳在同一次持锁快照里一并传入，避免 Stage 再单独加锁取样。</summary>
    public List<PageRecord> Pages { get; set; } = [];
    public string Lang { get; set; } = "zh";
    public Action<string>? OnSelect { get; set; }

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        var pages = Pages;
        if (State.Status is "idle" or "cleanup-error" || pages.Count == 0)
        {
            return new Div
            {
                Style = "flex:1;min-width:0;min-height:0;width:100%;max-width:100%;overflow:hidden;display:flex;align-items:center;justify-content:center;",
                Children =
                [
                    new EmptyState
                    {
                        Title = Tr("ui.noSelection"),
                        Description = State.Status == "cleanup-error" && State.Message.Length > 0
                            ? State.Message
                            : Tr("ui.stage.empty"),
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
                // Key 让协调器按页复用节点，避免每次引擎状态刷新都卸载/重挂原生 WebView。
                Key = page.Id,
                Style = wrapperStyle,
                Children =
                [
                    CardHeader(page, isActive, mobile),
                    // 原生 WebView 的定位靠 element 盒：移动模式下网格行高是自动的，
                    // 直接 flex:1 会拿到不确定高度（原生视图被摆成 0 高、页面空白）。
                    // 用一个确定高度的定位容器包住，与桌面模式的 position:absolute 写法一致。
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

        var containerStyle = mobile
            ? "flex:1;min-width:0;max-width:100%;min-height:0;overflow:auto;padding:12px;display:grid;grid-template-columns:repeat(auto-fit,minmax(420px,1fr));gap:12px;align-content:start;"
            : "flex:1;min-width:0;max-width:100%;min-height:0;position:relative;overflow:hidden;padding:12px;";

        return new Div
        {
            Style = containerStyle,
            Children = children,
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
            Style = "display:flex;align-items:center;gap:8px;min-width:0;",
            Children =
            [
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
            Style = "display:flex;align-items:center;gap:8px;flex:0 0 auto;",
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
                new Button
                {
                    Variant = ButtonVariant.Ghost,
                    Size = ControlSize.Small,
                    OnClick = _ => Engine.ReloadPage(page.Id),
                    Children = [new Text(Tr("ui.reload"))],
                },
            ],
        };

        var header = new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:10px;padding:8px 10px;background-color:var(--arc-surface);cursor:pointer;",
            OnClick = _ => OnSelect?.Invoke(page.Id),
            Children = [titleRow, actions],
        };
        return header;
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
