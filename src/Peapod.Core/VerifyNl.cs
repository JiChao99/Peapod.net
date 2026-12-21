using System.Text.RegularExpressions;

namespace Peapod.Core;

/// <summary>自然语言断言解析（中/英文）→ 现有轻量验证检查，对应 Go 版 verify_nl.go。</summary>
public static class VerifyNl
{
    private static readonly Regex ClauseSplit = new(
        @"(?i)\s*(?:而且|并且|同时|且|；|;|\n|\band\b)\s*", RegexOptions.Compiled);

    private static readonly Regex UrlRe = new(
        @"(?i)^(?:url|地址|链接|href)\s*(?:应|应该|需要|should|must)?\s*(不包含|does not contain|not contains|not contain|包含|contains|等于|equals|为|是)\s*(.+)$",
        RegexOptions.Compiled);

    private static readonly Regex DomRe = new(
        @"(?i)^(?:元素|选择器|dom|selector)\s+(.+?)\s*(可见|存在|visible|exists)$", RegexOptions.Compiled);

    private static readonly Regex TextSelRe = new(
        @"(?i)^(?:元素|选择器|selector)\s+(.+?)\s*(?:的?文本|text)?\s*(不包含|does not contain|not contains|not contain|包含|contains|等于|equals)\s*(.+)$",
        RegexOptions.Compiled);

    private static readonly Regex HttpStatusRe = new(
        @"(?i)(?:状态码|status(?:\s*code)?|http)\s*(?:应|应该|需要|为|是|=|equals|\s)*\s*(\d{3})(?:\D|$)",
        RegexOptions.Compiled);

    private static readonly Regex HttpAnyRe = new(
        @"(?i)(?:状态码|status(?:\s*code)?|http)", RegexOptions.Compiled);

    private static readonly string[] PrefixesPage = ["当前页面", "本页面", "页面", "the page", "page"];
    private static readonly string[] PrefixesModal = ["应该", "应当", "需要", "应", "must", "should"];

    public static (List<VerificationCheck> Checks, string? Unrecognized) Parse(string? text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return ([], null);
        }
        var parts = ClauseSplit.Split(text);
        var checks = new List<VerificationCheck>();
        foreach (var raw in parts)
        {
            var clause = TrimClause(raw);
            if (clause.Length == 0)
            {
                continue;
            }
            var lower = clause.ToLowerInvariant();

            if ((lower.Contains("console") || lower.Contains("控制台")) &&
                (lower.Contains("无错误") || lower.Contains("没有错误") || lower.Contains("clean") ||
                 lower.Contains("no error") || lower.Contains("无 ") || lower.EndsWith('无')))
            {
                checks.Add(new VerificationCheck { Kind = "console", Operator = "clean" });
                continue;
            }
            var m = UrlRe.Match(clause);
            if (m.Success)
            {
                var value = TrimValue(m.Groups[2].Value);
                if (value.Length > 0)
                {
                    checks.Add(new VerificationCheck { Kind = "url", Operator = TextOperator(m.Groups[1].Value), Value = value });
                    continue;
                }
            }
            m = HttpStatusRe.Match(clause);
            if (m.Success)
            {
                checks.Add(new VerificationCheck { Kind = "http", Operator = "equals", Value = m.Groups[1].Value });
                continue;
            }
            if (HttpAnyRe.IsMatch(clause) &&
                (lower.Contains("2xx") || lower.Contains("成功") || lower.Contains("success") || lower.Contains("ok")))
            {
                checks.Add(new VerificationCheck { Kind = "http", Operator = "success" });
                continue;
            }
            m = DomRe.Match(clause);
            if (m.Success)
            {
                var selector = m.Groups[1].Value.Trim();
                var op = m.Groups[2].Value.Equals("存在", StringComparison.OrdinalIgnoreCase) ||
                         m.Groups[2].Value.Equals("exists", StringComparison.OrdinalIgnoreCase)
                    ? "exists"
                    : "visible";
                if (selector.Length > 0)
                {
                    checks.Add(new VerificationCheck { Kind = "dom", Selector = selector, Operator = op });
                    continue;
                }
            }
            m = TextSelRe.Match(clause);
            if (m.Success)
            {
                var value = TrimValue(m.Groups[3].Value);
                if (value.Length > 0)
                {
                    checks.Add(new VerificationCheck
                    {
                        Kind = "text",
                        Selector = m.Groups[1].Value.Trim(),
                        Operator = TextOperator(m.Groups[2].Value),
                        Value = value,
                    });
                    continue;
                }
            }
            var textOps = new (string Marker, string Op)[]
            {
                ("不包含", "not_contains"), ("not contains", "not_contains"), ("does not contain", "not_contains"),
                ("等于", "equals"), ("equals", "equals"), ("==", "equals"),
                ("包含", "contains"), ("contains", "contains"), ("contain", "contains"), ("显示", "contains"), ("shows", "contains"),
            };
            var matched = false;
            foreach (var (marker, op) in textOps)
            {
                var idx = IndexFold(clause, marker);
                if (idx < 0)
                {
                    continue;
                }
                var value = TrimValue(clause[(idx + marker.Length)..]);
                if (value.Length == 0)
                {
                    continue;
                }
                checks.Add(new VerificationCheck { Kind = "text", Operator = op, Value = value });
                matched = true;
                break;
            }
            if (matched)
            {
                continue;
            }
            return ([], raw.Trim());
        }
        return (checks, null);
    }

    private static string TrimValue(string s)
    {
        s = s.Trim().TrimEnd('。', '.', '!', '！');
        var pairs = new (string Open, string Close)[]
        {
            ("\"", "\""), ("'", "'"), ("`", "`"), ("“", "”"), ("‘", "’"),
        };
        foreach (var (open, close) in pairs)
        {
            if (s.Length >= open.Length + close.Length && s.StartsWith(open, StringComparison.Ordinal) && s.EndsWith(close, StringComparison.Ordinal))
            {
                return s[open.Length..^close.Length].Trim();
            }
        }
        return s;
    }

    private static string TrimClause(string s)
    {
        s = s.Trim().Trim('，', ',', '。', '.');
        foreach (var prefix in PrefixesPage)
        {
            if (HasPrefixFold(s, prefix))
            {
                s = s[prefix.Length..].Trim().TrimStart(' ', ':', '：');
                break;
            }
        }
        foreach (var prefix in PrefixesModal)
        {
            if (HasPrefixFold(s, prefix))
            {
                s = s[prefix.Length..].Trim();
                break;
            }
        }
        return s.Trim();
    }

    private static bool HasPrefixFold(string s, string prefix) =>
        s.Length >= prefix.Length && s.AsSpan(0, prefix.Length).Equals(prefix, StringComparison.OrdinalIgnoreCase);

    private static int IndexFold(string s, string marker)
    {
        if (marker.Length == 0)
        {
            return 0;
        }
        for (var i = 0; i + marker.Length <= s.Length; i++)
        {
            if (s.AsSpan(i, marker.Length).Equals(marker, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private static string TextOperator(string op)
    {
        op = op.Trim().ToLowerInvariant();
        if (op.Contains("不包含") || op.Contains("not contain") || op.Contains("does not contain"))
        {
            return "not_contains";
        }
        if (op.Contains("等于") || op.Contains("equal") || op == "==")
        {
            return "equals";
        }
        return "contains";
    }
}
