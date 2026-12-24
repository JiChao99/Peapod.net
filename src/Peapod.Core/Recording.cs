using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Peapod.Core;

/// <summary>script.jsonl 的一行：一次已派发操作 + 证据上下文。peapod_replay 读回 operation 字段。</summary>
public sealed record ScriptLine(
    [property: JsonPropertyName("seq")] int Seq,
    [property: JsonPropertyName("at")] string At,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("operation")] Operation Operation);

/// <summary>正在等待步骤截图的一次派发。</summary>
public sealed record RecStep(int Seq, DateTime At, string Source, string Url, Operation Op);

/// <summary>页面弹窗事件（DOM 弹窗/浮动提示或原生 alert/confirm/prompt）。</summary>
public sealed class DialogEvent
{
    public int Seq { get; set; }
    public DateTime At { get; set; }
    public string PageId { get; set; } = string.Empty;
    public string PageName { get; set; } = string.Empty;
    public string PageUrl { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Selector { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class DialogLine
{
    public int Seq { get; set; }
    public string At { get; set; } = string.Empty;
    public string PageId { get; set; } = string.Empty;
    public string PageName { get; set; } = string.Empty;
    public string PageUrl { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Selector { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public bool Native { get; set; }
    public string Shot { get; set; } = string.Empty;
    public string ShotError { get; set; } = string.Empty;
    public string ShotSkipped { get; set; } = string.Empty;
}

/// <summary>
/// 把一个任务的证据链写进会话目录：
///
///   session.json   — 启动时的任务设置（页面、UA、模式）
///   script.jsonl   — 每次派发的操作，可回放
///   steps/NNNN/    — 第 NNNN 步稳定后每页一张 PNG
///   summary.json   — 结束时的计数与错误
///
/// 单一协程拥有全部文件写入与截图，步骤不会交错。截图进行中堆积的操作会被合并：
/// 每条仍写 JSONL 行，但只有该批最新一步会被截图。
/// 对应 Go 版 record.go。
/// </summary>
public sealed class Recorder
{
    public const int RecordQueueSize = 1024;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan BurstTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan RenderSettle = TimeSpan.FromMilliseconds(300);

    private readonly Func<PageRecord, Task<byte[]?>> _captureFn;
    private readonly Func<bool> _settled;
    private readonly Action<string> _notice;
    private readonly CancellationTokenSource _quit = new();
    private readonly Channel<RecStep> _steps = Channel.CreateBounded<RecStep>(
        new BoundedChannelOptions(RecordQueueSize) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly Channel<DialogEvent> _dialogs = Channel.CreateBounded<DialogEvent>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropWrite });
    private StreamWriter? _script;
    private StreamWriter? _dialogScript;
    private readonly object _statGate = new();
    private volatile bool _stopping;

    public Recorder(
        PeapodEngine app,
        string taskId,
        string dir,
        string lang,
        Func<PageRecord, Task<byte[]?>> captureFn,
        Func<bool> settled,
        Action<string> notice)
    {
        App = app;
        TaskId = taskId;
        Dir = dir;
        Lang = lang;
        _captureFn = captureFn;
        _settled = settled;
        _notice = notice;
        var path = Path.Combine(dir, "script.jsonl");
        _script = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
        try
        {
            var dialogPath = Path.Combine(dir, "dialogs.jsonl");
            _dialogScript = new StreamWriter(new FileStream(dialogPath, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
        }
        catch (IOException)
        {
            _dialogScript = null;
        }
        SessionError = WriteSessionJson(dir, taskId, app.BuildRecordingSession());
    }

    public PeapodEngine App { get; }
    public string TaskId { get; }
    public string Dir { get; }
    public string Lang { get; }

    /// <summary>派发计数，由引擎在持锁时递增（与 Go 的 r.seq 一致）。</summary>
    public int Seq;

    public long Dropped;
    public long DialogDropped;
    public int DialogSeq;
    public string? SessionError;

    private int _written;
    private int _superseded;
    private int _captured;
    private int _saved;
    private int _failed;
    private int _dialogSeen;
    private int _dialogSaved;
    private int _dialogFailed;
    private int _dialogNative;
    private string? _writeError;
    private string? _dialogError;

    public int Written { get { lock (_statGate) { return _written; } } }
    public string? WriteError { get { lock (_statGate) { return _writeError; } } }

    /// <summary>记录一次已派发操作。发送永不阻塞：队列满时丢弃并计数。</summary>
    public void RecordOp(PeapodEngine app, Operation op, string source)
    {
        var url = app.PrimaryUrl;
        var step = new RecStep(Seq, DateTime.UtcNow, source, url, op);
        if (!_steps.Writer.TryWrite(step))
        {
            Interlocked.Increment(ref Dropped);
        }
    }

    /// <summary>记录一次页面弹窗事件（调用方持引擎锁）；永不阻塞。</summary>
    public void RecordDialog(PageRecord page, string kind, string role, string text, string selector, string value)
    {
        var seq = ++DialogSeq;
        var ev = new DialogEvent
        {
            Seq = seq,
            At = DateTime.UtcNow,
            PageId = page.Id,
            PageName = page.Name,
            PageUrl = page.Url,
            Kind = kind,
            Role = role,
            Text = text,
            Selector = selector,
            Value = value,
        };
        if (!_dialogs.Writer.TryWrite(ev))
        {
            Interlocked.Increment(ref DialogDropped);
        }
    }

    /// <summary>分离记录器并让其协程收尾。</summary>
    public void Stop()
    {
        _stopping = true;
        _steps.Writer.TryComplete();
        _dialogs.Writer.TryComplete();
        _quit.Cancel();
    }

    public Task RunAsync() => Task.Run(async () =>
    {
        try
        {
            var steps = RunCoreAsync();
            var dialogs = RunDialogsAsync();
            await Task.WhenAll(steps, dialogs).ConfigureAwait(false);
            Finish();
        }
        finally
        {
            _quit.Dispose();
        }
    });

    private async Task RunCoreAsync()
    {
        try
        {
            await foreach (var step in _steps.Reader.ReadAllAsync(_quit.Token).ConfigureAwait(false))
            {
                if (!await WriteLineAsync(step).ConfigureAwait(false))
                {
                    return;
                }
                if (!await CaptureBurstAsync(step).ConfigureAwait(false))
                {
                    await DrainRemainingAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 停止任务：把已派发但尚未写盘的步骤补写进 script.jsonl，避免无提示丢失操作。
            await DrainRemainingAsync().ConfigureAwait(false);
        }
    }

    private async Task DrainRemainingAsync()
    {
        while (_steps.Reader.TryRead(out var queued))
        {
            if (!await WriteLineAsync(queued).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    private async Task RunDialogsAsync()
    {
        try
        {
            await foreach (var dialog in _dialogs.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await CaptureDialogAsync(dialog).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task CaptureDialogAsync(DialogEvent d)
    {
        Interlocked.Increment(ref _dialogSeen);
        var line = new DialogLine
        {
            Seq = d.Seq,
            At = d.At.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            PageId = d.PageId,
            PageName = d.PageName,
            PageUrl = d.PageUrl,
            Kind = d.Kind,
            Role = d.Role,
            Text = d.Text,
            Selector = d.Selector,
            Value = d.Value,
        };
        if (d.Kind is "alert" or "confirm" or "prompt" or "beforeunload")
        {
            line.Native = true;
            line.ShotSkipped = "native dialog is not part of the page bitmap";
            Interlocked.Increment(ref _dialogNative);
        }
        else if (_stopping)
        {
            line.ShotSkipped = "recording stopped before the popup could be captured";
        }
        else
        {
            try
            {
                var (png, err) = await App.CaptureDialogAsync(TaskId, d.PageId, TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                if (png is not null && err is null)
                {
                    var dir = Path.Combine(Dir, "dialogs");
                    Directory.CreateDirectory(dir);
                    var stem = Artifacts.SanitizeFileName(d.PageName);
                    if (stem.Length == 0)
                    {
                        stem = d.PageId;
                    }
                    var name = d.Seq.ToString("D4", CultureInfo.InvariantCulture) + "-" + stem + ".png";
                    await File.WriteAllBytesAsync(Path.Combine(dir, name), png).ConfigureAwait(false);
                    line.Shot = "dialogs/" + name;
                    Interlocked.Increment(ref _dialogSaved);
                }
                else
                {
                    line.ShotError = err ?? "capture failed";
                    if (_stopping)
                    {
                        line.ShotError = string.Empty;
                        line.ShotSkipped = "recording stopped before the popup could be captured";
                    }
                    else
                    {
                        Interlocked.Increment(ref _dialogFailed);
                    }
                }
            }
            catch (Exception ex)
            {
                line.ShotError = ex.Message;
                Interlocked.Increment(ref _dialogFailed);
            }
        }
        var text = JsonSerializer.Serialize(line, Json.Compact) + "\n";
        try
        {
            lock (_statGate)
            {
                if (_dialogScript is null)
                {
                    return;
                }
                _dialogScript.Write(text);
                _dialogScript.Flush();
            }
        }
        catch (IOException ex)
        {
            lock (_statGate)
            {
                _dialogError = ex.Message;
            }
        }
    }

    private async Task<bool> WriteLineAsync(RecStep step)
    {
        var line = new ScriptLine(
            step.Seq,
            step.At.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            step.Source,
            step.Url,
            step.Op);
        var text = JsonSerializer.Serialize(line, Json.Compact) + "\n";
        try
        {
            lock (_statGate)
            {
                if (_script is null)
                {
                    return false;
                }
                _script.Write(text);
                _script.Flush();
                _written++;
            }
            return true;
        }
        catch (IOException ex)
        {
            lock (_statGate)
            {
                _writeError = ex.Message;
            }
            return false;
        }
    }

    /// <summary>等任务稳定后为该批最新一步截图；等待期间到达的步骤会写行并接管截图标签。</summary>
    private async Task<bool> CaptureBurstAsync(RecStep step)
    {
        var latest = step;
        var deadline = DateTime.UtcNow + BurstTimeout;
        while (true)
        {
            var (ok, absorbed) = await DrainAsync().ConfigureAwait(false);
            if (!ok)
            {
                return false;
            }
            if (absorbed is { } absorbedStep)
            {
                latest = absorbedStep;
            }
            var expired = DateTime.UtcNow > deadline;
            if (_settled() || expired)
            {
                var seq = latest.Seq;
                (ok, absorbed) = await DrainAsync().ConfigureAwait(false);
                if (!ok)
                {
                    return false;
                }
                if (absorbed is { } newer)
                {
                    latest = newer;
                }
                if (latest.Seq == seq || expired)
                {
                    break;
                }
                continue;
            }
            try
            {
                await Task.Delay(PollInterval, _quit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
        try
        {
            await Task.Delay(RenderSettle, _quit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        await CaptureStepAsync(latest).ConfigureAwait(false);
        return true;
    }

    /// <summary>吸收排队中的步骤，逐条写 JSONL 行并把最新一步回传给调用方。</summary>
    private async Task<(bool Ok, RecStep? Latest)> DrainAsync()
    {
        RecStep? latest = null;
        while (_steps.Reader.TryRead(out var s))
        {
            if (!await WriteLineAsync(s).ConfigureAwait(false))
            {
                return (false, null);
            }
            lock (_statGate)
            {
                _superseded++;
            }
            latest = s;
        }
        return (true, latest);
    }

    /// <summary>每个运行中的页面在 steps/{seq:04d}/ 存一张 PNG；失败只计数，不致命。</summary>
    private async Task CaptureStepAsync(RecStep step)
    {
        var shots = App.ShotTargets(TaskId);
        if (shots.Count == 0)
        {
            return;
        }
        var dir = Path.Combine(Dir, "steps", step.Seq.ToString("D4", CultureInfo.InvariantCulture));
        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (IOException)
        {
            lock (_statGate)
            {
                _failed += shots.Count;
            }
            return;
        }
        lock (_statGate)
        {
            _captured++;
        }
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, page) in shots)
        {
            byte[]? png;
            try
            {
                png = await _captureFn(page).ConfigureAwait(false);
            }
            catch
            {
                png = null;
            }
            if (png is null)
            {
                lock (_statGate)
                {
                    _failed++;
                }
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
                File.WriteAllBytes(Path.Combine(dir, fname), png);
                lock (_statGate)
                {
                    _saved++;
                }
            }
            catch (IOException)
            {
                lock (_statGate)
                {
                    _failed++;
                }
            }
        }
    }

    private void Finish()
    {
        lock (_statGate)
        {
            _script?.Dispose();
            _script = null;
            _dialogScript?.Dispose();
            _dialogScript = null;
        }
        var dispatched = Seq;
        var summary = new Dictionary<string, object?>();
        summary["endedAt"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
        summary["operations"] = Written;
        summary["dispatched"] = dispatched;
        summary["stepsCaptured"] = _captured;
        summary["shotsSaved"] = _saved;
        summary["shotsFailed"] = _failed;
        summary["superseded"] = _superseded;
        summary["dropped"] = Interlocked.Read(ref Dropped);
        summary["dialogs"] = _dialogSeen;
        summary["dialogShots"] = _dialogSaved;
        summary["dialogShotsFailed"] = _dialogFailed;
        summary["nativeDialogs"] = _dialogNative;
        summary["dialogsDropped"] = Interlocked.Read(ref DialogDropped);
        if (_writeError is not null)
        {
            summary["writeError"] = _writeError;
        }
        if (_dialogError is not null)
        {
            summary["dialogError"] = _dialogError;
        }
        if (SessionError is not null)
        {
            summary["sessionError"] = SessionError;
        }
        try
        {
            File.WriteAllText(
                Path.Combine(Dir, "summary.json"),
                JsonSerializer.Serialize(summary, Json.Options));
        }
        catch (IOException)
        {
            // summary 是尽力而为。
        }
        if (dispatched > 0)
        {
            _notice(I18n.Tr(Lang, "notice.recordSaved", dispatched, Dir));
        }
    }

    private static string? WriteSessionJson(string dir, string taskId, object session)
    {
        try
        {
            File.WriteAllText(
                Path.Combine(dir, "session.json"),
                JsonSerializer.Serialize(session, Json.Options));
            return null;
        }
        catch (IOException ex)
        {
            return ex.Message;
        }
    }
}
