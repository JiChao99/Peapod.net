namespace Peapod.Core;

/// <summary>
/// 导航跟随：把主页面 URL 映射到跟随页自己的变体基址。
/// 对应 Go 版 follow.go 的 mapNavigation / mapQueryNavigation。
/// </summary>
public static class NavFollow
{
    /// <summary>
    /// 跟随页保留自己的 scheme、host（以及 URL 模板的路径前缀与查询型变体参数），
    /// 路径/查询/片段跟随主页面。raw 落在主页面变体空间之外时返回 ""。
    /// </summary>
    public static string MapNavigation(string primaryBase, string followerBase, string raw)
    {
        if (string.IsNullOrEmpty(primaryBase) || string.IsNullOrEmpty(followerBase))
        {
            return string.Empty;
        }
        if (primaryBase.Contains('?') || followerBase.Contains('?'))
        {
            return MapQueryNavigation(primaryBase, followerBase, raw);
        }
        if (!raw.StartsWith(primaryBase, StringComparison.Ordinal))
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

    private static string MapQueryNavigation(string primaryBase, string followerBase, string raw)
    {
        if (!Uri.TryCreate(primaryBase, UriKind.Absolute, out var primaryUrl) ||
            !Uri.TryCreate(followerBase, UriKind.Absolute, out var followerUrl) ||
            !Uri.TryCreate(raw, UriKind.Absolute, out var rawUrl))
        {
            return string.Empty;
        }
        if (!string.Equals(Urls.OriginOf(raw), Urls.OriginOf(primaryBase), StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }
        var primaryPath = EscapedPath(primaryUrl, primaryBase).TrimEnd('/');
        var rawPath = EscapedPath(rawUrl, raw);
        if (primaryPath.Length > 0 && rawPath != primaryPath &&
            !rawPath.StartsWith(primaryPath + "/", StringComparison.Ordinal))
        {
            return string.Empty;
        }
        var pathSuffix = rawPath.StartsWith(primaryPath, StringComparison.Ordinal)
            ? rawPath[primaryPath.Length..]
            : string.Empty;
        var mappedPath = EscapedPath(followerUrl, followerBase).TrimEnd('/') + pathSuffix;
        if (!Template.TryParseQuery(Template.RawQueryOf(primaryBase), out var primaryQuery) ||
            !Template.TryParseQuery(Template.RawQueryOf(followerBase), out var followerQuery))
        {
            return string.Empty;
        }
        var query = MergeFollowQuery(Template.RawQueryOf(raw), primaryQuery, followerQuery);
        var result = Urls.OriginOf(followerBase) + mappedPath;
        if (query.Length > 0)
        {
            result += "?" + query;
        }
        return result + Template.FragmentOf(raw);
    }

    private static string MergeFollowQuery(
        string rawQuery,
        Dictionary<string, List<string>> primaryQuery,
        Dictionary<string, List<string>> followerQuery)
    {
        var kept = new List<string>();
        foreach (var pair in rawQuery.Split('&'))
        {
            if (pair.Length == 0)
            {
                continue;
            }
            var eq = pair.IndexOf('=');
            var rawKey = eq >= 0 ? pair[..eq] : pair;
            var key = System.Net.WebUtility.UrlDecode(rawKey);
            if (primaryQuery.ContainsKey(key) || followerQuery.ContainsKey(key))
            {
                continue;
            }
            kept.Add(pair);
        }
        var followerPairs = Template.EncodeQuery(followerQuery);
        if (kept.Count == 0)
        {
            return followerPairs;
        }
        if (followerPairs.Length == 0)
        {
            return string.Join("&", kept);
        }
        return string.Join("&", kept) + "&" + followerPairs;
    }

    private static string EscapedPath(Uri uri, string raw)
    {
        var path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped);
        if (path.Length > 0)
        {
            return "/" + path;
        }
        // .NET Uri 把根路径 "/" 归一化成空路径；保留显式斜杠，避免映射后的 URL 掉尾斜杠。
        var scheme = raw.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            for (var i = scheme + 3; i < raw.Length; i++)
            {
                if (raw[i] == '/')
                {
                    return "/";
                }
                if (raw[i] == '?' || raw[i] == '#')
                {
                    break;
                }
            }
        }
        return string.Empty;
    }
}
