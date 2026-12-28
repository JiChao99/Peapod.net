using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;

namespace Peapod.Core;

/// <summary>页面事件、同步回放、导航跟随、截图与诊断（PeapodEngine 的第二部分）。</summary>
public sealed partial class PeapodEngine
{
    // ---------------------------------------------------------------- 页面事件（由平台宿主回调）

    /// <summary>DOM 就绪：页面可用。</summary>
    public void HandleDomReady(string pageId)
    {
        lock (_mu)
        {
            if (_pages.TryGetValue(pageId, out var p))
            {
                MarkReadyLocked(p);
            }
        }
        PushState();
    }

    /// <summary>
    /// 主页面开始导航（提交之前，对应 Go 版的 ContentLoading）：立即把跟随页带到映射后的地址，
    /// 这样主页面即使最终加载失败，跟随页也已经处在同一步。
    /// 重定向中间的跳转不跟随（等最终的 NavigationCompleted 带着落地 URL 再跟随），避免跟随页来回加载。
    /// </summary>
    public void HandleNavigationStarted(string pageId, string url, bool isRedirect = false)
    {
        if (isRedirect)
        {
            return;
        }
        List<(IPageHost Host, string Url)> targets = [];
        lock (_mu)
        {
            if (!_pages.TryGetValue(pageId, out var p) || p.Closed || !p.IsPrimary || p.Status == "closed")
            {
                return;
            }
            if (string.Equals(p.FollowedAt, url, StringComparison.Ordinal))
            {
                return;
            }
            p.FollowedAt = url;
            targets = FollowTargetsLocked(p, url);
        }
        foreach (var t in targets)
        {
            t.Host.LoadUrl(t.Url);
        }
        if (targets.Count > 0)
        {
            PushState();
        }
    }

    /// <summary>
    /// 一次导航结束。成功时先记“已提交”再记“成功”；主页面由此触发导航跟随（如果导航开始时
    /// 没有触发过，例如重定向落地 URL 与起始 URL 不同，或后端未发 NavigationStarting）。
    /// 失败时记录稳定的错误名，页面绝不会被误当成已就绪。
    /// HTTP 状态码与平台原生错误码均可能未知（AwAUI 契约以 null 表示未知）。
    /// </summary>
    public void HandleNavigationCompleted(string pageId, string url, bool success, string? description, int? httpStatus = null, int? platformErrorCode = null)
    {
        List<(IPageHost Host, string Url)> targets = [];
        IPageHost? reconcile = null;
        string nav = string.Empty;
        lock (_mu)
        {
            if (!_pages.TryGetValue(pageId, out var p) || p.Closed)
            {
                PushState();
                return;
            }
            if (!success)
            {
                p.HttpStatus = httpStatus ?? 0;
                var (code, name) = InferFailure(url, description, httpStatus ?? 0, platformErrorCode);
                MarkNavFailedLocked(p, url, code, name, description ?? string.Empty);
                p.FollowedAt = string.Empty;
                PushState();
                return;
            }
            MarkNavCommittedLocked(p, url);
            p.Url = url;
            p.HttpStatus = httpStatus ?? 0;
            p.NavWarning = _navPolicy.ForUrl(url);
            p.NavSignal.Writer.TryWrite(true);
            MarkNavSucceededLocked(p);

            if (p.IsPrimary)
            {
                RecordFlowNavigationLocked(url);
                // 导航开始时已经跟随过就不再重复；这里兑底重定向落地与未发 NavigationStarting 的后端。
                if (!string.Equals(p.FollowedAt, url, StringComparison.Ordinal))
                {
                    targets = FollowTargetsLocked(p, url);
                }
                p.FollowedAt = string.Empty;
            }
            else
            {
                // 本页导航了：任何预期由回放引起的导航已经落地，跟随可在主页面下一次移动时动作。
                p.NavPendingAt = default;
                if (NavFollow.SameFollowUrl(p.PendingNav, url))
                {
                    p.PendingNav = string.Empty;
                }
                else
                {
                    nav = ReconcileNavLocked(p, false);
                    reconcile = p.Host;
                }
            }
        }
        foreach (var t in targets)
        {
            t.Host.LoadUrl(t.Url);
        }
        if (nav.Length > 0 && reconcile is not null)
        {
            reconcile.LoadUrl(nav);
        }
        PushState();
    }

