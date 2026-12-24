using Button = AwA.Arc.Button;
using Input = AwA.Arc.Input;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwA.Arc;
using AwAUI.Controls.Primitives;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>录制会话：目录、启动设置与计数摘要。</summary>
public sealed class RecordingSession
{
    public string Dir { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public JsonNode? SessionJson { get; init; }
    public JsonNode? SummaryJson { get; init; }
    public IReadOnlyList<string> StepDirs { get; init; } = [];
    public IReadOnlyList<JsonNode> Dialogs { get; init; } = [];
    public string ScriptPath => Path.Combine(Dir, "script.jsonl");
    public bool HasScript => File.Exists(ScriptPath);
}

/// <summary>
/// 录制记录浏览器：左侧会话列表，右侧步骤时间线与每步的页面缩略图，
/// 支持在运行中的任务上回放该会话，以及导出自包含的 HTML 报告。
/// </summary>
public sealed partial class RecordingsBrowser : Component
{
    private const int MaxVisibleSteps = 60;

    public PeapodEngine Engine { get; set; } = new();
    public string Lang { get; set; } = "zh";
    public bool Recording { get; set; }
    public string? RecordDir { get; set; }
    public Action? OnClose { get; set; }

    private readonly State<int> _refresh = new(0);
    private readonly State<string?> _selected = new((string?)null);
    private List<RecordingSession>? _sessions;
    private bool _lastRecording;
    private string? _lastRecordDir;

    private string Tr(string key, params object?[] args) => I18n.Tr(Lang, key, args);

    private static string SessionsRoot => Artifacts.RecordingRoot();

