using System.Text;
using AwA.Arc;
using AwAUI.UI;
using Peapod.Core;
using ArcButton = AwA.Arc.Button;

namespace Peapod;

/// <summary>验证面板：输入自然语言/逐行断言，调用 Core 验证并展示每页 PASS/FAIL 与报告路径。</summary>
public sealed partial class VerificationPanel : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public Action? OnClose { get; set; }

    private readonly State<string> _input = new(string.Empty);
    private readonly State<bool> _busy = new(false);
    private readonly State<VerificationReport?> _report = new((VerificationReport?)null);
    private readonly State<string> _error = new(string.Empty);

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override Node Build()
    {
        _ = _input.Value;
        _ = _busy.Value;
        _ = _error.Value;
        var report = _report.Value;
        var content = new NodeList();
        content.Add(new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
            Children =
            [
                new Text(Tr("verify.title")) { Style = "font-size:16px;font-weight:600;" },
                new ArcButton
                {
                    Variant = ButtonVariant.Ghost,
                    Size = ControlSize.Small,
                    OnClick = _ => OnClose?.Invoke(),
                    Children = [new Text("✕")],
                },
            ],
        });
        var body = new NodeList();
        body.Add(new Textarea
        {
            Value = _input.Value,
            Placeholder = Tr("verify.placeholder"),
            Rows = 3,
            Disabled = _busy.Value,
            ValueChanged = v => _input.Value = v,
        });
        body.Add(new Div
        {
            Style = "display:flex;align-items:center;justify-content:space-between;gap:8px;",
            Children =
            [
                new Text(_error.Value.Length > 0 ? _error.Value : report?.ReportPath is { Length: > 0 } path ? path : "")
                {
                    Style = $"font-size:11px;color:{(_error.Value.Length > 0 ? "var(--arc-danger)" : "var(--arc-text-muted)")};word-break:break-all;flex:1;min-width:0;",
                },
                new ArcButton
                {
                    Variant = ButtonVariant.Primary,
                    Size = ControlSize.Small,
                    Disabled = _busy.Value,
                    OnClick = e => { _ = RunAsync(); },
                    Children = [new Text(_busy.Value ? Tr("verify.running") : Tr("verify.run"))],
                },
            ],
        });
        if (report is null)
        {
            body.Add(new Text(Tr("verify.empty")) { Style = "font-size:12px;color:var(--arc-text-muted);padding:12px 0;" });
        }
        else
        {
            var passed = report.Pages.Count(p => p.Status == "pass");
            body.Add(new Div
            {
                Style = "display:flex;align-items:center;gap:8px;",
                Children =
                [
                    new Badge
                    {
                        Variant = report.Status == "pass" ? BadgeVariant.Success : BadgeVariant.Danger,
                        Children = [new Text(Tr("verify.report." + report.Status))],
                    },
                    new Text(Tr("verify.report.summary", passed, report.Pages.Count, report.Differences.Count))
                    {
                        Style = "font-size:12px;color:var(--arc-text-muted);",
                    },
                ],
            });
            foreach (var page in report.Pages)
            {
                var rows = new NodeList();
                var resultIndex = 0;
                foreach (var r in page.Results)
                {
                    var rowKey = $"vr-{page.PageId}-{resultIndex++}";
                    rows.Add(new Div
                    {
                        Style = "display:flex;align-items:flex-start;gap:8px;padding:5px 0;border-top:1px solid var(--arc-border);font-size:11px;",
                        Children =
                        [
                            new Badge
                            {
                                Key = rowKey,
                                Variant = r.Pass ? BadgeVariant.Success : BadgeVariant.Danger,
                                Children = [new Text(Tr(r.Pass ? "verify.pass" : "verify.fail"))],
                            },
                            new Text($"{r.Kind}{(r.Selector.Length > 0 ? " · " + r.Selector : "")} · {r.Operator} · {r.Expected}")
                            {
                                Style = "flex:1;min-width:0;word-break:break-all;",
                            },
                            new Text(r.Actual + (string.IsNullOrEmpty(r.Error) ? "" : " · " + r.Error))
                            {
                                Style = "max-width:45%;color:var(--arc-text-muted);word-break:break-all;",
                            },
                        ],
                    });
                }
                body.Add(new Card
                {
                    Key = "vp-" + page.PageId,
                    Children =
                    [
                        new Div
                        {
                            Style = "padding:10px;display:flex;flex-direction:column;gap:4px;",
                            Children =
                            [
                                new Div
                                {
                                    Style = "display:flex;align-items:center;gap:8px;",
                                    Children =
                                    [
                                        new Text(page.Name) { Style = "font-size:13px;font-weight:600;flex:1;" },
                                        new Badge
                                        {
                                            Key = "vs-" + page.PageId,
                                            Variant = page.Status == "pass" ? BadgeVariant.Success : BadgeVariant.Danger,
                                            Children = [new Text(Tr("verify.report." + page.Status))],
                                        },
                                    ],
                                },
                                new Text(page.Url) { Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;" },
                                new Div { Children = rows },
                                page.Error is { Length: > 0 } ? new Text(page.Error) { Style = "font-size:11px;color:var(--arc-danger);" } : new Div(),
                            ],
                        },
                    ],
                });
            }
        }
        content.Add(new ScrollArea
        {
            Orientation = ScrollOrientation.Vertical,
            Rest = new AttributeDictionary { ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;" },
            Children =
            [
                new Div
                {
                    Style = "padding:14px 18px;display:flex;flex-direction:column;gap:10px;",
                    Children = body,
                },
            ],
        });
        return new Div
        {
            Style = "position:absolute;inset:0;z-index:220;display:flex;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(1000px,92vw);height:min(760px,88vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children = content,
                },
            ],
        };
    }

    private async Task RunAsync()
    {
        if (_busy.Value)
        {
            return;
        }
        var lines = _input.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var checks = new List<VerificationCheck>();
        string? bad = null;
        if (lines.Length <= 1)
        {
            var (parsed, unrecognized) = VerifyNl.Parse(_input.Value);
            checks.AddRange(parsed);
            bad = unrecognized;
        }
        else
        {
            foreach (var line in lines)
            {
                var (parsed, unrecognized) = VerifyNl.Parse(line);
                if (unrecognized is not null)
                {
                    bad = unrecognized;
                    break;
                }
                checks.AddRange(parsed);
            }
        }
        if (bad is not null)
        {
            _error.Value = Tr("err.verifyNl", bad);
            return;
        }
        if (checks.Count == 0 || checks.Count > Verification.MaxChecks)
        {
            _error.Value = Tr("err.verifyChecks", Verification.MaxChecks);
            return;
        }
        _busy.Value = true;
        _error.Value = string.Empty;
        try
        {
            var (report, err) = await Engine.RunVerificationAsync(new VerificationRequest { Checks = checks }).ConfigureAwait(false);
            Ui.OnUi(this, () =>
            {
                _report.Value = report;
                _error.Value = err ?? string.Empty;
                _busy.Value = false;
            });
        }
        catch (Exception ex)
        {
            Ui.OnUi(this, () =>
            {
                _error.Value = ex.Message;
                _busy.Value = false;
            });
        }
    }
}

