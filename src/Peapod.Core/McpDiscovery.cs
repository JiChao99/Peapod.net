using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

/// <summary>本机 MCP 发现文件（mcp.json）的端点与每次运行生成的 bearer token。</summary>
public sealed record McpDiscovery(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("token")] string Token);

/// <summary>发现文件的读写与校验：仅用户可读写、原子写入、只接受本机回环 URL。</summary>
public static class McpDiscoveryFile
{
    public const long MaxBytes = 64 << 10;

    public static string DefaultDirectory()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(dir))
        {
            throw new InvalidOperationException("cannot resolve the user config directory");
        }
        return Path.Combine(dir, "Peapod");
    }

    public static string DefaultPath() => Path.Combine(DefaultDirectory(), "mcp.json");

    public static McpDiscovery Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException("discovery file not found", path);
        }
        if (info.Length > MaxBytes)
        {
            throw new InvalidDataException($"{path} is too large");
        }
        McpDiscovery? raw;
        try
        {
            raw = JsonSerializer.Deserialize<McpDiscovery>(File.ReadAllText(path), Json.Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"decode {path}: {ex.Message}", ex);
        }
        if (raw is null)
        {
            throw new InvalidDataException($"{path} is empty");
        }
        var url = (raw.Url ?? string.Empty).Trim();
        var token = (raw.Token ?? string.Empty).Trim();
        if (url.Length == 0 || token.Length == 0)
        {
            throw new InvalidDataException($"{path} is missing url or token");
        }
        if (!IsLoopbackUrl(url))
        {
            throw new InvalidDataException($"{path} url is not a loopback address");
        }
        return new McpDiscovery(url, token);
    }

    public static bool IsLoopbackUrl(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Host.Length == 0 ||
            (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) ||
            uri.UserInfo.Length > 0)
        {
            return false;
        }
        var host = uri.Host.Trim('[', ']');
        if (IPAddress.TryParse(host, out var ip))
        {
            return IPAddress.IsLoopback(ip);
        }
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);
    }

    public static void Write(string path, string url, string token)
    {
        var dir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir))
        {
            throw new InvalidOperationException("discovery path has no directory");
        }
        Directory.CreateDirectory(dir);
        TrySetUnixMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var json = JsonSerializer.Serialize(new McpDiscovery(url, token), Json.Compact);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            TrySetUnixMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tmp))
                {
                    File.Delete(tmp);
                }
            }
            catch
            {
                // 清理临时文件是尽力而为。
            }
        }
    }

    private static void TrySetUnixMode(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        try
        {
            File.SetUnixFileMode(path, mode);
        }
        catch (IOException)
        {
            // 权限收紧是尽力而为。
        }
        catch (UnauthorizedAccessException)
        {
            // 文件系统可能不支持 Unix 权限位。
        }
    }
}
