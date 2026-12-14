namespace Peapod.Core;

/// <summary>
/// 导航跟随：把主页面 URL 映射到跟随页自己的变体基址。
/// 对应 Go 版 follow.go 的 mapNavigation。
/// </summary>
public static class NavFollow
{
    /// <summary>
    /// 跟随页保留自己的 scheme、host（以及 URL 模板的路径前缀），路径/查询/片段跟随主页面。
    /// raw 落在主页面变体空间之外时返回 ""，外站链接不会拖着跟随页一起走。
    /// </summary>
    public static string MapNavigation(string primaryBase, string followerBase, string raw)
    {
        if (string.IsNullOrEmpty(primaryBase) || !raw.StartsWith(primaryBase, StringComparison.Ordinal))
        {
            return string.Empty;
        }
        var rest = raw[primaryBase.Length..];
        // 余下部分必须从 URL 边界开始；否则 raw 只是“长得像”基址
        // （https://a.com.evil/… 对比 https://a.com），映射会把跟随页带到别人域名下。
        if (rest.Length > 0 && rest[0] != '/' && rest[0] != '?' && rest[0] != '#')
        {
            return string.Empty;
        }
        return followerBase + rest;
    }
}
