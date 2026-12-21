using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class PageDiffSnapshot
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("shotError")] public string? ShotError { get; set; }
    public List<string> Lines { get; set; } = [];
}

public sealed record PageDiffLine(string Text, bool Changed);

public sealed class PageDiffPage
{
    public PageDiffSnapshot Snapshot { get; init; } = new();
    public bool TitleDifferent { get; set; }
    public bool UrlDifferent { get; set; }
    public bool Different { get; set; }
    public List<PageDiffLine> Lines { get; set; } = [];
    public int Missing { get; set; }
    public int ChangedCount { get; set; }
}

public sealed class PageDiffResult
{
    public List<PageDiffPage> Pages { get; set; } = [];
    public int DifferentCount { get; set; }
    public int IdenticalCount { get; set; }
}

public static class PageDiff
{
    public const int MaxText = 4000;
    public const int MaxLines = 80;

    public static string NormalizeLine(string s) =>
        string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static List<string> TextLines(string? text)
    {
        var raw = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        var lines = new List<string>(Math.Min(raw.Length, MaxLines));
        foreach (var line in raw)
        {
            var norm = NormalizeLine(line);
            if (norm.Length == 0)
            {
                continue;
            }
            lines.Add(norm);
            if (lines.Count >= MaxLines)
            {
                break;
            }
        }
        return lines;
    }

    public static PageDiffResult Compute(IReadOnlyList<PageDiffSnapshot> snaps)
    {
        var result = new PageDiffResult { Pages = new List<PageDiffPage>(snaps.Count) };
        if (snaps.Count == 0)
        {
            return result;
        }
        var primary = snaps[0];
        var primaryTitle = NormalizeLine(primary.Title);
        var primaryLines = TextLines(primary.Text);
        var primaryCount = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in primaryLines)
        {
            primaryCount[line] = primaryCount.GetValueOrDefault(line) + 1;
        }
        for (var i = 0; i < snaps.Count; i++)
        {
            var snap = snaps[i];
            snap.Lines = TextLines(snap.Text);
            var page = new PageDiffPage { Snapshot = snap };
            if (i > 0)
            {
                page.TitleDifferent = NormalizeLine(snap.Title) != primaryTitle;
                page.UrlDifferent = snap.Url.Trim() != primary.Url.Trim();
                var seen = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var line in snap.Lines)
                {
                    var changed = !primaryCount.ContainsKey(line);
                    if (!changed)
                    {
                        seen[line] = seen.GetValueOrDefault(line) + 1;
                        if (seen[line] > primaryCount[line])
                        {
                            changed = true;
                        }
                    }
                    if (changed)
                    {
                        page.ChangedCount++;
                    }
                    page.Lines.Add(new PageDiffLine(line, changed));
                }
                var pageSeen = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var line in snap.Lines)
                {
                    pageSeen[line] = pageSeen.GetValueOrDefault(line) + 1;
                }
                foreach (var (line, n) in primaryCount)
                {
                    var diff = n - pageSeen.GetValueOrDefault(line);
                    if (diff > 0)
                    {
                        page.Missing += diff;
                    }
                }
                page.Different = page.TitleDifferent || page.ChangedCount > 0 || page.Missing > 0 ||
                    !string.IsNullOrEmpty(snap.Error) || !string.IsNullOrEmpty(primary.Error);
            }
            else
            {
                foreach (var line in snap.Lines)
                {
                    page.Lines.Add(new PageDiffLine(line, false));
                }
            }
            if (page.Different)
            {
                result.DifferentCount++;
            }
            else
            {
                result.IdenticalCount++;
            }
            result.Pages.Add(page);
        }
        return result;
    }
}
