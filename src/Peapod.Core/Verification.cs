using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class VerificationCheck
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("selector")] public string Selector { get; set; } = string.Empty;
    [JsonPropertyName("operator")] public string Operator { get; set; } = string.Empty;
    [JsonPropertyName("value")] public string Value { get; set; } = string.Empty;
}

public sealed class VerificationRequest
{
    [JsonPropertyName("checks")] public List<VerificationCheck> Checks { get; set; } = [];
    [JsonPropertyName("timeoutMs")] public double TimeoutMs { get; set; }
}

public sealed class VerificationReport
{
    [JsonPropertyName("taskId")] public string TaskId { get; set; } = string.Empty;
    [JsonPropertyName("runId")] public string RunId { get; set; } = string.Empty;
    [JsonPropertyName("startedAt")] public string StartedAt { get; set; } = string.Empty;
    [JsonPropertyName("endedAt")] public string EndedAt { get; set; } = string.Empty;
    [JsonPropertyName("timeoutMs")] public int TimeoutMs { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "fail";
    [JsonPropertyName("checks")] public List<VerificationCheck> Checks { get; set; } = [];
    [JsonPropertyName("pages")] public List<VerificationPageResult> Pages { get; set; } = [];
    [JsonPropertyName("differences")] public List<VerificationDifference> Differences { get; set; } = [];
    [JsonPropertyName("reportPath")] public string? ReportPath { get; set; }
    [JsonPropertyName("reportError")] public string? ReportError { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class VerificationPageResult
{
    [JsonPropertyName("pageId")] public string PageId { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = "fail";
    [JsonPropertyName("results")] public List<VerificationCheckResult> Results { get; set; } = [];
    [JsonPropertyName("screenshot")] public string? Screenshot { get; set; }
    [JsonPropertyName("screenshotError")] public string? ScreenshotError { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class VerificationCheckResult
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("selector")] public string Selector { get; set; } = string.Empty;
    [JsonPropertyName("operator")] public string Operator { get; set; } = string.Empty;
    [JsonPropertyName("expected")] public string Expected { get; set; } = string.Empty;
    [JsonPropertyName("actual")] public string Actual { get; set; } = string.Empty;
    [JsonPropertyName("pass")] public bool Pass { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class VerificationDifference
{
    [JsonPropertyName("check")] public int Check { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("values")] public List<VerificationValueAt> Values { get; set; } = [];
}

public sealed class VerificationValueAt
{
    [JsonPropertyName("pageId")] public string PageId { get; set; } = string.Empty;
    [JsonPropertyName("page")] public string Page { get; set; } = string.Empty;
    [JsonPropertyName("actual")] public string Actual { get; set; } = string.Empty;
    [JsonPropertyName("pass")] public bool Pass { get; set; }
}

public sealed class VerificationObservation
{
    [JsonPropertyName("href")] public string Href { get; set; } = string.Empty;
    [JsonPropertyName("readyState")] public string ReadyState { get; set; } = string.Empty;
    [JsonPropertyName("httpStatus")] public int HttpStatus { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
    [JsonPropertyName("consoleErrors")] public List<string> ConsoleErrors { get; set; } = [];
    [JsonPropertyName("diagnosticsAvailable")] public bool DiagnosticsAvailable { get; set; }
    [JsonPropertyName("checks")] public List<VerificationObservedCheck> Checks { get; set; } = [];
}

public sealed class VerificationObservedCheck
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("exists")] public bool Exists { get; set; }
    [JsonPropertyName("visible")] public bool Visible { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
    [JsonPropertyName("error")] public string Error { get; set; } = string.Empty;
}

public static class Verification
{
    public const int MaxChecks = 5;
    public const int MaxSelector = 512;
    public const int MaxValue = 2000;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MinTimeout = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan EvalTimeout = TimeSpan.FromSeconds(2);

    public static (List<VerificationCheck> Checks, TimeSpan Timeout, string? Error) Normalize(VerificationRequest req, string lang)
    {
        if (req.Checks.Count == 0 || req.Checks.Count > MaxChecks)
        {
            return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyChecks", MaxChecks));
        }
        var checks = new List<VerificationCheck>(req.Checks.Count);
        for (var i = 0; i < req.Checks.Count; i++)
        {
            var raw = req.Checks[i];
            var c = new VerificationCheck
            {
                Kind = (raw.Kind ?? string.Empty).Trim().ToLowerInvariant(),
                Selector = (raw.Selector ?? string.Empty).Trim(),
                Operator = (raw.Operator ?? string.Empty).Trim().ToLowerInvariant(),
                Value = (raw.Value ?? string.Empty).Trim(),
            };
            if (c.Kind is not ("text" or "dom" or "url" or "http" or "console"))
            {
                return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyKind", i + 1));
            }
            if (c.Operator.Length == 0)
            {
                c.Operator = DefaultOperator(c.Kind);
            }
            if (!ValidOperator(c.Kind, c.Operator))
            {
                return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyOperator", i + 1));
            }
            if (Encoding.UTF8.GetByteCount(c.Selector) > MaxSelector)
            {
                return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifySelector", i + 1, MaxSelector));
            }
            if (Encoding.UTF8.GetByteCount(c.Value) > MaxValue)
            {
                return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyValue", i + 1, MaxValue));
            }
            switch (c.Kind)
            {
                case "text":
                    if (c.Value.Length == 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyValueRequired", i + 1));
                    break;
                case "dom":
                    if (c.Selector.Length == 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifySelectorRequired", i + 1));
                    if (c.Value.Length > 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyValueUnexpected", i + 1));
                    break;
                case "url":
                    if (c.Value.Length == 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyValueRequired", i + 1));
                    if (c.Selector.Length > 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifySelectorUnexpected", i + 1));
                    break;
                case "http":
                    if (c.Selector.Length > 0) return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifySelectorUnexpected", i + 1));
                    if (c.Operator == "equals")
                    {
                        if (!int.TryParse(c.Value, out var status) || status < 100 || status > 599)
                        {
                            return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyHTTP", i + 1));
                        }
                        c.Value = status.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (c.Value.Length > 0)
                    {
                        return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyValueUnexpected", i + 1));
                    }
                    break;
                case "console":
                    if (c.Value.Length > 0 || c.Selector.Length > 0)
                    {
                        return ([], TimeSpan.Zero, I18n.Tr(lang, "err.verifyConsole", i + 1));
                    }
                    break;
            }
            checks.Add(c);
        }
        var timeout = DefaultTimeout;
        if (req.TimeoutMs > 0 && !double.IsNaN(req.TimeoutMs) && !double.IsInfinity(req.TimeoutMs))
        {
            var ms = Math.Clamp(req.TimeoutMs, MinTimeout.TotalMilliseconds, MaxTimeout.TotalMilliseconds);
            timeout = TimeSpan.FromMilliseconds(ms);
        }
        return (checks, timeout, null);
    }

    public static string DefaultOperator(string kind) => kind switch
    {
        "text" or "url" => "contains",
        "dom" => "visible",
        "http" => "success",
        "console" => "clean",
        _ => string.Empty,
    };

    public static bool ValidOperator(string kind, string op) => kind switch
    {
        "text" or "url" => op is "contains" or "equals" or "not_contains",
        "dom" => op is "visible" or "exists",
        "http" => op is "success" or "equals",
        "console" => op is "clean",
        _ => false,
    };

    public static bool HasConsoleCheck(IEnumerable<VerificationCheck> checks) =>
        checks.Any(c => c.Kind == "console");

    public static List<VerificationCheckResult> FailedResults(List<VerificationCheck> checks, string reason)
    {
        var list = new List<VerificationCheckResult>(checks.Count);
        foreach (var c in checks)
        {
            list.Add(new VerificationCheckResult
            {
                Kind = c.Kind,
                Selector = c.Selector,
                Operator = c.Operator,
                Expected = Expected(c),
                Actual = string.Empty,
                Pass = false,
                Error = reason,
            });
        }
        return list;
    }

    public static List<VerificationCheckResult> Evaluate(List<VerificationCheck> checks, VerificationObservation obs)
    {
        var output = new List<VerificationCheckResult>(checks.Count);
        for (var i = 0; i < checks.Count; i++)
        {
            var check = checks[i];
            var result = new VerificationCheckResult
            {
                Kind = check.Kind,
                Selector = check.Selector,
                Operator = check.Operator,
                Expected = Expected(check),
            };
            if (obs.ReadyState == "loading")
            {
                result.Actual = "document loading";
                output.Add(result);
                continue;
            }
            switch (check.Kind)
            {
                case "text":
                {
                    var actual = obs.Text;
                    if (check.Selector.Length > 0)
                    {
                        var observed = ObservedAt(obs, i);
                        if (observed.Error.Length > 0)
                        {
                            result.Error = observed.Error;
                            result.Actual = "selector error";
                            output.Add(result);
                            continue;
                        }
                        if (!observed.Exists)
                        {
                            result.Actual = "element not found";
                            output.Add(result);
                            continue;
                        }
                        actual = observed.Text;
                    }
                    result.Actual = ActualText(actual);
                    result.Pass = TextMatch(check.Operator, actual, check.Value);
                    break;
                }
                case "dom":
                {
                    var observed = ObservedAt(obs, i);
                    if (observed.Error.Length > 0)
                    {
                        result.Error = observed.Error;
                        result.Actual = "selector error";
                    }
                    else if (!observed.Exists)
                    {
                        result.Actual = "not found";
                    }
                    else if (check.Operator == "exists")
                    {
                        result.Actual = "exists";
                        result.Pass = true;
                    }
                    else if (observed.Visible)
                    {
                        result.Actual = "visible";
                        result.Pass = true;
                    }
                    else
                    {
                        result.Actual = "hidden";
                    }
                    break;
                }
                case "url":
                    result.Actual = ActualText(obs.Href);
                    result.Pass = TextMatch(check.Operator, obs.Href, check.Value);
                    break;
                case "http":
                    result.Actual = obs.HttpStatus.ToString(CultureInfo.InvariantCulture);
                    if (check.Operator == "success")
                    {
                        result.Pass = obs.HttpStatus is >= 200 and < 300;
                    }
                    else
                    {
                        result.Pass = int.TryParse(check.Value, out var status) && obs.HttpStatus == status;
                    }
                    break;
                case "console":
                    if (!obs.DiagnosticsAvailable)
                    {
                        result.Actual = "document-start diagnostics unavailable";
                    }
                    else
                    {
                        result.Pass = obs.ConsoleErrors.Count == 0;
                        result.Actual = obs.ConsoleErrors.Count == 0
                            ? "0 errors"
                            : $"{obs.ConsoleErrors.Count} errors: {string.Join(" | ", obs.ConsoleErrors.Take(3))}";
                    }
                    break;
            }
            output.Add(result);
        }
        return output;
    }

    public static bool ResultsPass(IReadOnlyList<VerificationCheckResult> results) =>
        results.Count > 0 && results.All(r => r.Pass);

    public static List<VerificationDifference> BuildDifferences(List<VerificationCheck> checks, List<VerificationPageResult> pages)
    {
        var output = new List<VerificationDifference>();
        for (var i = 0; i < checks.Count; i++)
        {
            var values = new List<VerificationValueAt>(pages.Count);
            var different = false;
            VerificationValueAt? first = null;
            foreach (var page in pages)
            {
                var value = new VerificationValueAt { PageId = page.PageId, Page = page.Name };
                if (i < page.Results.Count)
                {
                    value.Actual = page.Results[i].Actual;
                    value.Pass = page.Results[i].Pass;
                }
                else
                {
                    value.Actual = page.Error ?? string.Empty;
                }
                if (first is null)
                {
                    first = value;
                }
                else if (value.Actual != first.Actual || value.Pass != first.Pass)
                {
                    different = true;
                }
                values.Add(value);
            }
            if (different)
            {
                output.Add(new VerificationDifference { Check = i + 1, Kind = checks[i].Kind, Values = values });
            }
        }
        return output;
    }

    private static VerificationObservedCheck ObservedAt(VerificationObservation obs, int index)
    {
        if (index >= 0 && index < obs.Checks.Count)
        {
            return obs.Checks[index];
        }
        return new VerificationObservedCheck { Index = index, Error = "missing probe result" };
    }

    private static string Expected(VerificationCheck check) => check.Kind switch
    {
        "dom" => check.Operator,
        "http" => check.Operator == "success" ? "2xx" : check.Value,
        "console" => "clean",
        _ => check.Value,
    };

    private static bool TextMatch(string op, string actual, string expected)
    {
        actual = Normalize(actual);
        expected = Normalize(expected);
        return op switch
        {
            "equals" => actual == expected,
            "not_contains" => !actual.Contains(expected, StringComparison.Ordinal),
            _ => actual.Contains(expected, StringComparison.Ordinal),
        };
    }

    private static string Normalize(string s) =>
        string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string ActualText(string s)
    {
        var norm = Normalize(s);
        return norm.Length <= 500 ? norm : norm[..500];
    }

    public static string WriteReport(string dir, VerificationReport report, string lang)
    {
        var htmlPath = Path.Combine(dir, "report.html");
        var passed = report.Pages.Count(p => p.Status == "pass");
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"").Append(Esc(lang)).Append("\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append("<title>").Append(Esc(I18n.Tr(lang, "verify.report.title"))).Append("</title>");
        sb.Append("<style>body{font-family:system-ui,sans-serif;margin:0;background:#f6f7f9;color:#1f2328;line-height:1.5}.wrap{max-width:1180px;margin:0 auto;padding:32px 20px}h1{font-size:22px;margin:0 0 4px}h2{font-size:16px;margin:28px 0 10px}.meta{color:#656d76;font-size:13px;margin-bottom:20px}.summary{display:flex;gap:10px;align-items:center;background:#fff;border:1px solid #d0d7de;border-radius:10px;padding:14px 16px;margin-bottom:18px}.badge{display:inline-block;padding:3px 10px;border-radius:12px;font-size:12px;font-weight:700}.pass{background:#dafbe1;color:#116329}.fail{background:#ffebe9;color:#a40e26}.card{background:#fff;border:1px solid #d0d7de;border-radius:10px;padding:16px;margin-bottom:14px}.cardhead{display:flex;align-items:center;gap:10px;margin-bottom:8px}.name{font-weight:700}.url{color:#656d76;font-size:12px;word-break:break-all;margin-bottom:12px}table{width:100%;border-collapse:collapse;font-size:13px}th,td{text-align:left;vertical-align:top;padding:8px;border-bottom:1px solid #eaeef2;word-break:break-word}th{color:#656d76;font-size:12px}.muted{color:#656d76;font-size:12px}.error{color:#a40e26;font-size:12px;white-space:pre-wrap}.shot img{max-width:100%;max-height:520px;border:1px solid #d0d7de;border-radius:6px;display:block}</style></head><body><div class=\"wrap\">");
        sb.Append("<h1>").Append(Esc(I18n.Tr(lang, "verify.report.title"))).Append("</h1>");
        sb.Append("<div class=\"meta\">").Append(Esc(I18n.Tr(lang, "verify.report.generated", report.StartedAt, report.TaskId, report.RunId))).Append("</div>");
        sb.Append("<div class=\"summary\"><span class=\"badge ").Append(report.Status == "pass" ? "pass" : "fail").Append("\">")
            .Append(Esc(I18n.Tr(lang, "verify.report." + report.Status))).Append("</span><span>")
            .Append(Esc(I18n.Tr(lang, "verify.report.summary", passed, report.Pages.Count, report.Differences.Count))).Append("</span></div>");
        sb.Append("<h2>").Append(Esc(I18n.Tr(lang, "verify.report.checks"))).Append("</h2><div class=\"card\"><table><thead><tr><th>")
            .Append(Esc(I18n.Tr(lang, "verify.kind"))).Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.selector")))
            .Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.operator"))).Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.report.expected"))).Append("</th></tr></thead><tbody>");
        foreach (var check in report.Checks)
        {
            sb.Append("<tr><td>").Append(Esc(check.Kind)).Append("</td><td>").Append(Esc(check.Selector.Length > 0 ? check.Selector : "—"))
                .Append("</td><td>").Append(Esc(check.Operator)).Append("</td><td>").Append(Esc(check.Value)).Append("</td></tr>");
        }
        sb.Append("</tbody></table></div><h2>").Append(Esc(I18n.Tr(lang, "verify.report.pages"))).Append("</h2>");
        for (var i = 0; i < report.Pages.Count; i++)
        {
            var page = report.Pages[i];
            sb.Append("<div class=\"card\"><div class=\"cardhead\"><span class=\"name\">").Append(Esc(page.Name))
                .Append("</span><span class=\"badge ").Append(page.Status == "pass" ? "pass" : "fail").Append("\">")
                .Append(Esc(I18n.Tr(lang, "verify.report." + page.Status))).Append("</span></div><div class=\"url\">")
                .Append(Esc(page.Url)).Append("</div><table><thead><tr><th>").Append(Esc(I18n.Tr(lang, "verify.kind")))
                .Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.report.expected"))).Append("</th><th>")
                .Append(Esc(I18n.Tr(lang, "verify.report.actual"))).Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.result"))).Append("</th></tr></thead><tbody>");
            foreach (var r in page.Results)
            {
                sb.Append("<tr><td>").Append(Esc(r.Kind + (r.Selector.Length > 0 ? " · " + r.Selector : ""))).Append("</td><td>")
                    .Append(Esc(r.Expected)).Append("</td><td>").Append(Esc(r.Actual));
                if (!string.IsNullOrEmpty(r.Error)) sb.Append("<div class=\"error\">").Append(Esc(r.Error)).Append("</div>");
                sb.Append("</td><td><span class=\"badge ").Append(r.Pass ? "pass" : "fail").Append("\">")
                    .Append(Esc(I18n.Tr(lang, r.Pass ? "verify.report.pass" : "verify.report.fail"))).Append("</span></td></tr>");
            }
            sb.Append("</tbody></table>");
            if (!string.IsNullOrEmpty(page.Error)) sb.Append("<div class=\"error\">").Append(Esc(page.Error)).Append("</div>");
            if (!string.IsNullOrEmpty(page.ScreenshotError)) sb.Append("<div class=\"error\">").Append(Esc(page.ScreenshotError)).Append("</div>");
            if (!string.IsNullOrEmpty(page.Screenshot))
            {
                var shotPath = Path.Combine(dir, page.Screenshot.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(shotPath))
                {
                    var b64 = Convert.ToBase64String(File.ReadAllBytes(shotPath));
                    sb.Append("<figure class=\"shot\"><img src=\"data:image/png;base64,").Append(b64).Append("\" alt=\"").Append(Esc(page.Name)).Append("\"></figure>");
                }
            }
            sb.Append("</div>");
        }
        sb.Append("<h2>").Append(Esc(I18n.Tr(lang, "verify.report.differences"))).Append("</h2>");
        if (report.Differences.Count == 0)
        {
            sb.Append("<div class=\"muted\">").Append(Esc(I18n.Tr(lang, "verify.report.noDifferences"))).Append("</div>");
        }
        else
        {
            sb.Append("<div class=\"card\"><table><thead><tr><th>").Append(Esc(I18n.Tr(lang, "verify.check"))).Append("</th><th>")
                .Append(Esc(I18n.Tr(lang, "verify.page"))).Append("</th><th>").Append(Esc(I18n.Tr(lang, "verify.report.actual"))).Append("</th><th>")
                .Append(Esc(I18n.Tr(lang, "verify.result"))).Append("</th></tr></thead><tbody>");
            foreach (var diff in report.Differences)
            {
                foreach (var v in diff.Values)
                {
                    sb.Append("<tr><td>").Append(Esc(diff.Kind)).Append(" #").Append(diff.Check).Append("</td><td>").Append(Esc(v.Page))
                        .Append("</td><td>").Append(Esc(v.Actual)).Append("</td><td><span class=\"badge ").Append(v.Pass ? "pass" : "fail").Append("\">")
                        .Append(Esc(I18n.Tr(lang, v.Pass ? "verify.report.pass" : "verify.report.fail"))).Append("</span></td></tr>");
                }
            }
            sb.Append("</tbody></table></div>");
        }
        sb.Append("</div></body></html>");
        File.WriteAllText(htmlPath, sb.ToString(), new UTF8Encoding(false));
        report.ReportPath = htmlPath;
        File.WriteAllText(Path.Combine(dir, "verification.json"), JsonSerializer.Serialize(report, Json.Options) + "\n");
        return htmlPath;
    }

    private static string Esc(string s) => System.Net.WebUtility.HtmlEncode(s);
}
