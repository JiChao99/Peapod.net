using System.Globalization;
using System.Text;

namespace Peapod.Core;

/// <summary>
/// 证据产物（截图 / 录制）的落盘位置与文件名处理。对应 Go 版 app.go 的
/// userArtifactRoot / screenshotDir / batchDir / sanitizeFileName。
/// </summary>
public static class Artifacts
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>用户可写的产物根目录：~/Pictures/Peapod，回落到配置目录，再回落到相对目录。</summary>
    public static string UserArtifactRoot()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
        {
            return Path.Combine(home, "Pictures", "Peapod");
        }
        var cfg = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(cfg))
        {
            return Path.Combine(cfg, "Peapod");
        }
        return "Peapod";
    }

    public static string ScreenshotDir(string baseName) =>
        BatchDir(Path.Combine(UserArtifactRoot(), "screenshots"), baseName);

    public static string RecordingRoot() => Path.Combine(UserArtifactRoot(), "recordings");

    public static string VerificationRoot() => Path.Combine(UserArtifactRoot(), "verifications");

    public static string ProfilesRoot() => Path.Combine(UserArtifactRoot(), "profiles");

    public static string RecentTasksPath() => Path.Combine(UserArtifactRoot(), "recent-tasks.json");

    /// <summary>
    /// 创建 root/{base}_{timestamp} 并返回绝对路径。同一秒内重复调用时追加 _2、_3…
    /// 避免两批产物互相覆盖。
    /// </summary>
    public static string BatchDir(string root, string baseName)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var stem = SanitizeFileName(baseName);
        if (stem.Length == 0)
        {
            stem = "item";
        }
        Directory.CreateDirectory(root);
        for (var attempt = 1; attempt < 1000; attempt++)
        {
            var suffix = attempt == 1 ? string.Empty : "_" + attempt.ToString(CultureInfo.InvariantCulture);
            var dir = Path.Combine(root, stem + "_" + stamp + suffix);
            if (Directory.Exists(dir))
            {
                continue;
            }
            try
            {
                Directory.CreateDirectory(dir);
                return Path.GetFullPath(dir);
            }
            catch (IOException)
            {
                // 竞争创建：重试下一个后缀。
            }
        }
        var fallback = Path.Combine(root, stem + "_" + stamp + "_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(fallback);
        return Path.GetFullPath(fallback);
    }

    /// <summary>
    /// 清理 Windows 非法字符、控制字符与尾部点/空格，并规避保留设备名（CON、NUL、COM1…）。
    /// 结果为空时返回空串，由调用方决定回退名称。
    /// </summary>
    public static string SanitizeFileName(string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }
        var trimmed = s.Trim();
        var sb = new StringBuilder(trimmed.Length);
        foreach (var r in trimmed)
        {
            if (char.IsControl(r))
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(r is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : r);
            }
        }
        var result = sb.ToString().Trim().TrimEnd('.', ' ');
        if (result is "." or "..")
        {
            return string.Empty;
        }
        // Windows 保留设备名以点号前的主干为准（CON、CON.txt 都不合法）。
        if (IsReservedDeviceName(result))
        {
            result = "_" + result;
        }
        return result;
    }

    public static bool IsReservedDeviceName(string name)
    {
        var dot = name.IndexOf('.');
        var stem = (dot >= 0 ? name[..dot] : name).TrimEnd(' ');
        return stem.Length > 0 && ReservedDeviceNames.Contains(stem);
    }
}
