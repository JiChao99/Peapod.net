using System.Globalization;
using System.Text.Json;

namespace Peapod.Core;

public sealed class EvidenceItem
{
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool IsDir { get; set; }
    public DateTime At { get; set; }
    public string Meta { get; set; } = string.Empty;
}

/// <summary>扫描 screenshots / recordings / verifications 三个产物目录，合并为最新优先的时间线。</summary>
public static class Evidence
{
    public const int MaxPerKind = 80;
    public const long MaxMetadataBytes = 256 << 10;

    public static List<EvidenceItem> Scan(string lang) => ScanAt(Artifacts.UserArtifactRoot(), lang);

    public static List<EvidenceItem> ScanAt(string root, string lang)
    {
        var output = new List<EvidenceItem>();
        var screenshots = Path.Combine(root, "screenshots");
        if (Directory.Exists(screenshots))
        {
            foreach (var dir in SafeDirectories(screenshots))
            {
                var name = Path.GetFileName(dir);
                var at = ParseArtifactTime(name, SafeLastWrite(dir));
                var count = 0;
                try
                {
                    count = Directory.GetFiles(dir, "*.png").Length;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                output.Add(new EvidenceItem
                {
                    Kind = "screenshot",
                    Title = name,
                    Path = dir,
                    IsDir = true,
                    At = at,
                    Meta = I18n.Tr(lang, "evidence.pngCount", count),
                });
            }
        }
        var recordings = Path.Combine(root, "recordings");
        if (Directory.Exists(recordings))
        {
            foreach (var dir in SafeDirectories(recordings))
            {
                var name = Path.GetFileName(dir);
                var at = SafeLastWrite(dir);
                var meta = string.Empty;
                var summaryPath = Path.Combine(dir, "summary.json");
                if (TryReadJson(summaryPath, MaxMetadataBytes, out var doc))
                {
                    using (doc)
                    {
                        var rootEl = doc!.RootElement;
                        if (rootEl.ValueKind == JsonValueKind.Object)
                        {
                            if (rootEl.TryGetProperty("operations", out var ops) &&
                                ops.ValueKind == JsonValueKind.Number && ops.TryGetInt32(out var opCount))
                            {
                                meta = I18n.Tr(lang, "evidence.recMeta", opCount);
                            }
                            if (TryGetString(rootEl, "endedAt", out var ended) &&
                                DateTime.TryParse(ended, CultureInfo.InvariantCulture,
                                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t))
                            {
                                at = t.ToLocalTime();
                            }
                        }
                    }
                }
                output.Add(new EvidenceItem
                {
                    Kind = "recording",
                    Title = name,
                    Path = dir,
                    IsDir = true,
                    At = at,
                    Meta = meta,
                });
            }
        }
        var verifications = Path.Combine(root, "verifications");
        if (Directory.Exists(verifications))
        {
            foreach (var dir in SafeDirectories(verifications))
            {
                var name = Path.GetFileName(dir);
                var at = ParseArtifactTime(name, SafeLastWrite(dir));
                var path = dir;
                var isDir = true;
                var meta = string.Empty;
                var jsonPath = Path.Combine(dir, "verification.json");
                if (TryReadJson(jsonPath, MaxMetadataBytes, out var doc))
                {
                    using (doc)
                    {
                        var rootEl = doc!.RootElement;
                        if (rootEl.ValueKind == JsonValueKind.Object)
                        {
                            if (TryGetString(rootEl, "endedAt", out var ended) &&
                                DateTime.TryParse(ended, CultureInfo.InvariantCulture,
                                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t))
                            {
                                at = t.ToLocalTime();
                            }
                            if (TryGetString(rootEl, "status", out var s))
                            {
                                var label = s == "pass" ? I18n.Tr(lang, "verify.pass") : I18n.Tr(lang, "verify.fail");
                                var pages = rootEl.TryGetProperty("pages", out var p) && p.ValueKind == JsonValueKind.Array
                                    ? p.GetArrayLength()
                                    : 0;
                                meta = I18n.Tr(lang, "evidence.verifyMeta", label, pages);
                            }
                        }
                    }
                }
                var html = Path.Combine(dir, "report.html");
                if (File.Exists(html))
                {
                    path = html;
                    isDir = false;
                }
                output.Add(new EvidenceItem
                {
                    Kind = "verification",
                    Title = name,
                    Path = path,
                    IsDir = isDir,
                    At = at,
                    Meta = meta,
                });
            }
        }
        return output.OrderByDescending(i => i.At).Take(MaxPerKind).ToList();
    }

    private static List<string> SafeDirectories(string root)
    {
        try
        {
            return Directory.GetDirectories(root)
                .OrderByDescending(d => d, StringComparer.Ordinal)
                .Take(MaxPerKind)
                .ToList();
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static DateTime SafeLastWrite(string dir)
    {
        try
        {
            return Directory.GetLastWriteTime(dir);
        }
        catch (IOException)
        {
            return DateTime.MinValue;
        }
        catch (UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }

    private static bool TryReadJson(string path, long maxBytes, out JsonDocument? doc)
    {
        doc = null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > maxBytes)
            {
                return false;
            }
            doc = JsonDocument.Parse(File.ReadAllText(path));
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (JsonException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    private static bool TryGetString(JsonElement obj, string name, out string value)
    {
        value = string.Empty;
        if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            value = prop.GetString() ?? string.Empty;
            return true;
        }
        return false;
    }

    private static DateTime ParseArtifactTime(string name, DateTime fallback)
    {
        var idx = name.LastIndexOf('_');
        if (idx >= 0 && idx + 1 < name.Length)
        {
            var tail = name[(idx + 1)..];
            foreach (var fmt in new[] { "yyyyMMdd-HHmmss", "yyyyMMdd-HHmmss.fffffff" })
            {
                if (DateTime.TryParseExact(tail, fmt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t))
                {
                    return t;
                }
            }
        }
        return fallback;
    }
}
