using System.Text.Json;

namespace Peapod.Core;

/// <summary>一次 peapod_replay 的运行状态（peapod_status.replay 视图）。</summary>
public sealed class ReplayRun
{
    public string TaskId = string.Empty;
    public int Total;
    public int Done;
    public int Skipped;
    public int Failed;
    public bool Active;
    public string Err = string.Empty;
    public readonly CancellationTokenSource Quit = new();
}

/// <summary>
/// 录制脚本的读取与回放。对应 Go 版 replay.go。
/// </summary>
public static class Replay
{
    /// <summary>读取 script.jsonl 的上限（约数万次操作）。</summary>
    public const long MaxScriptBytes = 10 << 20;
    /// <summary>单份脚本允许的最大操作条数与单行字节上限。</summary>
    public const int MaxOperations = 20_000;
    public const int MaxLineBytes = 64 << 10;

    /// <summary>回放步长：让导航与渲染有时间落地；0 表示尽可能快。</summary>
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// 读取录制的 script.jsonl 并先整体校验，回放绝不会半路解析失败。
    /// 空行跳过；某行格式错误则整份失败并给出该行号。读取有大小上限。
    /// </summary>
    public static List<Operation> LoadScript(string path)
    {
        using var fs = File.OpenRead(path);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        long copied = 0;
        int read;
        while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied += read;
            if (copied > MaxScriptBytes)
            {
                throw new InvalidDataException($"script exceeds {MaxScriptBytes} bytes");
            }
            ms.Write(buffer, 0, read);
        }
        var text = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }
        var ops = new List<Operation>();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }
            if (System.Text.Encoding.UTF8.GetByteCount(line) > MaxLineBytes)
            {
                throw new InvalidDataException($"script line {i + 1} exceeds {MaxLineBytes} bytes");
            }
            if (ops.Count >= MaxOperations)
            {
                throw new InvalidDataException($"script exceeds {MaxOperations} operations");
            }
            ScriptLine? sl;
            try
            {
                sl = JsonSerializer.Deserialize<ScriptLine>(line, Json.Options);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"script line {i + 1}: {ex.Message}");
            }
            if (sl is null)
            {
                throw new InvalidDataException($"script line {i + 1}: empty");
            }
            var err = Operation.Validate(sl.Operation);
            if (err is not null)
            {
                throw new InvalidDataException($"script line {i + 1}: {err}");
            }
            ops.Add(sl.Operation);
        }
        if (ops.Count == 0)
        {
            throw new InvalidDataException("script contains no operations");
        }
        return ops;
    }

    /// <summary>把调用方给的步长夹到 0–5s；null 用默认值。</summary>
    public static TimeSpan DelayFromMs(double? ms) =>
        ms is null ? DefaultDelay : TimeSpan.FromMilliseconds(Math.Clamp(ms.Value, 0, 5000));
}
