using System.Text;

namespace Peapod.Core;

/// <summary>录制浏览器读取与展示辅助：有界 jsonl 前缀、按页面顺序排序缩略图、产物路径防穿越。</summary>
public static class RecordingView
{
    public const long MaxDialogsBytes = 4 << 20;
    public const long MaxMetadataBytes = 512 << 10;

    /// <summary>读取 jsonl 前缀（最多 maxBytes），容忍被截断的最后一行与坏 UTF-8。</summary>
    public static List<string> ReadJsonLines(string path, long maxBytes = MaxDialogsBytes)
    {
        var lines = new List<string>();
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || maxBytes <= 0)
            {
                return lines;
            }
            var toRead = (int)Math.Min(info.Length, maxBytes);
            if (toRead == 0)
            {
                return lines;
            }
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[toRead];
                var total = 0;
                while (total < toRead)
                {
                    var read = fs.Read(bytes, total, toRead - total);
                    if (read <= 0)
                    {
                        break;
                    }
                    total += read;
                }
                if (total != bytes.Length)
                {
                    Array.Resize(ref bytes, total);
                }
            }
            var text = Encoding.UTF8.GetString(bytes);
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text[1..];
            }
            var truncated = info.Length > maxBytes;
            var parts = text.Split('\n');
            var count = parts.Length;
            if (truncated && count > 0)
            {
                // 前缀读可能截在行中间，丢弃最后一行的残缺片段。
                count--;
            }
            for (var i = 0; i < count; i++)
            {
                var line = parts[i].Trim();
                if (line.Length > 0)
                {
                    lines.Add(line);
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return lines;
    }

    /// <summary>
    /// 按任务配置的页面顺序排列一步里的缩略图；重复页面名按记录器的 _2/_3 后缀对齐，
    /// 未知文件按名称排在已识别文件之后。
    /// </summary>
    public static List<string> OrderStepShots(IEnumerable<string> shots, IReadOnlyList<string> pageNames)
    {
        var list = shots.ToList();
        if (list.Count < 2 || pageNames.Count == 0)
        {
            return list;
        }
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < pageNames.Count; i++)
        {
            var stem = Artifacts.SanitizeFileName(pageNames[i] ?? string.Empty);
            if (stem.Length == 0)
            {
                continue;
            }
            var fname = stem;
            for (var n = 2; used.Contains(fname); n++)
            {
                fname = stem + "_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            used.Add(fname);
            rank.TryAdd(fname, i);
        }
        return list
            .OrderBy(p => rank.TryGetValue(Path.GetFileNameWithoutExtension(p), out var r) ? r : int.MaxValue)
            .ThenBy(p => Path.GetFileName(p), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>把录制里的相对路径（如 dialogs/0001-Page.png）解析到会话目录内；越界路径返回 null。</summary>
    public static string? SafeArtifactPath(string baseDir, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }
        try
        {
            var baseFull = Path.GetFullPath(baseDir);
            if (!baseFull.EndsWith(Path.DirectorySeparatorChar))
            {
                baseFull += Path.DirectorySeparatorChar;
            }
            var full = Path.GetFullPath(Path.Combine(baseDir, relative.Replace('/', Path.DirectorySeparatorChar)));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return full.StartsWith(baseFull, comparison) ? full : null;
        }
        catch
        {
            return null;
        }
    }
}
