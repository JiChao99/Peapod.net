using System;
using System.Collections.Generic;
using System.Linq;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.WebView;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;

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
    public Action<string>? OnOpenPanel { get; set; }
    public Action? OnStop { get; set; }
    public Action? OnCancelStart { get; set; }
    public bool SidebarCollapsed { get; set; }

    private readonly State<string?> _detailsId = new((string?)null);
    private readonly State<string> _urlDraft = new(string.Empty);
    private readonly State<double> _guideX = new(-1);
    private readonly State<double> _guideY = new(-1);
    private string? _dragId;
    private long _dragPointer;
    private double _dragStartX, _dragStartY, _dragOrigX, _dragOrigY;
    private string? _resizeId;
    private long _resizePointer;
    private double _resizeStartX, _resizeOrigW;

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        _ = _detailsId.Value;
        _ = _urlDraft.Value;
        _ = _guideX.Value;
        _ = _guideY.Value;
        var pages = Pages;
        if (State.Status is "idle" or "cleanup-error" || pages.Count == 0)
        {
            var emptyChildren = new NodeList
            {
                new Icon(ArcIcons.Globe) { Size = "44px" },
                new Text(State.Status == "cleanup-error" && State.Message.Length > 0
                    ? State.Message
                    : Tr("ui.stage.empty"))
                {
                    Style = "font-size:13px;line-height:1.5;max-width:420px;",
                },
            };
            if (SidebarCollapsed)
            {
                emptyChildren.Add(new Div
                {
                    Style = "display:flex;align-items:center;gap:6px;padding:5px 10px;border-radius:var(--arc-radius-control);background-color:var(--arc-surface-muted);border:1px solid var(--arc-border);max-width:420px;",
                    Children =
                    [
                        new Icon(ArcIcons.PanelLeft) { Size = "13px" },
                        new Text(Tr("ui.stage.sidebarHidden"))
                        {
                            Style = "font-size:12px;line-height:1.45;color:var(--arc-text-muted);text-align:left;white-space:normal;",
                        },
                    ],
                });
            }
            return new Div
            {
                Style = "flex:1;min-width:0;min-height:0;width:100%;max-width:100%;overflow:hidden;display:flex;align-items:center;justify-content:center;background-color:var(--arc-background);",
                Children =
                [
                    new Div
                    {
                        Style = "display:flex;flex-direction:column;align-items:center;justify-content:center;gap:10px;color:var(--arc-text-muted);padding:24px;text-align:center;",
                        Children = emptyChildren,
                    },
                ],
            };
        }

        var mobile = State.Status == "running" && Engine.TaskViewMode == "mobile";
        var free = State.Status == "running" && Engine.TaskViewMode == "free";
        double contentW = 0, contentH = 0;
        if (free)
        {
            foreach (var p in pages)
            {
                var h = p.CanvasW * p.ResH / Math.Max(1, p.ResW) + PeapodEngine.CanvasHeaderHeight;
                contentW = Math.Max(contentW, p.CanvasX + p.CanvasW + 24);
                contentH = Math.Max(contentH, p.CanvasY + h + 24);
            }
        }
        var children = new NodeList();
        var z = 1;
        foreach (var page in pages)
        {
            if (page.Host is not WebViewPageHost host)
            {
                continue;
            }
            var isActive = page.Id == State.ActiveId;
            var canvasH = page.CanvasW * page.ResH / Math.Max(1, page.ResW) + PeapodEngine.CanvasHeaderHeight;
            var wrapperStyle = free
                ? $"position:absolute;left:{page.CanvasX:0.#}px;top:{page.CanvasY:0.#}px;width:{page.CanvasW:0.#}px;height:{canvasH:0.#}px;z-index:{(isActive ? 100 : z)};display:flex;flex-direction:column;min-height:0;overflow:hidden;border:1px solid var(--arc-border);border-radius:14px;background-color:var(--arc-surface);box-shadow:var(--arc-shadow-floating);"
                : mobile
                    ? "display:flex;flex-direction:column;min-width:0;min-height:0;border:1px solid var(--arc-border);border-radius:14px;overflow:hidden;background-color:var(--arc-surface);"
                    : $"position:absolute;inset:0;z-index:{(isActive ? 100 : z)};display:flex;flex-direction:column;min-height:0;overflow:hidden;border:1px solid var(--arc-border);border-radius:14px;background-color:var(--arc-surface);";
            z++;

            var cardChildren = new NodeList
            {
                CardHeader(page, isActive, mobile, free),
                page.Id == _detailsId.Value ? UrlEditor(page) : new Div(),
                new Div
                {
                    Style = mobile
                        ? "flex:1;min-height:360px;position:relative;border-top:1px solid var(--arc-border);"
                        : "flex:1;min-height:0;position:relative;display:flex;flex-direction:column;",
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
            };
            if (free)
            {
                cardChildren.Add(ResizeHandle(page));
            }
            children.Add(new Div
            {
                Key = page.Id,
                Style = wrapperStyle,
                Children = cardChildren,
            });
        }

        var readyCount = pages.Count(p => p.Status == "ready");
        var allReady = readyCount == pages.Count && pages.Count > 0;
        var headerActions = new NodeList
        {
            new Badge
            {
                Variant = allReady ? BadgeVariant.Success : BadgeVariant.Warning,
                ShowDot = true,
                Children = [new Text(Tr("ui.stage.ready", readyCount, pages.Count))],
            },
        };
        if (SidebarCollapsed)
        {
            if (State.Status == "running")
            {
                headerActions.Add(new ArcButton
                {
                    Variant = ButtonVariant.Danger,
                    Size = ControlSize.Small,
                    OnClick = _ => OnStop?.Invoke(),
                    Children =
                    [
                        new Icon(ArcIcons.Square) { Size = "12px" },
                        new Text(Tr("ui.stop")),
                    ],
                });
            }
            else if (State.Status == "starting")
            {
                headerActions.Add(new ArcButton
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    OnClick = _ => OnCancelStart?.Invoke(),
                    Children = [new Text(Tr("ui.cancel"))],
                });
            }
        }
        headerActions.AddRange(
        [
            Ui.IconButton(
                ArcIcons.ShieldCheck,
                Tr("verify.button"),
                _ => OnOpenPanel?.Invoke("verify"),
                disabled: State.Status != "running"),
            Ui.IconButton(
                ArcIcons.Columns2,
                Tr("pagediff.title"),
                _ => OnOpenPanel?.Invoke("pagediff"),
                disabled: State.Status != "running"),
            Ui.IconButton(
                ArcIcons.Clock,
                Tr("flow.title"),
                _ => OnOpenPanel?.Invoke("flow")),
            Ui.IconButton(
                ArcIcons.FolderOpen,
                Tr("evidence.title"),
                _ => OnOpenPanel?.Invoke("evidence")),
            Ui.IconButton(
                ArcIcons.Camera,
                Tr("ui.shot.button"),
                _ => Engine.ScreenshotAll(),
                disabled: State.Status != "running"),
            free
                ? Ui.IconButton(
                    ArcIcons.Maximize2,
                    Tr("ui.canvas.fit"),
                    _ =>
                    {
                        var size = Root?.Host?.Window.ClientSize;
                        Engine.FitCanvasLayout(
                            Math.Max(320, (size?.Width ?? 1200) - (SidebarCollapsed ? 40 : 420)),
                            Math.Max(320, (size?.Height ?? 800) - 160));
                    })
                : new Div(),
            free
                ? Ui.IconButton(
                    ArcIcons.Image,
                    Tr("ui.canvas.shot"),
                    e => { _ = CanvasCapture.CaptureCanvasAsync(Engine, Lang); })
                : new Div(),
            Ui.IconButton(
                ArcIcons.Database,
                Tr("ui.rec.toggle"),
                _ => OnToggleRecordings?.Invoke()),
        ]);
        var header = new Div
        {
            Style = "flex:0 0 auto;display:flex;align-items:center;justify-content:space-between;gap:12px;padding:8px 14px;border-bottom:1px solid var(--arc-border);background-color:var(--arc-surface);",
            Children =
            [
                new Text(mobile ? Tr("ui.mobile.title", pages.Count) : free ? Tr("ui.canvas.title", pages.Count) : Tr("ui.desktop.title"))
                {
                    Style = "font-size:13px;font-weight:600;color:var(--arc-foreground);",
                },
                new Div
                {
                    Style = "display:flex;align-items:center;gap:6px;",
                    Children = headerActions,
                },
            ],
        };

        if (free)
        {
            var inner = new NodeList(children);
            if (_guideX.Value >= 0)
            {
                inner.Add(new Div
                {
                    Style = $"position:absolute;left:{_guideX.Value:0.#}px;top:0;width:1px;height:{contentH:0.#}px;background-color:var(--arc-accent);opacity:.75;pointer-events:none;",
                });
            }
            if (_guideY.Value >= 0)
            {
                inner.Add(new Div
                {
                    Style = $"position:absolute;left:0;top:{_guideY.Value:0.#}px;width:{contentW:0.#}px;height:1px;background-color:var(--arc-accent);opacity:.75;pointer-events:none;",
                });
            }
            return new Div
            {
                Style = "flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;background-color:var(--arc-background);",
                Children =
                [
                    header,
                    new Div
                    {
                        Style = "flex:1;min-width:0;max-width:100%;min-height:0;overflow:auto;position:relative;",
                        Children =
                        [
                            new Div
                            {
                                Style = $"position:relative;width:{contentW:0.#}px;height:{contentH:0.#}px;min-width:100%;min-height:100%;",
                                Children = inner,
                            },
                        ],
                    },
                ],
            };
        }
        var containerStyle = mobile
            ? "flex:1;min-width:0;max-width:100%;min-height:0;overflow:auto;padding:12px;display:grid;grid-template-columns:repeat(auto-fit,minmax(420px,1fr));grid-auto-rows:minmax(360px,1fr);gap:12px;align-content:stretch;"
            : "flex:1;min-width:0;max-width:100%;min-height:0;position:relative;overflow:hidden;padding:12px;";
        var mobileHint = mobile && pages.Count > 1
            ? new Div
            {
                Style = "flex:0 0 auto;padding:6px 14px;border-bottom:1px solid var(--arc-border);background-color:var(--arc-surface);font-size:11px;color:var(--arc-text-muted);",
                Children = [new Text(Tr("ui.mobile.hint"))],
            }
            : new Div();

        return new Div
        {
            Style = "flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;background-color:var(--arc-background);",
            Children =
            [
                header,
                mobileHint,
                new Div
                {
                    Style = containerStyle,
                    Children = children,
                },
            ],
        };
    }

    private Node UrlEditor(PageRecord page) => new Div
    {
        Style = "display:flex;align-items:flex-end;gap:8px;padding:8px 10px;border-top:1px solid var(--arc-border);background-color:var(--arc-surface);",
        Children =
        [
            new Div
            {
                Style = "flex:1;min-width:0;display:flex;",
                Children =
                [
                    new AwA.Arc.Input
                    {
                        Value = _urlDraft.Value,
                        Placeholder = Tr("ui.page.urlLabel"),
                        Size = ControlSize.Small,
                        ValueChanged = v => _urlDraft.Value = v,
                    },
                ],
            },
            new Text(Tr("ui.page.urlHint"))
            {
                Style = "font-size:10px;color:var(--arc-text-muted);max-width:180px;",
            },
            new AwA.Arc.Button
            {
                Variant = ButtonVariant.Secondary,
                Size = ControlSize.Small,
                OnClick = _ =>
                {
                    var err = Engine.NavigatePage(page.Id, _urlDraft.Value);
                    if (err is not null)
                    {
                        Engine.SetNotice(err);
                    }
                },
                Children = [new Text(Tr("ui.page.urlOpen"))],
            },
        ],
    };

    private Node CardHeader(PageRecord page, bool isActive, bool mobile, bool free)
    {
        var (label, variant) = page.Status switch
        {
            "ready" => (Tr("page.ready"), BadgeVariant.Success),
            "error" => (Tr("page.error"), BadgeVariant.Danger),
            "paused" => (Tr("page.paused"), BadgeVariant.Warning),
            "closed" => (Tr("page.closed"), BadgeVariant.Outline),
            _ => (Tr("page.loading"), BadgeVariant.Secondary),
        };

        var locked = State.PrimaryOnly && !page.IsPrimary;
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
                locked
                    ? new Badge { Variant = BadgeVariant.Outline, Children = [new Text(Tr("ui.primaryOnly"))] }
                    : new Div(),
                new Text(page.Url)
                {
                    Style = "font-size:11px;color:var(--arc-text-muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex:1;min-width:0;",
                },
            ],
        };

        var detailsOpen = page.Id == _detailsId.Value;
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
                        Disabled = locked,
                        CheckedChanged = v => Engine.SetSync(page.Id, v),
                    },
                Ui.IconButton(
                    detailsOpen ? ArcIcons.ChevronUp : ArcIcons.ChevronDown,
                    Tr(detailsOpen ? "ui.page.collapse" : "ui.page.expand"),
                    _ =>
                    {
                        if (detailsOpen)
                        {
                            _detailsId.Value = null;
                        }
                        else
                        {
                            _detailsId.Value = page.Id;
                            _urlDraft.Value = page.Url;
                        }
                    }),
                Ui.IconButton(
                    ArcIcons.RefreshCw,
                    Tr("ui.reload"),
                    _ => Engine.ReloadPage(page.Id),
                    disabled: locked),
            ],
        };

        return new Div
        {
            Style = $"display:flex;align-items:center;justify-content:space-between;gap:10px;padding:7px 10px;background-color:var(--arc-surface);cursor:{(free ? "move" : "pointer")};",
            OnClick = _ => OnSelect?.Invoke(page.Id),
            OnPointerDown = free ? e => OnHeaderPointerDown(page, e) : null,
            OnPointerMove = free ? e => OnHeaderPointerMove(page, e) : null,
            OnPointerUp = free ? e => OnHeaderPointerUp(page, e) : null,
            Children = [titleRow, actions],
        };
    }

    private Node ResizeHandle(PageRecord page) => new Div
    {
        Style = "position:absolute;right:4px;bottom:4px;width:22px;height:22px;border-radius:6px;display:flex;align-items:center;justify-content:center;background-color:var(--arc-surface);border:1px solid var(--arc-border-strong);color:var(--arc-text-muted);cursor:nwse-resize;z-index:120;",
        OnPointerDown = e => OnResizeDown(page, e),
        OnPointerMove = e => OnResizeMove(page, e),
        OnPointerUp = e => OnResizeUp(page, e),
        Children = [new Icon(ArcIcons.Maximize2) { Size = "12px" }],
    };

    private void OnHeaderPointerDown(PageRecord page, PointerEvent e)
    {
        if (e.Button != PointerButtons.Left)
        {
            return;
        }
        _dragId = page.Id;
        _dragPointer = e.PointerId;
        _dragStartX = e.Position.X;
        _dragStartY = e.Position.Y;
        _dragOrigX = page.CanvasX;
        _dragOrigY = page.CanvasY;
        e.CurrentTarget?.SetPointerCapture(e.PointerId);
        OnSelect?.Invoke(page.Id);
    }

    private void OnHeaderPointerMove(PageRecord page, PointerEvent e)
    {
        if (_dragId != page.Id || _dragPointer != e.PointerId)
        {
            return;
        }
        var x = Math.Max(0, _dragOrigX + (e.Position.X - _dragStartX));
        var y = Math.Max(0, _dragOrigY + (e.Position.Y - _dragStartY));
        var h = page.CanvasW * page.ResH / Math.Max(1, page.ResW) + PeapodEngine.CanvasHeaderHeight;
        var others = Pages.Where(p => p.Id != page.Id).ToList();
        var (sx, gx) = SnapAxis(x, page.CanvasW, others.Select(o => o.CanvasX).Concat(others.Select(o => o.CanvasX + o.CanvasW)).Concat(others.Select(o => o.CanvasX + o.CanvasW / 2)));
        var (sy, gy) = SnapAxis(y, h, others.Select(o => o.CanvasY).Concat(others.Select(o => o.CanvasY + o.CanvasW * o.ResH / Math.Max(1, o.ResW) + PeapodEngine.CanvasHeaderHeight)).Concat(others.Select(o => o.CanvasY + (o.CanvasW * o.ResH / Math.Max(1, o.ResW) + PeapodEngine.CanvasHeaderHeight) / 2)));
        _guideX.Value = gx;
        _guideY.Value = gy;
        Engine.SetCanvasLayout(page.Id, sx, sy, page.CanvasW);
    }

    private void OnHeaderPointerUp(PageRecord page, PointerEvent e)
    {
        if (_dragId != page.Id || _dragPointer != e.PointerId)
        {
            return;
        }
        _dragId = null;
        _guideX.Value = -1;
        _guideY.Value = -1;
        e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
    }

    private void OnResizeDown(PageRecord page, PointerEvent e)
    {
        if (e.Button != PointerButtons.Left)
        {
            return;
        }
        _resizeId = page.Id;
        _resizePointer = e.PointerId;
        _resizeStartX = e.Position.X;
        _resizeOrigW = page.CanvasW;
        e.CurrentTarget?.SetPointerCapture(e.PointerId);
    }

    private void OnResizeMove(PageRecord page, PointerEvent e)
    {
        if (_resizeId != page.Id || _resizePointer != e.PointerId)
        {
            return;
        }
        var w = Math.Clamp(_resizeOrigW + (e.Position.X - _resizeStartX), PeapodEngine.CanvasMinWidth, PeapodEngine.CanvasMaxWidth);
        Engine.SetCanvasLayout(page.Id, page.CanvasX, page.CanvasY, w);
    }

    private void OnResizeUp(PageRecord page, PointerEvent e)
    {
        if (_resizeId != page.Id || _resizePointer != e.PointerId)
        {
            return;
        }
        _resizeId = null;
        e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
    }

    private static (double Value, double Guide) SnapAxis(double value, double size, IEnumerable<double> targets)
    {
        var best = 6.0;
        var result = value;
        var guide = -1.0;
        foreach (var target in targets)
        {
            foreach (var edge in new[] { value, value + size, value + size / 2 })
            {
                var diff = target - edge;
                if (Math.Abs(diff) < best)
                {
                    best = Math.Abs(diff);
                    result = value + diff;
                    guide = target;
                }
            }
        }
        return (Math.Max(0, result), guide);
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
