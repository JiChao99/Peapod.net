using System.Globalization;
using System.Text.Json;

namespace Peapod.Core;

public sealed partial class PeapodEngine
{
    private bool _verifyBusy;

    public VerificationReport? LastVerification { get; private set; }

    /// <summary>在所有运行中的页面上执行 1–5 条验证检查，保存截图与 HTML/JSON 报告。</summary>
    public async Task<(VerificationReport? Report, string? Error)> RunVerificationAsync(
        VerificationRequest req, CancellationToken ct = default)
    {
        var lang = CurrentLang;
        var (checks, timeout, normErr) = Verification.Normalize(req, lang);
        if (normErr is not null)
        {
            return (null, normErr);
        }
        string taskId;
        List<(PageRecord Page, IPageHost Host)> targets = [];
        lock (_mu)
        {
            if (_status != "running")
            {
                return (null, TrLang(lang, "err.verifyNotRunning"));
            }
            if (_verifyBusy)
            {
                return (null, TrLang(lang, "err.verifyBusy"));
            }
            if (Verification.HasConsoleCheck(checks))
            {
                var found = false;
                foreach (var id in _order)
                {
                    if (_pages.TryGetValue(id, out var p) && !p.Closed)
                    {
                        found = true;
                        if (!p.Diagnostics)
                        {
                            return (null, TrLang(lang, "err.verifyDiagnostics"));
                        }
                    }
                }
                if (!found)
                {
                    return (null, TrLang(lang, "err.verifyNotRunning"));
                }
            }
            foreach (var id in _order)
            {
                if (_pages.TryGetValue(id, out var p) && !p.Closed && p.Host is not null)
                {
                    targets.Add((p, p.Host));
                }
            }
            if (targets.Count == 0)
            {
                return (null, TrLang(lang, "err.verifyNotRunning"));
            }
            taskId = _taskId;
            _verifyBusy = true;
        }
        try
        {
            string dir;
            try
            {
                var root = Artifacts.VerificationRoot();
                Directory.CreateDirectory(root);
                dir = Path.Combine(root, "verification_" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6]);
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                return (null, TrLang(lang, "err.shotDir", ex.Message));
            }
            var report = new VerificationReport
            {
                TaskId = taskId,
                RunId = Path.GetFileName(dir),
                StartedAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
                TimeoutMs = (int)timeout.TotalMilliseconds,
                Status = "pass",
                Checks = checks,
                Pages = new List<VerificationPageResult>(targets.Count),
            };
            var pageResults = new VerificationPageResult[targets.Count];
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var tasks = new List<Task>(targets.Count);
            for (var i = 0; i < targets.Count; i++)
            {
                var index = i;
                var (page, host) = targets[i];
                tasks.Add(Task.Run(async () =>
                {
                    pageResults[index] = await VerifyPageAsync(page, host, index, checks, timeout, dir, linked.Token).ConfigureAwait(false);
                }, linked.Token));
            }
            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                report.Status = "fail";
                report.Error = "cancelled";
            }
            report.Pages.AddRange(pageResults.Where(p => p is not null));
            report.EndedAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
            if (report.Pages.Any(p => p.Status != "pass"))
            {
                report.Status = "fail";
            }
            report.Differences = Verification.BuildDifferences(checks, report.Pages);
            try
            {
                Verification.WriteReport(dir, report, lang);
            }
            catch (Exception ex)
            {
                report.ReportError = ex.Message;
            }
            lock (_mu)
            {
                if (_taskId == taskId && _status == "running")
                {
                    LastVerification = report;
                }
            }
            PushState();
            return (report, null);
        }
        finally
        {
            lock (_mu)
            {
                _verifyBusy = false;
            }
        }
    }

    private async Task<VerificationPageResult> VerifyPageAsync(
        PageRecord p, IPageHost host, int index, List<VerificationCheck> checks,
        TimeSpan timeout, string dir, CancellationToken ct)
    {
        var page = new VerificationPageResult { PageId = p.Id, Name = p.Name, Status = "fail" };
        string status;
        NavFailure? navError;
        string url;
        int hostStatus;
        lock (_mu)
        {
            status = p.Status;
            navError = p.NavError;
            url = p.Url;
            hostStatus = p.HttpStatus;
        }
        page.Url = url;
        void Fail(string reason)
        {
            page.Error = reason;
            page.Results = Verification.FailedResults(checks, reason);
        }
        if (navError is not null)
        {
            Fail(navError.Name);
        }
        else if (status == "error")
        {
            Fail("page navigation failed");
        }
        else
        {
            var script = Scripts.VerificationScript(checks);
            var deadline = DateTime.UtcNow + timeout;
            VerificationObservation? observation = null;
            string? evalErr = null;
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                bool closed, loading;
                string curStatus;
                NavFailure? curNavError;
                lock (_mu)
                {
                    closed = p.Closed;
                    loading = p.Status == "loading";
                    curStatus = p.Status;
                    curNavError = p.NavError;
                }
                if (closed)
                {
                    Fail("page closed");
                    break;
                }
                if (curNavError is not null)
                {
                    Fail(curNavError.Name);
                    break;
                }
                if (curStatus == "error")
                {
                    Fail("page navigation failed");
                    break;
                }
                if (loading)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), ct).ConfigureAwait(false);
                    continue;
                }
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }
                var evalBudget = remaining < TimeSpan.FromSeconds(2) ? remaining : TimeSpan.FromSeconds(2);
                try
                {
                    var raw = await host.EvalAsync(script, evalBudget).ConfigureAwait(false);
                    if (raw is { } element && element.ValueKind == JsonValueKind.Object)
                    {
                        var got = JsonSerializer.Deserialize<VerificationObservation>(element.GetRawText(), Json.Options);
                        if (got is not null)
                        {
                            if (got.HttpStatus <= 0 && hostStatus > 0)
                            {
                                got.HttpStatus = hostStatus;
                            }
                            if (got.ReadyState == "loading")
                            {
                                await Task.Delay(TimeSpan.FromMilliseconds(100), ct).ConfigureAwait(false);
                                continue;
                            }
                            observation = got;
                            page.Url = got.Href.Length > 0 ? got.Href : url;
                            page.Results = Verification.Evaluate(checks, got);
                            if (Verification.HasConsoleCheck(checks) && !got.DiagnosticsAvailable)
                            {
                                page.Error = "document-start diagnostics not enabled";
                                break;
                            }
                            if (Verification.ResultsPass(page.Results))
                            {
                                bool stable;
                                lock (_mu)
                                {
                                    stable = !p.Closed && p.Status != "loading" && p.Status != "error" && p.NavError is null;
                                }
                                if (stable)
                                {
                                    page.Status = "pass";
                                    break;
                                }
                            }
                        }
                        else
                        {
                            evalErr = "invalid verification response";
                        }
                    }
                    else
                    {
                        evalErr = "invalid verification response";
                    }
                }
                catch (Exception ex)
                {
                    evalErr = ex.Message;
                }
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            if (page.Error is null && page.Status != "pass")
            {
                if (observation is null)
                {
                    Fail(evalErr ?? $"timed out after {timeout.TotalSeconds:0.#}s");
                }
                else
                {
                    page.Error = $"timed out after {timeout.TotalSeconds:0.#}s";
                }
            }
        }
        if (ct.IsCancellationRequested)
        {
            page.ScreenshotError = "capture skipped: cancelled";
            return page;
        }
        try
        {
            var flight = JoinCaptureFlight(p);
            var (png, err) = await WaitCaptureAsync(flight, CaptureTimeout).ConfigureAwait(false);
            if (png is null || err is not null)
            {
                page.ScreenshotError = err?.Message ?? "capture failed";
            }
            else
            {
                var rel = Path.Combine("screenshots", "page-" + (index + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png");
                var full = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                await File.WriteAllBytesAsync(full, png, ct).ConfigureAwait(false);
                page.Screenshot = rel.Replace('\\', '/');
            }
        }
        catch (Exception ex)
        {
            page.ScreenshotError = ex.Message;
        }
        return page;
    }
}
