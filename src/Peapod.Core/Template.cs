using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Peapod.Core;

/// <summary>
/// URL 变体模板：{placeholder} 占位符、"host=a, lang=en" 变量赋值、基址清洗、
/// 路径追加（含查询参数合并）、从已有完整 URL 迁移到模板变量。
/// 对应 Go 版 template.go。
/// </summary>
public static partial class Template
{
    [GeneratedRegex(@"\{([a-zA-Z_][a-zA-Z0-9_]*)\}")]
    private static partial Regex PlaceholderRegex();

    /// <summary>读取 "host=a, lang=en" 赋值；返回不合规的原始 token（空表示正常）。</summary>
    public static (Dictionary<string, string> Vars, string Bad) ParseVars(string s)
    {
        var vars = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in s.Split([',', '\n'], StringSplitOptions.None))
        {
            var part = raw.Trim();
            if (part.Length == 0)
            {
                continue;
            }
            var cut = part.IndexOf('=');
            if (cut < 0)
            {
                return (new Dictionary<string, string>(StringComparer.Ordinal), part);
            }
            var k = part[..cut].Trim();
            var v = part[(cut + 1)..].Trim();
            if (k.Length == 0)
            {
                return (new Dictionary<string, string>(StringComparer.Ordinal), part);
            }
            vars[k] = v;
        }
        return (vars, string.Empty);
    }

    /// <summary>用 vars 替换 {name} 占位符，返回渲染结果与未提供值的占位符名。</summary>
    public static (string Rendered, List<string> Missing) Render(string template, IReadOnlyDictionary<string, string>? vars)
    {
        var missing = new List<string>();
        var rendered = PlaceholderRegex().Replace(template, m =>
        {
            var name = m.Groups[1].Value;
            if (vars is not null && vars.TryGetValue(name, out var v))
            {
                return v;
            }
            missing.Add(name);
            return m.Value;
        });
        return (rendered, missing);
    }

    /// <summary>
    /// 归一化渲染后的变体基址：保留查询串作为每页变体，拒绝片段与裸 '?'；
    /// 去掉尾部斜杠使 base+path 不会出现双斜杠；origin 按 plain 模式归一化，模板路径前缀保留。
    /// ok=false 表示该基址不能用作前缀。
    /// </summary>
    public static (string Base, bool Ok) CleanBase(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var u))
        {
            return (string.Empty, false);
        }
        if (u.Fragment.Length > 0 || baseUrl.Contains('#') || baseUrl.Contains('?'))
        {
            var rawQuery = RawQueryOf(baseUrl);
            if (baseUrl.Contains('#'))
            {
                return (string.Empty, false);
            }
            if (baseUrl.Contains('?') && rawQuery.Length == 0)
            {
                return (string.Empty, false);
            }
        }
        var origin = Urls.OriginOf(baseUrl);
        var path = EscapedPathOf(u).TrimEnd('/');
        var clean = origin + path;
        var query = RawQueryOf(baseUrl);
        if (query.Length > 0)
        {
            clean += "?" + query;
        }
        return (clean, true);
    }

    /// <summary>
    /// 把页面可选路径追加到渲染后的模板基址：路径拼接，页面路径里的查询参数
    /// 补充或覆盖模板查询参数，片段保留。查询串畸形时抛 FormatException。
    /// </summary>
    public static string AppendPath(string baseUrl, string rawPath)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new FormatException("invalid template base");
        }
        rawPath = (rawPath ?? string.Empty).Trim();
        if (rawPath.Length == 0)
        {
            rawPath = "/";
        }
        if (!rawPath.StartsWith('/'))
        {
            rawPath = "/" + rawPath;
        }
        var hash = rawPath.IndexOf('#');
        var fragment = hash >= 0 ? rawPath[hash..] : string.Empty;
        var beforeFragment = hash >= 0 ? rawPath[..hash] : rawPath;
        var q = beforeFragment.IndexOf('?');
        var hadQuery = q >= 0;
        var suffixPath = q >= 0 ? beforeFragment[..q] : beforeFragment;
        var suffixQuery = q >= 0 ? beforeFragment[(q + 1)..] : string.Empty;

        var basePath = EscapedPathOf(baseUri).TrimEnd('/');
        var escapedPath = basePath + suffixPath;
        if (!TryParseQuery(RawQueryOf(baseUrl), out var query) ||
            !TryParseQuery(suffixQuery, out var pathQuery))
        {
            throw new FormatException("invalid query string");
        }
        foreach (var (key, values) in pathQuery)
        {
            query[key] = values;
        }
        var encoded = EncodeQuery(query);
        var result = Urls.OriginOf(baseUrl) + escapedPath;
        if (encoded.Length > 0)
        {
            result += "?" + encoded;
        }
        else if (hadQuery && RawQueryOf(baseUrl).Length == 0)
        {
            result += "?";
        }
        return result + fragment;
    }

    /// <summary>
    /// 把已有完整页面 URL 拆成模板变量与可选路径（对应 Go 版 migrateURLIntoTemplate）。
    /// 仅当 URL 完全匹配模板时返回 ok=true。
    /// </summary>
    public static (string Vars, string Path, bool Ok) MigrateUrlIntoTemplate(string template, string rawUrl)
    {
        rawUrl = (rawUrl ?? string.Empty).Trim();
        template = (template ?? string.Empty).Trim();
        if (template.Length == 0 || rawUrl.Length == 0)
        {
            return (string.Empty, string.Empty, false);
        }
        var matches = PlaceholderRegex().Matches(template);
        if (matches.Count == 0)
        {
            return (string.Empty, string.Empty, false);
        }
        var pattern = new StringBuilder("^");
        var names = new List<string>(matches.Count);
        var last = 0;
        foreach (Match m in matches)
        {
            pattern.Append(Regex.Escape(template[last..m.Index]));
            names.Add(m.Groups[1].Value);
            pattern.Append(@"([^/?#&]+)");
            last = m.Index + m.Length;
        }
        pattern.Append(Regex.Escape(template[last..]));
        Match match;
        try
        {
            match = Regex.Match(rawUrl, pattern.ToString());
        }
        catch (ArgumentException)
        {
            return (string.Empty, string.Empty, false);
        }
        if (!match.Success)
        {
            return (string.Empty, string.Empty, false);
        }
        var vars = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new List<string>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var name = names[i];
            var value = match.Groups[i + 1].Value;
            if (vars.TryGetValue(name, out var prev))
            {
                if (prev != value)
                {
                    return (string.Empty, string.Empty, false);
                }
                continue;
            }
            vars[name] = value;
            order.Add(name);
        }
        var (rendered, missing) = Render(template, vars);
        if (missing.Count > 0)
        {
            return (string.Empty, string.Empty, false);
        }
        var (clean, valid) = CleanBase(rendered);
        if (!valid)
        {
            return (string.Empty, string.Empty, false);
        }
        if (!Uri.TryCreate(clean, UriKind.Absolute, out var baseUri) ||
            !Uri.TryCreate(rawUrl, UriKind.Absolute, out var rawUri))
        {
            return (string.Empty, string.Empty, false);
        }
        var basePath = EscapedPathOf(baseUri).TrimEnd('/');
        var rawPath = EscapedPathOf(rawUri);
        var suffix = rawPath;
        if (basePath.Length > 0)
        {
            if (rawPath == basePath)
            {
                suffix = string.Empty;
            }
            else if (rawPath.StartsWith(basePath + "/", StringComparison.Ordinal))
            {
                suffix = rawPath[basePath.Length..];
            }
            else
            {
                return (string.Empty, string.Empty, false);
            }
        }
        var rawQuery = RawQueryOf(rawUrl);
        var baseQuery = RawQueryOf(clean);
        if (rawQuery.Length > 0 && rawQuery != baseQuery)
        {
            if (TryParseQuery(baseQuery, out var baseQ) && TryParseQuery(rawQuery, out var rawQ))
            {
                var extra = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var (key, values) in rawQ)
                {
                    if (baseQ.TryGetValue(key, out var baseValues) && baseValues.SequenceEqual(values))
                    {
                        continue;
                    }
                    extra[key] = values;
                }
                if (extra.Count > 0)
                {
                    if (suffix.Length == 0)
                    {
                        suffix = "/";
                    }
                    suffix += "?" + EncodeQuery(extra);
                }
            }
        }
        if (rawUri.Fragment.Length > 0)
        {
            suffix += rawUri.Fragment;
        }
        var parts = order.Select(name => name + "=" + vars[name]);
        return (string.Join(", ", parts), suffix, true);
    }

    /// <summary>面板里的实时预览：渲染模板并追加可选路径；失败时返回可读原因。</summary>
    public static string Preview(string template, string varsText, string path) =>
        Preview(template, varsText, path, I18n.DefaultLang);

    public static string Preview(string template, string varsText, string path, string lang)
    {
        var (vars, bad) = ParseVars(varsText);
        if (bad.Length > 0)
        {
            return I18n.Tr(lang, "err.varsShort", bad);
        }
        var (rendered, missing) = Render(template, vars);
        if (missing.Count > 0)
        {
            return I18n.Tr(lang, "err.templateShort", string.Join(", ", missing));
        }
        var (clean, ok) = CleanBase(rendered);
        if (!ok)
        {
            return I18n.Tr(lang, "err.templateBaseShort");
        }
        try
        {
            return AppendPath(clean, path);
        }
        catch (FormatException)
        {
            return I18n.Tr(lang, "err.urlInvalid");
        }
    }

    internal static string RawQueryOf(string rawUrl)
    {
        var q = rawUrl.IndexOf('?');
        if (q < 0)
        {
            return string.Empty;
        }
        var rest = rawUrl[(q + 1)..];
        var hash = rest.IndexOf('#');
        return hash >= 0 ? rest[..hash] : rest;
    }

    internal static string FragmentOf(string rawUrl)
    {
        var hash = rawUrl.IndexOf('#');
        return hash >= 0 ? rawUrl[hash..] : string.Empty;
    }

    internal static string EscapedPathOf(Uri uri)
    {
        var path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped);
        return path.Length > 0 ? "/" + path : string.Empty;
    }

    internal static bool TryParseQuery(string raw, out Dictionary<string, List<string>> values)
    {
        values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (raw.Length == 0)
        {
            return true;
        }
        foreach (var pair in raw.Split('&'))
        {
            if (pair.Length == 0)
            {
                continue;
            }
            var eq = pair.IndexOf('=');
            var rawKey = eq >= 0 ? pair[..eq] : pair;
            var rawValue = eq >= 0 ? pair[(eq + 1)..] : string.Empty;
            var key = WebUtility.UrlDecode(rawKey);
            var value = WebUtility.UrlDecode(rawValue);
            if (!values.TryGetValue(key, out var list))
            {
                list = [];
                values[key] = list;
            }
            list.Add(value);
        }
        return true;
    }

    internal static string EncodeQuery(Dictionary<string, List<string>> values)
    {
        var keys = values.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder();
        foreach (var key in keys)
        {
            foreach (var value in values[key])
            {
                if (sb.Length > 0)
                {
                    sb.Append('&');
                }
                sb.Append(QueryEscape(key)).Append('=').Append(QueryEscape(value));
            }
        }
        return sb.ToString();
    }

    internal static string QueryEscape(string s) =>
        Uri.EscapeDataString(s).Replace("%20", "+", StringComparison.Ordinal);
}