/// <summary>页面差异面板：标题、正文行与截图对比主页面。</summary>
public sealed partial class PageDiffPanel : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public Action? OnClose { get; set; }

    private readonly State<PageDiffResult?> _result = new((PageDiffResult?)null);
    private readonly State<Dictionary<string, byte[]>> _shots = new(new Dictionary<string, byte[]>());
    private readonly State<bool> _onlyDiff = new(false);
    private readonly State<bool> _busy = new(false);
    private readonly State<string> _error = new(string.Empty);

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override void OnMount()
    {
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_busy.Value)
        {
            return;
        }
        _busy.Value = true;
        _error.Value = string.Empty;
        try
        {
            var (result, shots, err) = await Engine.RefreshPageDiffAsync().ConfigureAwait(false);
            Ui.OnUi(this, () =>
            {
                _result.Value = result;
                _shots.Value = shots;
                _error.Value = err ?? string.Empty;
                _busy.Value = false;
            });
        }
        catch (Exception ex)
        {
            Ui.OnUi(this, () =>
            {
                _error.Value = ex.Message;
                _busy.Value = false;
            });
        }
    }

    protected override Node Build()
    {
        _ = _onlyDiff.Value;
        _ = _busy.Value;
        _ = _error.Value;
        var result = _result.Value;
        var shots = _shots.Value;
        var pages = result?.Pages ?? [];
        var cards = new NodeList();
        foreach (var page in pages)
        {
            if (_onlyDiff.Value && !page.Different)
            {
                continue;
            }
            var lines = new NodeList();
            foreach (var line in page.Lines)
            {
                lines.Add(new Text(line.Text)
                {
                    Style = $"font-size:11px;line-height:1.45;word-break:break-word;{(line.Changed ? "background-color:var(--arc-warning-subtle);color:var(--arc-warning);" : "")}",
                });
            }
            Node shotNode = shots.TryGetValue(page.Snapshot.Id, out var png) && png.Length > 0
                ? new Image { Source = "data:image/png;base64," + Convert.ToBase64String(png), Alt = page.Snapshot.Name, Width = 240 }
                : new Text(Tr("verify.report.screenshotMissing")) { Style = "font-size:11px;color:var(--arc-text-muted);" };
            cards.Add(new Card
            {
                Key = "pd-" + page.Snapshot.Id,
                Children =
                [
                    new Div
                    {
                        Style = "padding:10px;display:flex;flex-direction:column;gap:6px;",
                        Children =
                        [
                            new Div
                            {
                                Style = "display:flex;align-items:center;gap:8px;",
                                Children =
                                [
                                    new Text(page.Snapshot.Name) { Style = "font-size:13px;font-weight:600;flex:1;" },
                                    new Badge
                                    {
                                        Key = "pdb-" + page.Snapshot.Id,
                                        Variant = page.Different ? BadgeVariant.Warning : BadgeVariant.Success,
                                        Children = [new Text(Tr(page.Different ? "pagediff.different" : "pagediff.identical"))],
                                    },
                                ],
                            },
                            new Text(page.Snapshot.Url) { Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;" },
                            page.TitleDifferent ? new Text($"{Tr("pagediff.titleDiff")}: {page.Snapshot.Title}") { Style = "font-size:11px;color:var(--arc-warning);" } : new Div(),
                            page.Missing > 0 ? new Text(Tr("pagediff.missing", page.Missing)) { Style = "font-size:11px;color:var(--arc-warning);" } : new Div(),
                            page.Snapshot.Error is { Length: > 0 } err ? new Text(err) { Style = "font-size:11px;color:var(--arc-danger);" } : new Div(),
                            new Div { Style = "display:flex;gap:12px;align-items:flex-start;", Children = [shotNode, new Div { Style = "flex:1;min-width:0;display:flex;flex-direction:column;gap:1px;max-height:220px;overflow:hidden;", Children = lines }] },
                        ],
                    },
                ],
            });
        }
        return new Div
        {
            Style = "position:absolute;inset:0;z-index:220;display:flex;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(1100px,94vw);height:min(800px,90vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;gap:10px;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
                            Children =
                            [
                                new Text(Tr("pagediff.title")) { Style = "font-size:16px;font-weight:600;flex:1;" },
                                result is not null
                                    ? new Text(Tr("pagediff.summary", result.DifferentCount, result.IdenticalCount)) { Style = "font-size:11px;color:var(--arc-text-muted);" }
                                    : new Div(),
                                new Switch
                                {
                                    Checked = _onlyDiff.Value,
                                    Label = Tr("pagediff.onlyDiff"),
                                    CheckedChanged = v => _onlyDiff.Value = v,
                                },
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Secondary,
                                    Size = ControlSize.Small,
                                    Disabled = _busy.Value,
                                    OnClick = e => { _ = RefreshAsync(); },
                                    Children = [new Text(Tr("pagediff.refresh"))],
                                },
                                new ArcButton
                                {
                                    Variant = ButtonVariant.Ghost,
                                    Size = ControlSize.Small,
                                    OnClick = _ => OnClose?.Invoke(),
                                    Children = [new Text("✕")],
                                },
                            ],
                        },
                        _error.Value.Length > 0 ? new Text(_error.Value) { Style = "padding:10px 18px;font-size:12px;color:var(--arc-danger);" } : new Div(),
                        new ScrollArea
                        {
                            Orientation = ScrollOrientation.Vertical,
                            Rest = new AttributeDictionary { ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;" },
                            Children =
                            [
                                new Div
                                {
                                    Style = "padding:14px 18px;display:grid;grid-template-columns:repeat(auto-fit,minmax(320px,1fr));gap:12px;",
                                    Children = cards,
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }
}

/// <summary>流程时间线面板：操作与导航步骤、每页 URL/状态，关联录制截图。</summary>
public sealed partial class FlowPanel : Component
{
    public PeapodEngine Engine { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public int Revision { get; set; }
    public Action? OnClose { get; set; }

    private readonly State<List<FlowStep>> _steps = new(new List<FlowStep>());
    private readonly State<int> _selected = new(0);

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override void OnMount() => Refresh();

    private void Refresh()
    {
        var steps = Engine.FlowStepsSnapshot();
        _steps.Value = steps;
        if (steps.Count > 0)
        {
            _selected.Value = steps[^1].Seq;
        }
    }

    protected override Node Build()
    {
        _ = Revision;
        var steps = Engine.FlowStepsSnapshot();
        var selectedSeq = _selected.Value;
        FlowStep? selected = steps.FirstOrDefault(s => s.Seq == selectedSeq) ?? steps.LastOrDefault();
        var list = new NodeList();
        if (steps.Count == 0)
        {
            list.Add(new Text(Tr("flow.empty")) { Style = "font-size:12px;color:var(--arc-text-muted);" });
        }
        foreach (var step in steps.AsEnumerable().Reverse())
        {
            var isSelected = step.Seq == selectedSeq;
            list.Add(new Div
            {
                Style = $"padding:7px 9px;border-radius:8px;cursor:pointer;display:flex;gap:8px;align-items:center;border:1px solid {(isSelected ? "var(--arc-accent)" : "transparent")};background-color:{(isSelected ? "var(--arc-accent-subtle)" : "var(--arc-surface)")};",
                OnClick = _ => _selected.Value = step.Seq,
                Children =
                [
                    new Text(step.Seq.ToString("D2")) { Style = "font-size:11px;color:var(--arc-text-muted);width:22px;" },
                    new Div
                    {
                        Style = "flex:1;min-width:0;display:flex;flex-direction:column;",
                        Children =
                        [
                            new Text(FlowFormat.StepLabel(step, Lang)) { Style = "font-size:12px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;" },
                            new Text($"{step.At.ToLocalTime():HH:mm:ss} · {Tr("rec.src." + step.Source)}")
                            {
                                Style = "font-size:10px;color:var(--arc-text-muted);",
                            },
                        ],
                    },
                    step.RecSeq > 0 ? new Icon(ArcIcons.Image) { Size = "12px" } : new Div(),
                ],
            });
        }
        var detail = new NodeList();
        if (selected is not null)
        {
            detail.Add(new Text(FlowFormat.StepLabel(selected, Lang)) { Style = "font-size:15px;font-weight:600;" });
            detail.Add(new Text(selected.Url) { Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;" });
            foreach (var page in selected.Pages)
            {
                detail.Add(new Div
                {
                    Style = "display:flex;align-items:center;gap:8px;padding:6px 8px;border:1px solid var(--arc-border);border-radius:8px;font-size:11px;",
                    Children =
                    [
                        new Badge
                        {
                            Key = "fp-" + page.Id,
                            Variant = page.Diverged ? BadgeVariant.Warning : page.Status == "ready" ? BadgeVariant.Success : BadgeVariant.Secondary,
                            Children = [new Text(Tr("page." + page.Status))],
                        },
                        new Text(page.Name) { Style = "font-weight:600;white-space:nowrap;" },
                        new Text(page.Url) { Style = "color:var(--arc-text-muted);flex:1;min-width:0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;" },
                    ],
                });
            }
            if (selected.RecSeq > 0 && selected.RecDir.Length > 0)
            {
                var dir = Path.Combine(selected.RecDir, "steps", selected.RecSeq.ToString("D4"));
                var added = false;
                if (Directory.Exists(dir))
                {
                    foreach (var shot in Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.Ordinal))
                    {
                        var path = RecordingView.SafeArtifactPath(selected.RecDir, Path.GetRelativePath(selected.RecDir, shot));
                        if (path is null)
                        {
                            continue;
                        }
                        try
                        {
                            var data = "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(path));
                            detail.Add(new Image { Source = data, Alt = Path.GetFileName(shot), Width = 220 });
                            added = true;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                if (!added)
                {
                    detail.Add(new Text(Tr("rec.noShots")) { Style = "font-size:11px;color:var(--arc-text-muted);" });
                }
            }
            else if (selected.RecSeq == 0)
            {
                detail.Add(new Text(Tr("rec.noShots")) { Style = "font-size:11px;color:var(--arc-text-muted);" });
            }
        }
        return new Div
        {
            Style = "position:absolute;inset:0;z-index:220;display:flex;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(1000px,92vw);height:min(740px,88vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;gap:8px;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
                            Children =
                            [
                                new Text(Tr("flow.title")) { Style = "font-size:16px;font-weight:600;flex:1;" },
                                new ArcButton { Variant = ButtonVariant.Secondary, Size = ControlSize.Small, OnClick = _ => Refresh(), Children = [new Text(Tr("pagediff.refresh"))] },
                                new ArcButton { Variant = ButtonVariant.Ghost, Size = ControlSize.Small, OnClick = _ => OnClose?.Invoke(), Children = [new Text("✕")] },
                            ],
                        },
                        new Div
                        {
                            Style = "flex:1;min-height:0;display:flex;",
                            Children =
                            [
                                new ScrollArea
                                {
                                    Orientation = ScrollOrientation.Vertical,
                                    Rest = new AttributeDictionary { ["style"] = "width:300px;flex:0 0 300px;min-height:0;border-right:1px solid var(--arc-border);display:flex;flex-direction:column;" },
                                    Children = [new Div { Style = "padding:10px;display:flex;flex-direction:column;gap:4px;", Children = list }],
                                },
                                new ScrollArea
                                {
                                    Orientation = ScrollOrientation.Vertical,
                                    Rest = new AttributeDictionary { ["style"] = "flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;" },
                                    Children = [new Div { Style = "padding:14px;display:flex;flex-direction:column;gap:8px;", Children = detail }],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }
}

/// <summary>证据面板：合并截图批次、录制与验证报告。</summary>
public sealed partial class EvidencePanel : Component
{
    public string Lang { get; set; } = "zh";
    public int Revision { get; set; }
    public Action? OnClose { get; set; }

    private readonly State<List<EvidenceItem>> _items = new(new List<EvidenceItem>());
    private int _lastRevision = -1;

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    protected override void OnMount() => Refresh();

    private void Refresh()
    {
        _lastRevision = Revision;
        _items.Value = Evidence.Scan(Lang);
    }

    protected override Node Build()
    {
        var items = _items.Value;
        if (Revision != _lastRevision)
        {
            _lastRevision = Revision;
            items = Evidence.Scan(Lang);
        }
        var rows = new NodeList();
        if (items.Count == 0)
        {
            rows.Add(new Text(Tr("evidence.empty")) { Style = "font-size:12px;color:var(--arc-text-muted);" });
        }
        foreach (var item in items)
        {
            rows.Add(new Div
            {
                Style = "display:flex;align-items:center;gap:10px;padding:8px 10px;border:1px solid var(--arc-border);border-radius:10px;background-color:var(--arc-surface);",
                Children =
                [
                    new Badge
                    {
                        Key = "ev-" + item.Kind + "-" + item.Title,
                        Variant = item.Kind == "verification" ? BadgeVariant.Accent : item.Kind == "recording" ? BadgeVariant.Warning : BadgeVariant.Secondary,
                        Children = [new Text(Tr("evidence.kind." + item.Kind))],
                    },
                    new Div
                    {
                        Style = "flex:1;min-width:0;display:flex;flex-direction:column;gap:1px;",
                        Children =
                        [
                            new Text(item.Title) { Style = "font-size:12px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;" },
                            new Text($"{item.Meta} · {item.At.ToLocalTime():yyyy-MM-dd HH:mm:ss}") { Style = "font-size:11px;color:var(--arc-text-muted);" },
                            new Text(item.Path) { Style = "font-size:10px;color:var(--arc-text-muted);word-break:break-all;" },
                        ],
                    },
                ],
            });
        }
        return new Div
        {
            Style = "position:absolute;inset:0;z-index:220;display:flex;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(960px,92vw);height:min(740px,88vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;gap:8px;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
                            Children =
                            [
                                new Text(Tr("evidence.title")) { Style = "font-size:16px;font-weight:600;flex:1;" },
                                new ArcButton { Variant = ButtonVariant.Secondary, Size = ControlSize.Small, OnClick = _ => Refresh(), Children = [new Text(Tr("pagediff.refresh"))] },
                                new ArcButton { Variant = ButtonVariant.Ghost, Size = ControlSize.Small, OnClick = _ => OnClose?.Invoke(), Children = [new Text("✕")] },
                            ],
                        },
                        new ScrollArea
                        {
                            Orientation = ScrollOrientation.Vertical,
                            Rest = new AttributeDictionary { ["style"] = "flex:1;min-height:0;width:100%;display:flex;flex-direction:column;" },
                            Children = [new Div { Style = "padding:14px 18px;display:flex;flex-direction:column;gap:6px;", Children = rows }],
                        },
                    ],
                },
            ],
        };
    }
}
