using System.Globalization;

namespace Peapod.Core;

/// <summary>
/// URL 策略：只接受 http/https、必须有主机名、拒绝内嵌凭据，并提供变体基址（origin）归一化。
/// 对应 Go 版 app.go 的 validateURL / originOf。
/// </summary>
public static class Urls
{
    public const int MaxUrlLength = 8192;

    /// <summary>校验用户输入的 URL，返回本地化错误文本；null 表示通过。</summary>
    public static string? Validate(string? raw, string lang)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return I18n.Tr(lang, "err.urlInvalid");
        }
        var trimmed = raw.Trim(' ');
        if (trimmed.Length > MaxUrlLength || trimmed.Contains('\\'))
        {
            return I18n.Tr(lang, "err.urlInvalid");
        }
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                return I18n.Tr(lang, "err.urlInvalid");
            }
        }
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            uri.Scheme.Length == 0)
        {
            return I18n.Tr(lang, "err.urlInvalid");
        }
        if (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            return I18n.Tr(lang, "err.urlScheme");
        }
        if (string.IsNullOrEmpty(uri.Host))
        {
            return I18n.Tr(lang, "err.urlHost");
        }
        if (uri.UserInfo.Length > 0)
        {
            return I18n.Tr(lang, "err.urlCreds");
        }
        // .NET 对 %zz 这类非法转义有时会容忍，显式要求整串形态合法。
        if (!Uri.IsWellFormedUriString(trimmed, UriKind.Absolute))
        {
            return I18n.Tr(lang, "err.urlInvalid");
        }
        return null;
    }

    /// <summary>
    /// 返回用作变体基址的 scheme://host[:port] 前缀。按浏览器报告 origin 的方式归一化
    /// （主机小写、去掉默认端口），使配置的 https://EXAMPLE.com:443 与导航后报告的 URL 一致。
    /// </summary>
    public static string OriginOf(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var u))
        {
            return raw;
        }
        var host = u.Host.ToLowerInvariant();
        if (host.Contains(':'))
        {
            host = "[" + host + "]";
        }
        var port = u.IsDefaultPort ? string.Empty : u.Port.ToString(CultureInfo.InvariantCulture);
        var scheme = u.Scheme.ToLowerInvariant();
        if (port.Length == 0 ||
            (scheme == "http" && port == "80") ||
            (scheme == "https" && port == "443"))
        {
            return scheme + "://" + host;
        }
        return scheme + "://" + host + ":" + port;
    }
}