    public static List<RecordingSession> LoadSessions()
    {
        if (!Directory.Exists(SessionsRoot))
        {
            return [];
        }
        var sessions = new List<RecordingSession>();
        List<string> dirs;
        try
        {
            dirs = Directory.GetDirectories(SessionsRoot)
                .OrderByDescending(d => d, StringComparer.Ordinal)
                .Take(80)
                .ToList();
        }
        catch (IOException)
        {
            return sessions;
        }
        catch (UnauthorizedAccessException)
        {
            return sessions;
        }
        foreach (var dir in dirs)
        {
            var session = ReadJsonNode(Path.Combine(dir, "session.json"));
            var summary = ReadJsonNode(Path.Combine(dir, "summary.json"));
            var stepsDir = Path.Combine(dir, "steps");
            List<string> steps = [];
            try
            {
                if (Directory.Exists(stepsDir))
                {
                    steps = Directory.GetDirectories(stepsDir).OrderBy(d => d, StringComparer.Ordinal).ToList();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            var dialogs = new List<JsonNode>();
            var dialogPath = Path.Combine(dir, "dialogs.jsonl");
            foreach (var line in RecordingView.ReadJsonLines(dialogPath))
            {
                try
                {
                    if (JsonNode.Parse(line) is JsonObject node)
                    {
                        dialogs.Add(node);
                    }
                }
                catch (JsonException)
                {
                }
            }
            sessions.Add(new RecordingSession
            {
                Dir = dir,
                Name = Path.GetFileName(dir),
                SessionJson = session,
                SummaryJson = summary,
                StepDirs = steps,
                Dialogs = dialogs,
            });
        }
        return sessions;
    }

    private static JsonNode? ReadJsonNode(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > RecordingView.MaxMetadataBytes)
            {
                return null;
            }
            return JsonNode.Parse(File.ReadAllText(path));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    protected override Node Build()
    {
        _ = _refresh.Value;
        if (!string.Equals(_lastRecordDir, RecordDir, StringComparison.Ordinal) ||
            (_lastRecording && !Recording))
        {
            _sessions = null;
        }
        _lastRecording = Recording;
        _lastRecordDir = RecordDir;
        var sessions = _sessions ??= LoadSessions();
        if (_selected.Value is not null && sessions.All(s => s.Dir != _selected.Value))
        {
            _selected.Value = null;
        }
        var selected = sessions.FirstOrDefault(s => s.Dir == _selected.Value);

        var list = new NodeList
        {
            RowHeader(Tr("rec.list"), () =>
            {
                // 只有显式刷新才重新扫描磁盘，避免每次父级重建都重读所有 session/summary JSON。
                _sessions = null;
                _refresh.Value++;
            }),
        };
        if (sessions.Count == 0)
        {
            list.Add(new Text(Tr("rec.empty"))
            {
                Style = "font-size:12px;line-height:1.6;color:var(--arc-text-muted);",
            });
        }
        foreach (var s in sessions)
        {
            var isSelected = s.Dir == _selected.Value;
            list.Add(new Div
            {
                Style = $"padding:8px 10px;border-radius:10px;cursor:pointer;font-size:12px;border:1px solid {(isSelected ? "var(--arc-accent)" : "transparent")};background-color:{(isSelected ? "var(--arc-accent-subtle)" : "transparent")};",
                OnClick = _ => _selected.Value = s.Dir,
                Children =
                [
                    new Text(s.Name) { Style = "font-weight:600;word-break:break-all;" },
                    new Text(SummaryLine(s)) { Style = "color:var(--arc-text-muted);font-size:11px;" },
                ],
            });
        }

        return new Div
        {
            Style = "position:absolute;inset:0;z-index:200;display:flex;flex-direction:column;background-color:var(--arc-scrim);",
            Children =
            [
                new Div
                {
                    Style = "width:min(1100px,92vw);height:min(760px,88vh);margin:auto;display:flex;flex-direction:column;border-radius:16px;border:1px solid var(--arc-border);background-color:var(--arc-background);overflow:hidden;box-shadow:var(--arc-shadow-floating);",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;justify-content:space-between;padding:14px 18px;border-bottom:1px solid var(--arc-border);",
                            Children =
                            [
                                new Text(Tr("rec.title")) { Style = "font-size:16px;font-weight:600;" },
                                new Button
                                {
                                    Variant = ButtonVariant.Ghost,
                                    Size = ControlSize.Small,
                                    OnClick = _ => OnClose?.Invoke(),
                                    Children = [new Text("✕")],
                                },
                            ],
                        },
                        new Div
                        {
                            Style = "flex:1;min-height:0;display:flex;",
                            Children =
                            [
                                new Div
                                {
                                    Style = "width:300px;flex:0 0 300px;overflow-y:auto;padding:12px;border-right:1px solid var(--arc-border);display:flex;flex-direction:column;gap:6px;",
                                    Children = list,
                                },
                                new Div
                                {
                                    Style = "flex:1;min-width:0;overflow-y:auto;padding:16px;",
                                    Children = [Detail(selected)],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
    }

    private string SummaryLine(RecordingSession s)
    {
        var ops = SafeInt(s.SummaryJson, "operations") ?? s.StepDirs.Count;
        var pages = PagesArray(s.SessionJson)?.Count ?? 0;
        return Tr("rec.ops", ops) + " · " + Tr("rec.pages", pages);
    }

    private static JsonArray? PagesArray(JsonNode? sessionJson) =>
        sessionJson is JsonObject obj && obj["pages"] is JsonArray arr ? arr : null;

    private static List<string> PageNames(RecordingSession s)
    {
        var names = new List<string>();
        if (PagesArray(s.SessionJson) is { } pages)
        {
            foreach (var p in pages)
            {
                var name = SafeStr(p, "name");
                if (name.Length > 0)
                {
                    names.Add(name);
                }
            }
        }
        return names;
    }

    private static string SafeStr(JsonNode? node, string key, string fallback = "")
    {
        if (node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text))
        {
            return text;
        }
        return fallback;
    }

    private static int? SafeInt(JsonNode? node, string key)
    {
        if (node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<int>(out var number))
        {
            return number;
        }
        return null;
    }

    private Node RowHeader(string title, Action onRefresh) => new Div
    {
        Style = "display:flex;align-items:center;justify-content:space-between;margin-bottom:4px;",
        Children =
        [
            new Text(title) { Style = "font-size:11px;font-weight:600;text-transform:uppercase;letter-spacing:0.06em;color:var(--arc-text-muted);" },
            new Button
            {
                Variant = ButtonVariant.Text,
                Size = ControlSize.Small,
                OnClick = _ => onRefresh(),
                Children = [new Text(Tr("rec.refresh"))],
            },
        ],
    };

    private Node Detail(RecordingSession? session)
    {
        if (session is null)
        {
            return new Text(Tr("rec.noDetail"))
            {
                Style = "font-size:13px;color:var(--arc-text-muted);",
            };
        }
        var children = new NodeList
        {
            new Text(session.Name) { Style = "font-size:15px;font-weight:600;word-break:break-all;" },
        };

        var writeError = SafeStr(session.SummaryJson, "writeError");
        if (writeError.Length > 0)
        {
            children.Add(Tag(Tr("rec.errTag"), Tr("rec.writeErr", writeError)));
        }
        var userAgent = SafeStr(session.SessionJson, "userAgent");
        if (userAgent.Length > 0)
        {
            children.Add(new Text("UA: " + userAgent)
            {
                Style = "font-size:11px;color:var(--arc-text-muted);word-break:break-all;",
            });
        }
        children.Add(new Text(Tr("rec.steps", session.StepDirs.Count))
        {
            Style = "font-size:12px;color:var(--arc-text-muted);",
        });
        if (session.Dialogs.Count > 0)
        {
            children.Add(new Text(Tr("rec.dialogs", session.Dialogs.Count))
            {
                Style = "font-size:12px;color:var(--arc-text-muted);margin-top:6px;",
            });
            foreach (var dialog in session.Dialogs)
            {
                var kind = SafeStr(dialog, "kind", "dialog");
                var pageName = SafeStr(dialog, "pageName");
                var text = SafeStr(dialog, "text");
                var value = SafeStr(dialog, "value");
                var shot = SafeStr(dialog, "shot");
                var skipped = SafeStr(dialog, "shotSkipped");
                var shotPath = RecordingView.SafeArtifactPath(session.Dir, shot) ?? "";
                var dialogChildren = new NodeList
                {
                    new Div
                    {
                        Style = "display:flex;align-items:center;gap:6px;",
                        Children =
                        [
                            new Badge
                            {
                                Key = "dlg-" + (SafeInt(dialog, "seq")?.ToString() ?? text),
                                Variant = BadgeVariant.Warning,
                                Children = [new Text(kind)],
                            },
                            new Text(pageName) { Style = "font-size:11px;color:var(--arc-text-muted);" },
                        ],
                    },
                    new Text(text.Length > 0 ? text : value)
                    {
                        Style = "font-size:12px;word-break:break-word;",
                    },
                };
                if (shotPath.Length > 0 && File.Exists(shotPath))
                {
                    dialogChildren.Add(new Image { Source = shotPath, Alt = kind, Width = 168 });
                }
                else if (skipped.Length > 0)
                {
                    dialogChildren.Add(new Text(skipped) { Style = "font-size:11px;color:var(--arc-text-muted);" });
                }
                children.Add(new Div
                {
                    Style = "margin:6px 0;padding:8px;border:1px solid var(--arc-border);border-radius:10px;background-color:var(--arc-surface);display:flex;flex-direction:column;gap:4px;",
                    Children = dialogChildren,
                });
            }
        }

        var buttons = new Div
        {
            Style = "display:flex;gap:8px;margin:8px 0 14px;",
            Children =
            [
                new Button
                {
                    Variant = ButtonVariant.Primary,
                    Size = ControlSize.Small,
                    Disabled = !session.HasScript,
                    OnClick = _ =>
                    {
                        var (steps, err) = Engine.StartReplay(session.ScriptPath, Replay.DefaultDelay);
                        Engine.SetNotice(err ?? I18n.Tr(Lang, "notice.recReplaying", steps));
                    },
                    Children = [new Text(Tr("rec.replay"))],
                },
                new Button
                {
                    Variant = ButtonVariant.Secondary,
                    Size = ControlSize.Small,
                    Disabled = session.StepDirs.Count == 0 && session.Dialogs.Count == 0,
                    OnClick = _ =>
                    {
                        var path = ExportHtml(session, Lang);
                        Engine.SetNotice(I18n.Tr(Lang, "notice.recExported", path));
                    },
                    Children = [new Text(Tr("rec.export"))],
                },
            ],
        };
        children.Add(buttons);

        var shown = session.StepDirs.Take(MaxVisibleSteps).ToList();
        foreach (var stepDir in shown)
        {
            children.Add(StepCard(session, stepDir));
        }
        if (session.StepDirs.Count > shown.Count)
        {
            children.Add(new Text(Tr("rec.truncated", shown.Count, session.StepDirs.Count))
            {
                Style = "font-size:11px;color:var(--arc-text-muted);margin-top:8px;",
            });
        }
        return new Div { Children = children };
    }

    private static Node Tag(string label, string detail) => new Div
    {
        Style = "display:flex;gap:6px;align-items:center;font-size:11px;color:var(--arc-danger);",
        Children =
        [
            new Badge { Variant = BadgeVariant.Danger, Children = [new Text(label)] },
            new Text(detail),
        ],
    };

    private Node StepCard(RecordingSession session, string stepDir)
    {
        var name = Path.GetFileName(stepDir);
        List<string> shotFiles = [];
        try
        {
            if (Directory.Exists(stepDir))
            {
                shotFiles = Directory.GetFiles(stepDir, "*.png").ToList();
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var shots = RecordingView.OrderStepShots(shotFiles, PageNames(session));
        var images = new NodeList();
        foreach (var shot in shots)
        {
            images.Add(new Div
            {
                Style = "display:flex;flex-direction:column;gap:4px;min-width:0;",
                Children =
                [
                    new Image
                    {
                        Source = shot,
                        Alt = Path.GetFileName(shot),
                        Width = 168,
                    },
                    new Text(Path.GetFileNameWithoutExtension(shot))
                    {
                        Style = "font-size:10px;color:var(--arc-text-muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;",
                    },
                ],
            });
        }
        if (images.Count == 0)
        {
            images.Add(new Text(Tr("rec.noShots"))
            {
                Style = "font-size:11px;color:var(--arc-text-muted);",
            });
        }
        return new Div
        {
            Style = "margin-bottom:14px;padding:10px;border:1px solid var(--arc-border);border-radius:12px;background-color:var(--arc-surface);",
            Children =
            [
                new Text("#" + name) { Style = "font-size:12px;font-weight:600;margin-bottom:8px;" },
                new Div
                {
                    Style = "display:flex;flex-wrap:wrap;gap:10px;",
                    Children = images,
                },
            ],
        };
    }

    /// <summary>导出自包含 HTML 报告：所有缩略图以 data URI 内嵌，单文件可直接附到 PR。</summary>
    public static string ExportHtml(RecordingSession session, string lang)
    {
        var tr = (string key, params object?[] args) => I18n.Tr(lang, key, args);
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"").Append(lang).Append("\"><head><meta charset=\"utf-8\">");
        html.Append("<title>").Append(System.Net.WebUtility.HtmlEncode(tr("rec.report.title"))).Append("</title>");
        html.Append("<style>body{font-family:system-ui,sans-serif;margin:0;background:#0b1020;color:#e5e7eb;}");
        html.Append(".wrap{max-width:1100px;margin:0 auto;padding:24px;}");
        html.Append(".step{border:1px solid #1f2937;border-radius:12px;padding:12px;margin-bottom:14px;background:#111827;}");
        html.Append(".shots{display:flex;flex-wrap:wrap;gap:10px;}");
        html.Append(".shot{display:flex;flex-direction:column;gap:4px;font-size:11px;color:#9ca3af;}");
        html.Append("img{width:220px;border-radius:8px;border:1px solid #1f2937;}</style></head><body><div class=\"wrap\">");
        html.Append("<h1>").Append(System.Net.WebUtility.HtmlEncode(tr("rec.report.title"))).Append("</h1>");
        html.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(
            tr("rec.report.generated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")))).Append("</p>");
        html.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(session.Name)).Append("</p>");

        if (session.Dialogs.Count > 0)
        {
            html.Append("<h2>").Append(System.Net.WebUtility.HtmlEncode(tr("rec.dialogs", session.Dialogs.Count))).Append("</h2>");
            foreach (var dialog in session.Dialogs)
            {
                var kind = SafeStr(dialog, "kind", "dialog");
                var pageName = SafeStr(dialog, "pageName");
                var text = SafeStr(dialog, "text");
                var value = SafeStr(dialog, "value");
                var shot = SafeStr(dialog, "shot");
                html.Append("<div class=\"step\"><strong>").Append(System.Net.WebUtility.HtmlEncode(kind + " · " + pageName))
                    .Append("</strong><p>").Append(System.Net.WebUtility.HtmlEncode(text.Length > 0 ? text : value)).Append("</p>");
                if (shot.Length > 0)
                {
                    var shotPath = RecordingView.SafeArtifactPath(session.Dir, shot);
                    if (shotPath is not null && File.Exists(shotPath))
                    {
                        html.Append("<img alt=\"").Append(System.Net.WebUtility.HtmlEncode(kind)).Append("\" src=\"data:image/png;base64,")
                            .Append(Convert.ToBase64String(File.ReadAllBytes(shotPath))).Append("\">");
                    }
                }
                html.Append("</div>");
            }
        }
        foreach (var stepDir in session.StepDirs)
        {
            html.Append("<div class=\"step\"><strong>#").Append(System.Net.WebUtility.HtmlEncode(Path.GetFileName(stepDir)))
                .Append("</strong><div class=\"shots\">");
            List<string> shotFiles = [];
            try
            {
                if (Directory.Exists(stepDir))
                {
                    shotFiles = Directory.GetFiles(stepDir, "*.png").ToList();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (var shot in RecordingView.OrderStepShots(shotFiles, PageNames(session)))
            {
                var data = Convert.ToBase64String(File.ReadAllBytes(shot));
                html.Append("<div class=\"shot\"><img alt=\"")
                    .Append(System.Net.WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(shot)))
                    .Append("\" src=\"data:image/png;base64,").Append(data).Append("\"><span>")
                    .Append(System.Net.WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(shot)))
                    .Append("</span></div>");
            }
            html.Append("</div></div>");
        }
        html.Append("</div></body></html>");

        var path = Path.Combine(session.Dir, "report.html");
        File.WriteAllText(path, html.ToString(), new UTF8Encoding(false));
        return path;
    }
}
