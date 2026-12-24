using System.Globalization;
using System.Text.Json;

namespace Peapod.Core;

/// <summary>截图、录制、回放与诊断（PeapodEngine 的第三部分）。</summary>
public sealed partial class PeapodEngine
{
    // ---------------------------------------------------------------- 截图

    private Task<(byte[]? Png, Exception? Err)> JoinCaptureFlight(PageRecord p)
    {
        lock (_mu)
        {
            if (p.Capture is { } existing)
            {
                return existing.Result.Task;
            }
            var flight = new CaptureFlight();
            p.Capture = flight;
            _ = Task.Run(async () =>
            {
                byte[]? png = null;
                Exception? err = null;
                try
                {
                    png = CaptureFn is null ? null : await CaptureFn(p).ConfigureAwait(false);
                    if (png is null)
                    {
                        err = new InvalidOperationException(
                            "screenshot is not supported on this platform: the webview exposes no snapshot capture");
                    }
                }
                catch (Exception ex)
                {
                    err = ex;
                }
                lock (_mu)
                {
                    if (ReferenceEquals(p.Capture, flight))
                    {
                        p.Capture = null;
                    }
                }
                flight.Result.TrySetResult((png, err));
            });
            return flight.Result.Task;
        }
    }

    /// <summary>等待一次截图，超时抛 <see cref="CaptureTimeoutException"/>（页面没有在渲染）。</summary>
    private static async Task<(byte[]? Png, Exception? Err)> WaitCaptureAsync(
        Task<(byte[]? Png, Exception? Err)> flight, TimeSpan timeout)
    {
        var done = await Task.WhenAny(flight, Task.Delay(timeout)).ConfigureAwait(false);
        if (!ReferenceEquals(done, flight))
        {
            return (null, new CaptureTimeoutException(timeout));
        }
        return await flight.ConfigureAwait(false);
    }

    /// <summary>抓取一页（默认主页面）为 PNG，带超时；并发抓取合并到同一个 flight。</summary>
    public async Task<(string Name, byte[]? Png, string? Error)> CapturePNGAsync(string pageId, TimeSpan timeout)
    {
        IPageHost? _;
        PageRecord? page;
        string name;
        lock (_mu)
        {
            if (pageId.Length == 0)
            {
                pageId = _primaryId;
            }
            page = _pages.GetValueOrDefault(pageId);
            if (page is null || page.Closed)
            {
                return (string.Empty, null, "unknown page \"" + pageId + "\"");
            }
            name = page.Name;
            _ = page.Host;
        }
        var flight = JoinCaptureFlight(page!);
        var (png, err) = await WaitCaptureAsync(flight, timeout).ConfigureAwait(false);
        return (name, png, err?.Message);
    }

    /// <summary>一次批量截图的全部页面；任务已停则返回空。</summary>
    private List<(string Name, string Id)> BatchShotsLocked(string taskId)
    {
        var shots = new List<(string, string)>();
        if (_taskId != taskId || _status != "running")
        {
            return shots;
        }
        foreach (var id in _order)
        {
            if (_pages.TryGetValue(id, out var p) && !p.Closed)
            {
                shots.Add((p.Name, id));
            }
        }
        return shots;
    }