    /// <summary>一次导航失败（DNS/TLS/超时…）：记录错误名与描述。</summary>
    public void HandleNavigationFailed(string pageId, string url, string? description, int? platformErrorCode = null)
    {
        lock (_mu)
        {
            if (_pages.TryGetValue(pageId, out var p))
            {
                var (code, name) = InferFailure(url, description, 0, platformErrorCode);
                MarkNavFailedLocked(p, url, code, name, description ?? string.Empty);
            }
        }
        PushState();
    }

    /// <summary>
    /// 优先用 AwAUI 暴露的平台原生错误码（WebView2 WebErrorStatus / NSError.code / WebKit GError.code）
    /// 映射为稳定标签；老后端或错误码缺失时退回描述关键字与 HTTP 状态兜底。
    /// 原始描述保留在 Description。
    /// </summary>
    internal static (int Code, string Name) InferFailure(string url, string? description, int httpStatus, int? platformErrorCode = null)
    {
        if (platformErrorCode is { } nativeCode && nativeCode != 0)
        {
            return (nativeCode, NavErrors.NavErrorName(nativeCode));
        }
        var d = description ?? string.Empty;
        if (d.Contains("NAME_NOT_RESOLVED", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("name resolution", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("DNS", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("not known", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("Name or service not known", StringComparison.OrdinalIgnoreCase))
        {
            return (13, "NAME_NOT_RESOLVED");
        }
        if (d.Contains("timeout", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("timed out", StringComparison.OrdinalIgnoreCase))
        {
            return (7, "TIMEOUT");
        }
        if (d.Contains("SSL", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("TLS", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("certificate", StringComparison.OrdinalIgnoreCase))
        {
            return (5, "CERT_INVALID");
        }
        if (d.Contains("refused", StringComparison.OrdinalIgnoreCase))
        {
            return (12, "CANNOT_CONNECT");
        }
        if (d.Contains("redirect", StringComparison.OrdinalIgnoreCase))
        {
            return (15, "REDIRECT_FAILED");
        }
        if (httpStatus >= 400)
        {
            return (8, "HTTP_INVALID_SERVER_RESPONSE");
        }
        if (d.Length == 0)
        {
            return (0, "UNKNOWN");
        }
        return (300, "LOAD_FAILED");
    }

    // ---------------------------------------------------------------- 导航状态机（navstatus.go）

    private void MarkNavCommittedLocked(PageRecord p, string u)
    {
        // 提交意味着一次新的加载尝试，上一次尝试的失败不再阻塞本次结束。
        p.NavFailed = false;
        if (p.NavError is { } e && e.Url == u)
        {
            return;
        }
        p.NavError = null;
        if (p.Status != "paused")
        {
            p.Status = "loading";
        }
    }

    private void MarkNavFailedLocked(PageRecord p, string url, int code, string name, string description)
    {
        if (p.Closed)
        {
            return;
        }
        p.NavFailed = true;
        p.NavError = new NavFailure(url, code, name, description);
        if (p.Status != "paused")
        {
            p.Status = "error";
        }
    }

    private void MarkReadyLocked(PageRecord p)
    {
        if (!p.Closed && p.Status != "paused" && p.NavError is null)
        {
            p.Status = "ready";
        }
    }

    private void MarkNavSucceededLocked(PageRecord p)
    {
        if (p.Closed || p.NavFailed)
        {
            return;
        }
        p.NavError = null;
        MarkReadyLocked(p);
    }

    private static void ResetNavLocked(PageRecord p)
    {
        p.NavError = null;
        p.NavFailed = false;
        p.LastError = null;
        p.Status = "loading";
    }

    // ---------------------------------------------------------------- 捕获与入队

    /// <summary>
    /// 接受访客页面上报的可信操作并排队到其它已同步页面。只有主页面可以调用。
    /// </summary>
    public string? CaptureFromGuest(string callerPageId, string origin, string expectedOrigin, Operation? op)
    {
        lock (_mu)
        {
            if (_status != "running" || _primaryId.Length == 0)
            {
                return null;
            }
            if (!_pages.TryGetValue(_primaryId, out var primary) ||
                !string.Equals(callerPageId, primary.Id, StringComparison.Ordinal) ||
                !string.Equals(callerPageId, _primaryId, StringComparison.Ordinal))
            {
                return "forbidden";
            }
            if (expectedOrigin.Length > 0 &&
                !string.Equals(origin, expectedOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return "forbidden";
            }
            var err = Operation.Validate(op);
            if (err is not null)
            {
                return err;
            }
            RecordOpLocked(op!, "guest");
            foreach (var id in _order)
            {
                if (id == _primaryId)
                {
                    continue;
                }
                if (_pages.TryGetValue(id, out var p))
                {
                    EnqueueOpLocked(p, op!);
                }
            }
            return null;
        }
    }

    /// <summary>宿主侧注入的操作（MCP peapod_send_operation），镜像 Capture 但不校验访客来源。</summary>
    public string? HostCapture(Operation op)
    {
        lock (_mu)
        {
            if (_status != "running" || _primaryId.Length == 0)
            {
                return Tr("err.notRunning");
            }
            var err = Operation.Validate(op);
            if (err is not null)
            {
                return err;
            }
            RecordOpLocked(op, "host");
            foreach (var id in _order)
            {
                if (id == _primaryId)
                {
                    continue;
                }
                if (_pages.TryGetValue(id, out var p))
                {
                    EnqueueOpLocked(p, op);
                }
            }
            return null;
        }
    }

    /// <summary>给一页排队一个操作。调用方持锁，且已确认任务运行中、页面存活。</summary>
    internal void EnqueueOpLocked(PageRecord p, Operation op)
    {
        if (p.Closed || !p.SyncOn || p.Status == "paused")
        {
            return;
        }
        // 除滚动外的任何操作重放时都可能引发导航，导航跟随不能与它自己的 LoadURL 抢。
        if (op.Type != "scroll")
        {
            p.NavPendingAt = DateTime.UtcNow;
        }
        if (!p.Queue.Push(op))
        {
            // 队列满：丢弃而不是阻塞捕获路径。
        }
    }

    // ---------------------------------------------------------------- 回放工作协程

    internal async Task ReplayWorkerAsync(PageRecord p)
    {
        while (true)
        {
            Operation? op;
            try
            {
                op = await p.Queue.PopAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (op is null)
            {
                return;
            }
            try
            {
                if (op.Type == Operation.NavBarrier)
                {
                    await ApplyNavBarrierAsync(p).ConfigureAwait(false);
                    continue;
                }
                await ReplayOnceAsync(p, op).ConfigureAwait(false);
            }
            finally
            {
                p.Queue.Done();
            }
        }
    }

    /// <summary>先解析锚点再在目标页执行操作；失败会把该页暂停，直到用户重载。</summary>
    private async Task ReplayOnceAsync(PageRecord p, Operation op)
    {
        IPageHost? host;
        lock (_mu)
        {
            var paused = p.Status == "paused" || !p.SyncOn || p.Closed;
            host = p.Host;
            if (!paused && host is not null)
            {
                p.Replaying = true;
            }
            if (paused || host is null)
            {
                return;
            }
        }
        try
        {
            var anchorErr = await ResolveAnchorAsync(host, op.Anchor).ConfigureAwait(false);
            if (anchorErr is not null)
            {
                PausePage(p, op, anchorErr);
                return;
            }
            var opJson = JsonSerializer.Serialize(op, Json.Options);
            JsonElement? result;
            try
            {
                result = await host.EvalAsync(Scripts.ReplayScript(opJson), ReplayEvalTimeout).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                PausePage(p, op, ex.Message);
                return;
            }
            if (result is { } r && r.ValueKind == JsonValueKind.Object)
            {
                var completed = r.TryGetProperty("completed", out var c) && c.ValueKind == JsonValueKind.True;
                if (!completed)
                {
                    var code = r.TryGetProperty("errorCode", out var e) && e.ValueKind == JsonValueKind.String
                        ? e.GetString()
                        : null;
                    PausePage(p, op, string.IsNullOrEmpty(code) ? "replay did not complete" : code!);
                    return;
                }
            }
        }
        finally
        {
            FinishReplay(p, op);
        }
    }

    /// <summary>清掉在途标记，并调和该页忙于回放时被跳过的跟随目的地。</summary>
    private void FinishReplay(PageRecord p, Operation op)
    {
        IPageHost? host;
        string nav;
        lock (_mu)
        {
            p.Replaying = false;
            nav = ReconcileNavLocked(p, op.Type != "scroll");
            host = p.Host;
        }
        if (nav.Length > 0 && host is not null)
        {
            host.LoadUrl(nav);
        }
    }

    /// <summary>
    /// 判断被推迟的跟随目的地现在能否加载。调用方持锁；重查资格、队列/回放状态与宽限期，
    /// 保证暂停、关闭同步或仍在忙碌的跟随页绝不会被自动导航。
    /// </summary>
    internal string ReconcileNavLocked(PageRecord p, bool navigating)
    {
        if (p.Closed || !p.SyncOn || p.Status == "paused" || p.Replaying || p.Queue.Count > 0 || p.Queue.InFlight > 0)
        {
            return string.Empty;
        }
        if (p.PendingNav.Length == 0 || NavFollow.SameFollowUrl(p.PendingNav, p.Url))
        {
            return string.Empty;
        }
        if (navigating && DateTime.UtcNow - p.NavPendingAt < NavFollowGrace)
        {
            return string.Empty;
        }
        var nav = p.PendingNav;
        p.PendingNav = string.Empty;
        p.NavPendingAt = default;
        return nav;
    }

    /// <summary>导航屏障：先加载被推迟的跟随目的地并等它提交，屏障后的动作才在新文档上重放。</summary>
    private async Task ApplyNavBarrierAsync(PageRecord p)
    {
        var deadline = DateTime.UtcNow + NavBarrierTimeout;
        while (true)
        {
            IPageHost? host;
            string target;
            bool reached;
            lock (_mu)
            {
                if (p.Closed || !p.SyncOn || p.Status == "paused")
                {
                    return;
                }
                target = p.PendingNav;
                if (target.Length == 0)
                {
                    return;
                }
                if (!p.Replaying && DateTime.UtcNow - p.NavPendingAt >= NavFollowGrace)
                {
                    p.PendingNav = string.Empty;
                    p.NavPendingAt = default;
                    host = p.Host;
                    reached = NavFollow.SameFollowUrl(target, p.Url);
                }
                else
                {
                    host = null;
                    reached = false;
                }
            }
            if (host is not null)
            {
                if (reached)
                {
                    return;
                }
                host.LoadUrl(target);
                await WaitNavCommitAsync(p, target, deadline).ConfigureAwait(false);
                return;
            }
            if (!await WaitNavSignalAsync(p, deadline).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    private async Task WaitNavCommitAsync(PageRecord p, string target, DateTime deadline)
    {
        while (true)
        {
            lock (_mu)
            {
                if (p.Closed || p.Status == "paused" || NavFollow.SameFollowUrl(p.Url, target))
                {
                    return;
                }
            }
            if (!await WaitNavSignalAsync(p, deadline).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    private async Task<bool> WaitNavSignalAsync(PageRecord p, DateTime deadline)
    {
        if (DateTime.UtcNow > deadline)
        {
            return false;
        }
        // 短超时等待信号；取消等待不会吞掉后续信号，也避免旧实现每次轮询泄漏一个挂起的 ReadAsync。
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        try
        {
            if (await p.NavSignal.Reader.WaitToReadAsync(timeout.Token).ConfigureAwait(false))
            {
                p.NavSignal.Reader.TryRead(out _);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ChannelClosedException)
        {
            return false;
        }
        return DateTime.UtcNow <= deadline;
    }

    /// <summary>等待选择器恰好匹配一个元素（10s 预算）；宿主侧每 100ms 轮询一次。</summary>
    private static async Task<string?> ResolveAnchorAsync(IPageHost host, Anchor anchor)
    {
        var anchorJson = JsonSerializer.Serialize(anchor, Json.Options);
        var script = Scripts.ResolveScript(anchorJson);
        var deadline = DateTime.UtcNow + ResolveTimeout;
        while (true)
        {
            JsonElement? result;
            try
            {
                result = await host.EvalAsync(script, ResolveTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return "ANCHOR_TIMEOUT: eval timed out";
            }
            catch (Exception ex)
            {
                return "ANCHOR_TIMEOUT: " + ex.Message;
            }
            if (result is { } r && r.ValueKind == JsonValueKind.Object)
            {
                if (r.TryGetProperty("found", out var f) && f.ValueKind == JsonValueKind.True)
                {
                    return null;
                }
                var code = r.TryGetProperty("errorCode", out var e) && e.ValueKind == JsonValueKind.String
                    ? e.GetString()
                    : "NOT_FOUND";
                if (code != "PENDING")
                {
                    return code;
                }
            }
            else
            {
                return "INVALID_LOCATOR";
            }
            if (DateTime.UtcNow >= deadline)
            {
                return "NOT_FOUND";
            }
            await Task.Delay(100).ConfigureAwait(false);
        }
    }

    /// <summary>把目标页标记为暂停并记录失败原因。</summary>
    private void PausePage(PageRecord p, Operation op, string cause)
    {
        lock (_mu)
        {
            if (p.Closed)
            {
                return;
            }
            var wasPaused = p.Status == "paused";
            p.Status = "paused";
            p.LastError = new SyncError(p.Id, op.Type, Operation.ErrorCode(cause), cause);
            if (!wasPaused && _replay is { Active: true } rp && rp.TaskId == _taskId)
            {
                rp.Failed++;
            }
        }
        PushState();
    }

    // ---------------------------------------------------------------- 导航跟随（follow.go）

    /// <summary>
    /// 主页面提交到 raw 后，决定哪些跟随页加载映射后的 URL。
    /// 关闭同步、暂停、已关闭或已在目标地址的跟随页被跳过；正忙于回放（或即将自己导航）的
    /// 记进 pendingNav，等回放安全后再调和。调用方持锁。
    /// </summary>
    internal List<(IPageHost Host, string Url)> FollowTargetsLocked(PageRecord primary, string raw)
    {
        var targets = new List<(IPageHost, string)>();
        if (_status != "running" || primary is null || !primary.IsPrimary || primary.Closed)
        {
            return targets;
        }
        foreach (var id in _order)
        {
            if (id == primary.Id)
            {
                continue;
            }
            if (!_pages.TryGetValue(id, out var f) || f.Closed || !f.SyncOn || f.Status == "paused")
            {
                continue;
            }
            var target = NavFollow.MapNavigation(primary.Base, f.Base, raw);
            if (target.Length == 0)
            {
                // 主页面离开了变体空间：早先保存的目的地不再代表它的最新导航，丢弃。
                f.PendingNav = string.Empty;
                continue;
            }
            if (f.Queue.Count > 0 || f.Queue.InFlight > 0 || f.Replaying || DateTime.UtcNow - f.NavPendingAt < NavFollowGrace)
            {
                f.PendingNav = target;
                f.Queue.Push(new Operation { Type = Operation.NavBarrier });
                continue;
            }
            if (NavFollow.SameFollowUrl(target, f.Url))
            {
                f.PendingNav = string.Empty;
                continue;
            }
            f.PendingNav = string.Empty;
            if (f.Host is not null)
            {
                targets.Add((f.Host, target));
            }
        }
        return targets;
    }
}
