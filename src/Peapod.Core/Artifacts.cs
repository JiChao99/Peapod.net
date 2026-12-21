using System.Globalization;
using System.Text;

namespace Peapod.Core;

/// <summary>
/// 证据产物（截图 / 录制）的落盘位置与文件名处理。对应 Go 版 app.go 的
/// userArtifactRoot / screenshotDir / batchDir / sanitizeFileName。
/// </summary>
public static class Artifacts
{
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

    /// <summary>创建 root/{base}_{timestamp} 并返回绝对路径；时间戳让重复批次互不覆盖。</summary>
    public static string BatchDir(string root, string baseName)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var dir = Path.Combine(root, SanitizeFileName(baseName) + "_" + stamp);
        Directory.CreateDirectory(dir);
        return Path.GetFullPath(dir);
    }

    public static string SanitizeFileName(string s)
    {
        var sb = new StringBuilder(s.Trim().Length);
        foreach (var r in s.Trim())
        {
            sb.Append(r is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : r);
        }
        return sb.ToString();
    }
}