    /// <summary>
    /// 一键把每个运行中的页面存成 PNG，命名为 {前缀}_{页面名}.png，落在
    /// 用户 图片/Peapod/screenshots 下的每批次目录里。舞台让每个页面都保持布局
    /// （叠在当前页之下），因此无需前置即可渲染。
    /// </summary>
    public void ScreenshotAll()
    {
        List<(string Name, string Id)> shots;
        string baseName;
        string taskId;
        lock (_mu)
        {
            if (_status != "running")
            {
                _notice = Tr("err.notRunning");
                PushState();
                return;
            }
            shots = BatchShotsLocked(_taskId);
            baseName = ShotName.Trim();
            taskId = _taskId;
        }
        if (shots.Count == 0)
        {
            SetNotice(Tr("err.noPages"));
            return;
        }
        if (baseName.Length == 0)
        {
            baseName = "screenshot";
        }
        var lang = CurrentLang;
        _ = Task.Run(async () =>
        {
            string dir;
            try
            {
                dir = Artifacts.ScreenshotDir(baseName);
            }
            catch (Exception ex)
            {
                SetNotice(TrLang(lang, "err.shotDir", ex.Message));
                return;
            }
            var used = new HashSet<string>(StringComparer.Ordinal);
            var saved = 0;
            var failed = 0;
            foreach (var (name, id) in shots)
            {
                PageRecord? page;
                lock (_mu)
                {
                    page = _pages.GetValueOrDefault(id);
                    if (_taskId != taskId || _status != "running" || page is null || page.Closed)
                    {
                        page = null;
                    }
                }
                if (page is null)
                {
                    failed++;
                    continue;
                }
                var (png, err) = await WaitCaptureAsync(JoinCaptureFlight(page), CaptureTimeout).ConfigureAwait(false);
                if (png is null || err is not null)
                {
                    failed++;
                    continue;
                }
                var stem = Artifacts.SanitizeFileName(name);
                var fname = stem + ".png";
                for (var i = 2; used.Contains(fname); i++)
                {
                    fname = stem + "_" + i.ToString(CultureInfo.InvariantCulture) + ".png";
                }
                used.Add(fname);
                try
                {
                    await File.WriteAllBytesAsync(Path.Combine(dir, fname), png).ConfigureAwait(false);
                    saved++;
                }
                catch (IOException)
                {
                    failed++;
                }
            }
            if (failed > 0)
            {
                SetNotice(TrLang(lang, "notice.shotPartial", saved, failed, dir));
                return;
            }
            SetNotice(TrLang(lang, "notice.shotDone", saved, dir));
        });
    }

    // ---------------------------------------------------------------- 录制

    private void StartRecording(string taskId, StartRequest req, string lang)
    {
        string dir;
        try
        {
            dir = Artifacts.BatchDir(Artifacts.RecordingRoot(), "recording");
        }
        catch (Exception ex)
        {
            SetNotice(TrLang(lang, "err.recordDir", ex.Message));
            return;
        }
        Recorder rec;
        try
        {
            rec = new Recorder(this, taskId, dir, lang,
                captureFn: p => CaptureFn is null
                    ? Task.FromResult<byte[]?>(null)
                    : CaptureFn(p),
                settled: () => RecorderSettled(taskId),
                notice: msg => SetNotice(msg));
        }
        catch (Exception ex)
        {
            SetNotice(TrLang(lang, "err.recordDir", ex.Message));
            return;
        }
        lock (_mu)
        {
            if (_taskId != taskId || (_status != "running" && _status != "starting"))
            {
                // 任务在建目录期间已经停了：让记录器收尾并释放文件/CTS 资源。
                rec.Stop();
                _ = rec.RunAsync();
                return;
            }
            _rec = rec;
        }
        _ = rec.RunAsync();
    }

