using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class ProfileCanvasLayout
{
    [JsonPropertyName("width")] public double Width { get; set; }
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
}

public sealed class ProfilePage
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("vars")] public string Vars { get; set; } = string.Empty;
    [JsonPropertyName("injectJS")] public string InjectJS { get; set; } = string.Empty;
    [JsonPropertyName("resW")] public double ResW { get; set; }
    [JsonPropertyName("resH")] public double ResH { get; set; }
    [JsonPropertyName("canvas")] public ProfileCanvasLayout? Canvas { get; set; }
}

public sealed class ProfileData
{
    [JsonPropertyName("template")] public string Template { get; set; } = string.Empty;
    [JsonPropertyName("viewMode")] public string ViewMode { get; set; } = "desktop";
    [JsonPropertyName("uaPreset")] public string UaPreset { get; set; } = UserAgents.Default;
    [JsonPropertyName("uaCustom")] public string UaCustom { get; set; } = string.Empty;
    [JsonPropertyName("shareStorage")] public bool ShareStorage { get; set; }
    [JsonPropertyName("primaryOnly")] public bool PrimaryOnly { get; set; }
    [JsonPropertyName("record")] public bool Record { get; set; }
    [JsonPropertyName("diagnostics")] public bool Diagnostics { get; set; }
    [JsonPropertyName("syncDelay")] public string SyncDelay { get; set; } = "100";
    [JsonPropertyName("pages")] public List<ProfilePage> Pages { get; set; } = [];
}

/// <summary>设置方案持久化：Pictures/Peapod/profiles/{name}.json，原子写入。</summary>
public static class ProfileStore
{
    public const int MaxBytes = 1 << 20;
    public const int MaxNameLength = 80;

    public static string Root(string? root = null) => root ?? Artifacts.ProfilesRoot();

    /// <summary>校验并返回方案名；拒绝空名、过长、控制字符、路径分隔符与 Windows 保留设备名。</summary>
    public static string ValidateName(string? raw)
    {
        var name = (raw ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ArgumentException("profile name is empty");
        }
        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException("profile name is too long");
        }
        if (name.EndsWith('.', StringComparison.Ordinal))
        {
            throw new ArgumentException("profile name must not end with a dot");
        }
        foreach (var ch in name)
        {
            if (char.IsControl(ch) || ch is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                throw new ArgumentException("profile name contains invalid characters");
            }
        }
        if (Artifacts.IsReservedDeviceName(name))
        {
            throw new ArgumentException("profile name is reserved");
        }
        return name;
    }

    public static string PathFor(string name, string? root = null) =>
        Path.Combine(Root(root), Artifacts.SanitizeFileName(ValidateName(name)) + ".json");

    public static void Save(string name, ProfileData data, string? root = null)
    {
        var dir = Root(root);
        Directory.CreateDirectory(dir);
        var path = PathFor(name, root);
        var tmp = Path.Combine(dir, ".profile-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var json = JsonSerializer.Serialize(data, Json.Options);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    public static ProfileData Load(string name, string? root = null)
    {
        var path = PathFor(name, root);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException("profile not found", path);
        }
        if (info.Length > MaxBytes)
        {
            throw new InvalidDataException("profile is too large");
        }
        var json = File.ReadAllText(path);
        try
        {
            return JsonSerializer.Deserialize<ProfileData>(json, Json.Options)
                ?? throw new InvalidDataException("invalid profile");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("invalid profile", ex);
        }
    }

    public static List<string> List(string? root = null)
    {
        var dir = Root(root);
        if (!Directory.Exists(dir))
        {
            return [];
        }
        var names = new List<string>();
        try
        {
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (name.Length > 0 && name[0] != '.')
                {
                    names.Add(name);
                }
            }
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    public static bool Delete(string name, string? root = null)
    {
        try
        {
            var path = PathFor(name, root);
            if (!File.Exists(path))
            {
                return false;
            }
            File.Delete(path);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
