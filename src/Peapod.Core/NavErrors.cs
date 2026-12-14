using System.Runtime.InteropServices;
using System.Globalization;

namespace Peapod.Core;

/// <summary>
/// 导航失败的稳定错误名归一化与同文档导航判定。对应 Go 版 navstatus.go。
/// 各平台原始错误码不同（WebView2 COREWEBVIEW2_WEB_ERROR_STATUS / NSError.code / WebKit GError.code），
/// 这里按平台映射为稳定标签，原始码始终保留在 <see cref="NavFailure.Code"/>。
/// </summary>
/// <summary>一次失败的导航，暴露给面板与 peapod_status。</summary>
public sealed record NavFailure(string Url, int Code, string Name, string Description);

public static class NavErrors
{
    /// <summary>COREWEBVIEW2_WEB_ERROR_STATUS → 稳定标签（mygo 已过滤 OPERATION_CANCELED=14）。</summary>
    public static string WebErrorName(int code) => code switch
    {
        0 => "UNKNOWN",
        1 => "CERT_COMMON_NAME_INCORRECT",
        2 => "CERT_EXPIRED",
        3 => "CLIENT_CERT_ERROR",
        4 => "CERT_REVOKED",
        5 => "CERT_INVALID",
        6 => "SERVER_UNREACHABLE",
        7 => "TIMEOUT",
        8 => "HTTP_INVALID_SERVER_RESPONSE",
        9 => "CONNECTION_ABORTED",
        10 => "CONNECTION_RESET",
        11 => "DISCONNECTED",
        12 => "CANNOT_CONNECT",
        13 => "NAME_NOT_RESOLVED",
        14 => "OPERATION_CANCELED",
        15 => "REDIRECT_FAILED",
        16 => "UNEXPECTED_ERROR",
        17 => "AUTH_CREDENTIALS_REQUIRED",
        18 => "PROXY_AUTH_REQUIRED",
        _ => "WEB_ERROR_" + code.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>按运行平台选择映射表。</summary>
    public static string NavErrorName(int code)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return NsErrorName(code);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return WebkitErrorName(code);
        return WebErrorName(code);
    }

    /// <summary>macOS NSError.code (NSURLErrorDomain) → 同一套稳定标签。</summary>
    public static string NsErrorName(int code) => code switch
    {
        -1 => "UNKNOWN",
        -999 => "OPERATION_CANCELED",
        -1001 => "TIMEOUT",
        -1003 or -1006 => "NAME_NOT_RESOLVED",
        -1004 => "CANNOT_CONNECT",
        -1005 => "CONNECTION_ABORTED",
        -1008 => "SERVER_UNREACHABLE",
        -1009 or -1018 or -1019 or -1020 => "DISCONNECTED",
        -1007 or -1010 => "REDIRECT_FAILED",
        -1011 or -1014 or -1015 or -1016 or -1017 => "HTTP_INVALID_SERVER_RESPONSE",
        -1012 or -1013 => "AUTH_CREDENTIALS_REQUIRED",
        -1200 or -1202 or -1203 or -1205 => "CERT_INVALID",
        -1201 or -1204 => "CERT_EXPIRED",
        -1206 or -1207 => "CLIENT_CERT_ERROR",
        _ => "NS_ERROR_" + code.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// Linux WebKit GError.code → 稳定标签。WebKitGTK 对 DNS/连接/TLS 错误一律报 FAILED(300)，
    /// 仅凭码无法区分，详情放 Description，原始码保留在 Code。
    /// </summary>
    public static string WebkitErrorName(int code) => code switch
    {
        300 or 100 => "LOAD_FAILED",
        301 => "CONNECTION_ABORTED",
        302 => "UNKNOWN_PROTOCOL",
        303 or 103 => "OPERATION_CANCELED",
        304 => "FILE_DOES_NOT_EXIST",
        101 => "CANNOT_SHOW_MIME_TYPE",
        102 => "CANNOT_SHOW_URI",
        104 => "CANNOT_USE_URI",
        _ => "WEBKIT_ERROR_" + code.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>两个 URL 是否只差片段（同文档移动）。这类导航在部分平台不产生新文档回调。</summary>
    public static bool SameDocumentUrl(string a, string b)
    {
        if (!Uri.TryCreate(a, UriKind.Absolute, out var ua) || !Uri.TryCreate(b, UriKind.Absolute, out var ub))
        {
            return false;
        }
        var sa = ua.GetComponents(UriComponents.SchemeAndServer | UriComponents.PathAndQuery, UriFormat.UriEscaped);
        var sb = ub.GetComponents(UriComponents.SchemeAndServer | UriComponents.PathAndQuery, UriFormat.UriEscaped);
        return string.Equals(sa, sb, StringComparison.Ordinal);
    }
}