    /// <summary>每页都已加载、且所有同步页的回放队列都已排空——正是步骤截图应展示的状态。</summary>
    private bool RecorderSettled(string taskId)
    {
        lock (_mu)
        {
            if (_taskId != taskId || _status != "running")
            {
                return false;
            }
            foreach (var id in _order)
            {
                if (!_pages.TryGetValue(id, out var p) || p.Closed)
                {
                    continue;
                }
                if (p.Status == "loading")
                {
                    return false;
                }
                if (p.SyncOn && (p.Queue.Count > 0 || p.Queue.InFlight > 0 || p.Replaying))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>把一次派发的操作追加到当前录制。调用方持锁。</summary>
    private void RecordOpLocked(Operation op, string source)
    {
        var r = _rec;
        if (r is not null)
        {
            r.Seq++;
            r.RecordOp(this, op, source);
        }
        RecordFlowOpLocked(op, source, r?.Seq ?? 0, r?.Dir ?? string.Empty);
    }

    /// <summary>摘下记录器并让其协程收尾。调用方持锁。</summary>
    private void StopRecordingLocked()
    {
        var r = _rec;
        if (r is null)
        {
            return;
        }
        _rec = null;
        r.Stop();
    }

    // ---------------------------------------------------------------- 回放

    /// <summary>
    /// 读取并校验脚本，然后把每一步回放到任务的每一页（含主页面），让整个任务重演该流程。
    /// 立即返回步数；进度与最终结果见 peapod_status.replay。停止任务会取消回放。
    /// </summary>
    public (int Steps, string? Error) StartReplay(string path, TimeSpan delay)
    {
        List<Operation> ops;
        try
        {
            ops = Replay.LoadScript(path);
        }
        catch (Exception ex)
        {
            return (0, ex.Message);
        }
        ReplayRun rp;
        lock (_mu)
        {
            if (_status != "running")
            {
                return (0, Tr("err.replayNotRunning"));
            }
            if (_replay is { Active: true })
            {
                return (0, "a replay is already running");
            }
            rp = new ReplayRun { TaskId = _taskId, Total = ops.Count, Active = true };
            _replay = rp;
        }
        _ = Task.Run(() => RunReplayAsync(rp, ops, delay));
        PushState();
        return (ops.Count, null);
    }

    private async Task RunReplayAsync(ReplayRun rp, List<Operation> ops, TimeSpan delay)
    {
        for (var i = 0; i < ops.Count; i++)
        {
            if (rp.Quit.IsCancellationRequested)
            {
                FinishReplayRun(rp, "cancelled");
                return;
            }
            List<PageRecord> pages;
            lock (_mu)
            {
                if (_taskId != rp.TaskId || _status != "running")
                {
                    FinishReplayRun(rp, "task stopped");
                    return;
                }
                pages = _order.Select(id => _pages[id]).Where(p => p is not null).ToList();
            }
            var skipped = 0;
            foreach (var p in pages)
            {
                if (!await EnqueueReplayOpAsync(p, ops[i], rp.Quit.Token).ConfigureAwait(false))
                {
                    skipped++;
                }
                if (rp.Quit.IsCancellationRequested)
                {
                    FinishReplayRun(rp, "cancelled");
                    return;
                }
            }
            lock (_mu)
            {
                rp.Done = i + 1;
                rp.Skipped += skipped;
                RecordOpLocked(ops[i], "replay");
            }
            PushState();
            if (i < ops.Count - 1 && delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(delay, rp.Quit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    FinishReplayRun(rp, "cancelled");
                    return;
                }
            }
        }
        var waitErr = await WaitReplayQueuesAsync(rp).ConfigureAwait(false);
        FinishReplayRun(rp, waitErr);
    }

    /// <summary>
    /// 等所有合格页面把已入队的回放操作执行完（或暂停），完成后再把 active 置为 false，
    /// 这样 done/failed 计数稳定；等待预算 15s，取消或任务停止时提前返回原因。
    /// </summary>
    internal async Task<string> WaitReplayQueuesAsync(ReplayRun rp)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (true)
        {
            if (rp.Quit.IsCancellationRequested)
            {
                return "cancelled";
            }
            var busy = false;
            lock (_mu)
            {
                if (_taskId != rp.TaskId || _status != "running")
                {
                    return "task stopped";
                }
                foreach (var id in _order)
                {
                    if (!_pages.TryGetValue(id, out var p) || p.Closed || !p.SyncOn || p.Status == "paused")
                    {
                        continue;
                    }
                    if (p.Replaying || p.Queue.Count > 0 || p.Queue.InFlight > 0)
                    {
                        busy = true;
                        break;
                    }
                }
            }
            if (!busy || DateTime.UtcNow >= deadline)
            {
                return string.Empty;
            }
            try
            {
                await Task.Delay(50, rp.Quit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }
        }
    }

    /// <summary>
    /// 无损地排队一个回放操作：队列满时重试（工作协程会排空）而不是像捕获路径那样丢弃。
    /// 返回 false 表示该页不合格（已关闭、同步关闭或已暂停）或回放被取消。
    /// </summary>
    private async Task<bool> EnqueueReplayOpAsync(PageRecord p, Operation op, CancellationToken quit)
    {
        while (true)
        {
            lock (_mu)
            {
                if (p.Closed || !p.SyncOn || p.Status == "paused")
                {
                    return false;
                }
                if (op.Type != "scroll")
                {
                    p.NavPendingAt = DateTime.UtcNow;
                }
                if (p.Queue.Push(op))
                {
                    return true;
                }
            }
            try
            {
                await Task.Delay(20, quit).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
    }

    private void FinishReplayRun(ReplayRun rp, string errMsg)
    {
        lock (_mu)
        {
            rp.Active = false;
            rp.Err = errMsg;
            if (errMsg.Length == 0 && rp.Failed > 0)
            {
                var lang = _langPublished.Length > 0 ? _langPublished : _lang;
                _notice = I18n.Tr(lang, rp.Failed == 1 ? "notice.replayFailedOne" : "notice.replayFailedMany", rp.Failed);
            }
        }
        rp.Quit.Dispose();
        PushState();
    }

    // ---------------------------------------------------------------- 诊断

    /// <summary>
    /// 读取一页的验收诊断：宿主侧 status/navError，加上（有界的）URL/title/readyState、
    /// 主文档 HTTP 状态、正文文本与 console/network/error 环形缓冲。收集器按需安装。
    /// 页面内容不可信。失败页上页内读取可能不可用（evalError），宿主侧状态仍会返回。
    /// </summary>
    public async Task<Dictionary<string, object?>> PageDiagnosticsAsync(string pageId)
    {
        IPageHost? host;
        int hostStatus = 0;
        var outMap = new Dictionary<string, object?>(StringComparer.Ordinal);
        lock (_mu)
        {
            if (pageId.Length == 0)
            {
                pageId = _primaryId;
            }
            var p = _pages.GetValueOrDefault(pageId);
            if (p is null || p.Closed)
            {
                throw new KeyNotFoundException("unknown page \"" + pageId + "\"");
            }
            host = p.Host;
            hostStatus = p.HttpStatus;
            outMap["pageId"] = p.Id;
            outMap["name"] = p.Name;
            outMap["url"] = p.Url;
            outMap["status"] = p.Status;
            if (p.NavError is not null)
            {
                outMap["navError"] = p.NavError;
            }
            if (p.InjectedEvents.Count > 0)
            {
                outMap["injectedEvents"] = p.InjectedEvents.ToArray();
            }
        }
        if (host is null)
        {
            throw new KeyNotFoundException("unknown page \"" + pageId + "\"");
        }
        try
        {
            var res = await host.EvalAsync(Scripts.DiagOnDemand(), TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            outMap["eval"] = PatchHttpStatus(res, hostStatus);
        }
        catch (Exception ex)
        {
            // 页内读取不可用（例如没有桥的错误页），宿主侧状态仍有用。
            outMap["evalError"] = ex.Message;
        }
        return outMap;
    }

    /// <summary>
    /// 页内 <c>performance.navigation.responseStatus</c> 在 WebKitGTK 下不可用（恒为 0），
    /// 此时用宿主侧 <see cref="PageRecord.HttpStatus"/>（来自导航完成事件的 HTTP 状态码）兜底。
    /// </summary>
    internal static JsonElement? PatchHttpStatus(JsonElement? eval, int hostStatus)
    {
        if (hostStatus <= 0 || eval is not { } element || element.ValueKind != JsonValueKind.Object)
        {
            return eval;
        }
        var map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(element.GetRawText());
        if (map is null)
        {
            return eval;
        }
        var pageStatus = map.TryGetValue("httpStatus", out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32()
            : 0;
        if (pageStatus > 0)
        {
            return eval;
        }
        map["httpStatus"] = JsonSerializer.SerializeToElement(hostStatus);
        map["httpStatusSource"] = JsonSerializer.SerializeToElement("host");
        return JsonSerializer.SerializeToElement(map);
    }
}
