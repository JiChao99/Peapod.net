using System.Text.RegularExpressions;

namespace Peapod.Core;

/// <summary>
/// URL 变体模板：{placeholder} 占位符、"host=a, lang=en" 变量赋值与基址清洗。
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
    /// 归一化渲染后的变体基址：拒绝查询串与片段（含裸 '#'，其空片段会吞掉追加的路径），
    /// 去掉尾部斜杠使 base+path 不会出现双斜杠；origin 按 plain 模式归一化，模板路径前缀保留。
    /// ok=false 表示该基址不能用作前缀。
    /// </summary>
    public static (string Base, bool Ok) CleanBase(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var u))
        {
            return (string.Empty, false);
        }
        var hasQuery = u.Query.Length > 0 || baseUrl.Contains('?');
        var hasFragment = u.Fragment.Length > 0 || baseUrl.Contains('#');
        if (hasQuery || hasFragment)
        {
            return (string.Empty, false);
        }
        var origin = Urls.OriginOf(baseUrl);
        // UriComponents.Path 不带前导斜杠；补回并去掉尾部斜杠，等价于 Go 的 EscapedPath。
        var path = u.GetComponents(UriComponents.Path, UriFormat.UriEscaped);
        var escapedPath = path.Length > 0 ? "/" + path : string.Empty;
        escapedPath = escapedPath.TrimEnd('/');
        return (origin + escapedPath, true);
    }

    /// <summary>面板里的实时预览：渲染模板并追加可选路径；失败时返回可读原因。</summary>
    public static string Preview(string template, string varsText, string path)
    {
        var (vars, bad) = ParseVars(varsText);
        if (bad.Length > 0)
        {
            return I18n.Tr(I18n.DefaultLang, "err.varsShort", bad);
        }
        var (rendered, missing) = Render(template, vars);
        if (missing.Count > 0)
        {
            return I18n.Tr(I18n.DefaultLang, "err.templateShort", string.Join(", ", missing));
        }
        var (clean, ok) = CleanBase(rendered);
        if (!ok)
        {
            return I18n.Tr(I18n.DefaultLang, "err.templateBaseShort");
        }
        var p = string.IsNullOrWhiteSpace(path) ? "/" : path.Trim();
        if (!p.StartsWith('/'))
        {
            p = "/" + p;
        }
        return clean + p;
    }
}
