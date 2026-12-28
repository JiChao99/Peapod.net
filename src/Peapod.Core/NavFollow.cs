namespace Peapod.Core;

/// <summary>
/// 导航跟随：把主页面 URL 映射到跟随页自己的变体基址。
/// 对应 Go 版 follow.go 的 mapNavigation / mapQueryNavigation。
/// </summary>
public static class NavFollow
{
    /// <summary>
    /// 普通模式下的导航跟随基址：通常为 origin；同源但首段路径不同的页面保留各自首段路径变体，
    /// 同一查询键在各页值不同时也保留每页的查询变体（对齐 Go 版 inferPlainBases）。
    /// </summary>
    public static List<string> InferPlainBases(IReadOnlyList<string> urls)
    {
        var n = urls.Count;
        var origins = new string[n];
        var segs = new string[n];
        var distinctSegs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var queries = new Dictionary<string, List<string>>?[n];
        var distinctQueryValues = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (var i = 0; i < n; i++)
        {
            var raw = urls[i] ?? string.Empty;
            var origin = Urls.OriginOf(raw);
            origins[i] = origin;
            var seg = FirstPathSeg(raw);
            segs[i] = seg;
            if (seg.Length > 0)
            {
                if (!distinctSegs.TryGetValue(origin, out var set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    distinctSegs[origin] = set;
                }
                set.Add(seg);
            }
            if (!Uri.TryCreate(raw, UriKind.Absolute, out _))
            {
                continue;
            }
            if (!Template.TryParseQuery(Template.RawQueryOf(raw), out var query))
            {
                continue;
            }
            queries[i] = query;
            foreach (var (key, values) in query)
            {
                if (!distinctQueryValues.TryGetValue(key, out var variants))
                {
                    variants = new HashSet<string>(StringComparer.Ordinal);
                    distinctQueryValues[key] = variants;
                }
                variants.Add(Template.EncodeQuery(new Dictionary<string, List<string>>(StringComparer.Ordinal) { [key] = values }));
            }
        }
        var queryVariants = new HashSet<string>(
            distinctQueryValues.Where(kv => kv.Value.Count > 1).Select(kv => kv.Key),
            StringComparer.Ordinal);
        var bases = new List<string>(n);
        for (var i = 0; i < n; i++)
        {
            var bas = origins[i];
            if (segs[i].Length > 0 && distinctSegs.TryGetValue(origins[i], out var set) && set.Count > 1)
            {
                bas += "/" + segs[i];
            }
            var variants = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (queries[i] is { } query)
            {
                foreach (var key in queryVariants)
                {
                    if (query.TryGetValue(key, out var values))
                    {
                        variants[key] = values;
                    }
                }
            }
            var encoded = Template.EncodeQuery(variants);
            if (encoded.Length > 0)
            {
                bas += "?" + encoded;
            }
            bases.Add(bas);
        }
        return bases;
    }

    private static string FirstPathSeg(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var u))
        {
            return string.Empty;
        }
        var p = Template.EscapedPathOf(u).TrimStart('/');
        var slash = p.IndexOf('/');
        return slash >= 0 ? p[..slash] : p;
    }

    /// <summary>
    /// 两个 URL 是否指向同一文档：scheme/host/转义路径/fragment 相同，查询参数键值相同且忽略参数顺序，
    /// 但同一键内的多值顺序仍敏感；畸形查询只有原文完全相同才算相等（对齐 Go 版 sameFollowURL）。
    /// </summary>
    public static bool SameFollowUrl(string a, string b) => SameFollowUrlCore(a, b, trimTrailingSlash: false);

    /// <summary>sameFollowURL 的尾斜杠容错版本，用于判断跟随页是否偏离。</summary>
    public static bool SameFollowUrlNormalized(string a, string b) =>
        SameFollowUrlCore(a, b, trimTrailingSlash: true);

    private static bool SameFollowUrlCore(string a, string b, bool trimTrailingSlash)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) ||
            !Uri.TryCreate(a, UriKind.Absolute, out var ua) ||
            !Uri.TryCreate(b, UriKind.Absolute, out var ub))
        {
            return false;
        }
        if (!string.Equals(ua.Scheme, ub.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ua.Authority, ub.Authority, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ua.Fragment, ub.Fragment, StringComparison.Ordinal))
        {
            return false;
        }
        var pa = Template.EscapedPathOf(ua);
        var pb = Template.EscapedPathOf(ub);
        if (trimTrailingSlash)
        {
            pa = pa.TrimEnd('/');
            pb = pb.TrimEnd('/');
        }
        if (!string.Equals(pa, pb, StringComparison.Ordinal))
        {
            return false;
        }
        return SameQueryValues(Template.RawQueryOf(a), Template.RawQueryOf(b));
    }

    private static bool SameQueryValues(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }
        if (HasMalformedPercent(a) || HasMalformedPercent(b))
        {
            return false;
        }
        if (!Template.TryParseQuery(a, out var qa) || !Template.TryParseQuery(b, out var qb))
        {
            return false;
        }
        if (qa.Count != qb.Count)
        {
            return false;
        }
        foreach (var (key, va) in qa)
        {
            if (!qb.TryGetValue(key, out var vb) || !va.SequenceEqual(vb))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasMalformedPercent(string raw)
    {
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '%')
            {
                continue;
            }
            if (i + 2 >= raw.Length || !Uri.IsHexDigit(raw[i + 1]) || !Uri.IsHexDigit(raw[i + 2]))
            {
                return true;
            }
        }
        return false;
    }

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
