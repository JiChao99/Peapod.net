using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class RecentTask
{
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("savedAt")] public string SavedAt { get; set; } = string.Empty;
    [JsonPropertyName("profile")] public ProfileData Profile { get; set; } = new();
}

public static class RecentTaskStore
{
    public const int MaxTasks = 3;
    public const int MaxBytes = 256 << 10;

    public static string PathFor(string? root = null) =>
        root is null ? Artifacts.RecentTasksPath() : System.IO.Path.Combine(root, "recent-tasks.json");

    public static List<RecentTask> Sanitize(IEnumerable<RecentTask> input)
    {
        var output = new List<RecentTask>();
        if (input is null)
        {
            return output;
        }
        foreach (var item in input)
        {
            if (item?.Profile is null || item.Profile.Pages is not { Count: >= 1 and <= 10 } pages)
            {
                continue;
            }
            if (pages.Any(p => p is null))
            {
                continue;
            }
            var title = (item.Title ?? string.Empty).Trim();
            if (title.Length > 80)
            {
                title = title[..80];
            }
            if (title.Length == 0)
            {
                var first = pages[0];
                title = string.IsNullOrWhiteSpace(first.Name) ? PeapodEngine.DefaultPageName(first.Url) : first.Name.Trim();
            }
            foreach (var page in pages)
            {
                page.InjectJS = string.Empty;
            }
            item.Title = title;
            output.Add(item);
            if (output.Count >= MaxTasks)
            {
                break;
            }
        }
        return output;
    }

    public static List<RecentTask> Load(string? root = null)
    {
        var path = PathFor(root);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxBytes)
            {
                return [];
            }
            var list = JsonSerializer.Deserialize<List<RecentTask>>(File.ReadAllText(path), Json.Options);
            return list is null ? [] : Sanitize(list);
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (JsonException)
        {
            return [];
        }
        catch (NotSupportedException)
        {
            return [];
        }
    }

    public static void Save(IEnumerable<RecentTask> list, string? root = null)
    {
        var path = PathFor(root);
        var dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(Sanitize(list), Json.Options));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
