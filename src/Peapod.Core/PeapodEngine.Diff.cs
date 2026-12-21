using System.Text.Json;

namespace Peapod.Core;

public sealed partial class PeapodEngine
{
    /// <summary>抓取所有运行中页面的标题、正文与截图，并与主页面比较生成差异结果。</summary>
    public async Task<(PageDiffResult? Result, Dictionary<string, byte[]> Shots, string? Error)> RefreshPageDiffAsync(
        CancellationToken ct = default)
    {
        List<(PageRecord Page, IPageHost Host)> targets = [];
        lock (_mu)
        {
            if (_status != "running")
            {
                return (null, [], Tr("err.notRunning"));
            }
            foreach (var id in _order)
            {
                if (_pages.TryGetValue(id, out var p) && !p.Closed && p.Host is not null)
                {
                    targets.Add((p, p.Host));
                }
            }
        }
        if (targets.Count == 0)
        {
            return (null, [], Tr("err.noPages"));
        }
        var snaps = new PageDiffSnapshot[targets.Count];
        var shots = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var gate = new object();
        var tasks = new List<Task>(targets.Count);
        for (var i = 0; i < targets.Count; i++)
        {
            var index = i;
            var (page, host) = targets[i];
            tasks.Add(Task.Run(async () =>
            {
                var snap = new PageDiffSnapshot
                {
                    Id = page.Id,
                    Name = page.Name,
                    Url = page.Url,
                    Status = page.Status,
                };
                lock (_mu)
                {
                    if (page.NavError is not null)
                    {
                        snap.Error = page.NavError.Name;
                    }
                }
                try
                {
                    var raw = await host.EvalAsync(Scripts.PageDiffScript(), TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                    if (raw is { } el && el.ValueKind == JsonValueKind.Object)
                    {
                        var title = el.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
                        var url = el.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
                        var text = el.TryGetProperty("text", out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "";
                        snap.Title = title;
                        snap.Url = url.Length > 0 ? url : page.Url;
                        snap.Text = text;
                    }
                    else
                    {
                        snap.Error ??= "invalid page snapshot";
                    }
                }
                catch (Exception ex)
                {
                    snap.Error ??= ex.Message;
                }
                try
                {
                    var flight = JoinCaptureFlight(page);
                    var (png, err) = await WaitCaptureAsync(flight, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                    if (png is not null && err is null)
                    {
                        lock (gate)
                        {
                            shots[page.Id] = png;
                        }
                    }
                    else
                    {
                        snap.ShotError = err?.Message ?? "capture failed";
                    }
                }
                catch (Exception ex)
                {
                    snap.ShotError = ex.Message;
                }
                snaps[index] = snap;
            }, ct));
        }
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return (null, shots, "cancelled");
        }
        var result = PageDiff.Compute(snaps);
        return (result, shots, null);
    }
}
