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
    public static List<EvidenceItem> Scan(string lang) => ScanAt(Artifacts.UserArtifactRoot(), lang);

    public static List<EvidenceItem> ScanAt(string root, string lang)
    {
        var output = new List<EvidenceItem>();
        var screenshots = Path.Combine(root, "screenshots");
        if (Directory.Exists(screenshots))
        {
            var dirs = Directory.GetDirectories(screenshots);
            foreach (var dir in dirs.OrderByDescending(d => d, StringComparer.Ordinal).Take(80))
            {
                var name = Path.GetFileName(dir);
                var at = ParseArtifactTime(name, Directory.GetLastWriteTime(dir));
                var count = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png").Length : 0;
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
            foreach (var dir in Directory.GetDirectories(recordings))
            {
                var name = Path.GetFileName(dir);
                var at = Directory.GetLastWriteTime(dir);
                var meta = "";
                var summaryPath = Path.Combine(dir, "summary.json");
                if (File.Exists(summaryPath))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(summaryPath));
                        if (doc.RootElement.TryGetProperty("operations", out var ops))
                        {
                            meta = I18n.Tr(lang, "evidence.recMeta", ops.GetInt32());
                        }
                        if (doc.RootElement.TryGetProperty("endedAt", out var ended) && DateTime.TryParse(ended.GetString(), out var t))
                        {
                            at = t.ToLocalTime();
                        }
                    }
                    catch (JsonException) { }
                    catch (IOException) { }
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
            var dirs = Directory.GetDirectories(verifications);
            foreach (var dir in dirs.OrderByDescending(d => d, StringComparer.Ordinal).Take(80))
            {
                var name = Path.GetFileName(dir);
                var at = ParseArtifactTime(name, Directory.GetLastWriteTime(dir));
                var path = dir;
                var isDir = true;
                var meta = "";
                var jsonPath = Path.Combine(dir, "verification.json");
                if (File.Exists(jsonPath))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                        var rootEl = doc.RootElement;
                        if (rootEl.TryGetProperty("endedAt", out var ended) && DateTime.TryParse(ended.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var t))
                        {
                            at = t.ToLocalTime();
                        }
                        if (rootEl.TryGetProperty("status", out var status))
                        {
                            var s = status.GetString() ?? "";
                            var label = s == "pass" ? I18n.Tr(lang, "verify.pass") : I18n.Tr(lang, "verify.fail");
                            var pages = rootEl.TryGetProperty("pages", out var p) && p.ValueKind == JsonValueKind.Array ? p.GetArrayLength() : 0;
                            meta = I18n.Tr(lang, "evidence.verifyMeta", label, pages);
                        }
                    }
                    catch (JsonException) { }
                    catch (IOException) { }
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
        return output.OrderByDescending(i => i.At).Take(80).ToList();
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
