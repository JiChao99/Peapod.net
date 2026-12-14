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
    private StreamWriter? _script;
    private readonly object _statGate = new();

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
        SessionError = WriteSessionJson(dir, taskId, app.BuildRecordingSession());
    }

    public PeapodEngine App { get; }
    public string TaskId { get; }
    public string Dir { get; }
    public string Lang { get; }

    /// <summary>派发计数，由引擎在持锁时递增（与 Go 的 r.seq 一致）。</summary>
    public int Seq;

    public long Dropped;
    public string? SessionError;

    private int _written;
    private int _superseded;
    private int _captured;
    private int _saved;
    private int _failed;
    private string? _writeError;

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

    /// <summary>分离记录器并让其协程收尾。</summary>
    public void Stop()
    {
        _steps.Writer.TryComplete();
        _quit.Cancel();
    }

    public Task RunAsync() => Task.Run(RunCoreAsync);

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
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 停止任务：直接收尾。
        }
        finally
        {
            Finish();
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
        if (_writeError is not null)
        {
            summary["writeError"] = _writeError;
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
