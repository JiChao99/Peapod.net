using System.Net;
using System.Net.Sockets;
using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class NavigationWarning
{
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("host")] public string Host { get; set; } = string.Empty;
    [JsonPropertyName("reason")] public string Reason { get; set; } = string.Empty;
    [JsonPropertyName("message")] public string Message { get; set; } = "MCP navigation targets a local or private address; access is still allowed.";
}

/// <summary>MCP 导航到本机/私网地址时的只警告不阻断策略（对应 Go 版 mcp_navigation.go）。</summary>
public sealed class NavigationPolicy
{
    public static readonly NavigationPolicy Default = new(true, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    public bool WarnPrivate { get; }
    public HashSet<string> Allowlist { get; }

    public NavigationPolicy(bool warnPrivate, HashSet<string> allowlist)
    {
        WarnPrivate = warnPrivate;
        Allowlist = allowlist;
    }

    public static HashSet<string> NormalizeAllowlist(string? raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return set;
        }
        foreach (var part in raw.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var host = part.Trim().TrimEnd('.').Trim('[', ']').ToLowerInvariant();
            if (host.Length == 0 || host.IndexOfAny(['/', '?', '#', '@', '*']) >= 0)
            {
                continue;
            }
            if (IPAddress.TryParse(host, out var ip))
            {
                host = ip.ToString();
            }
            set.Add(host);
        }
        return set;
    }

    public NavigationWarning? ForUrl(string? raw)
    {
        if (!WarnPrivate || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            return null;
        }
        var host = uri.Host.TrimEnd('.').ToLowerInvariant();
        if (host.Length == 0)
        {
            return null;
        }
        var pct = host.IndexOf('%');
        if (pct >= 0)
        {
            host = host[..pct];
        }
        IPAddress? ip = null;
        if (IPAddress.TryParse(host, out var parsed))
        {
            ip = parsed;
            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }
            host = ip.ToString();
        }
        if (Allowlist.Contains(host))
        {
            return null;
        }
        var reason = Classify(host, ip);
        if (reason.Length == 0)
        {
            return null;
        }
        return new NavigationWarning { Url = raw, Host = host, Reason = reason };
    }

    private static string Classify(string host, IPAddress? ip)
    {
        if (ip is not null)
        {
            if (IPAddress.IsLoopback(ip))
            {
                return "loopback";
            }
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                var b = ip.GetAddressBytes();
                if (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168))
                {
                    return "private";
                }
                if (b[0] == 169 && b[1] == 254)
                {
                    return "link-local";
                }
                if (b[0] == 0)
                {
                    return "unspecified";
                }
                if (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255)
                {
                    return "broadcast";
                }
                if (b[0] is >= 224 and <= 239)
                {
                    return "multicast";
                }
                if (b[0] == 100 && b[1] is >= 64 and <= 127)
                {
                    return "shared-address";
                }
            }
            else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                var b = ip.GetAddressBytes();
                if (ip.IsIPv6LinkLocal)
                {
                    return "link-local";
                }
                if (ip.IsIPv6Multicast)
                {
                    return "multicast";
                }
                if (ip.Equals(IPAddress.IPv6Any))
                {
                    return "unspecified";
                }
                if ((b[0] & 0xFE) == 0xFC)
                {
                    return "private";
                }
            }
            return "";
        }
        if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return "localhost";
        }
        if (host == "local" || host.EndsWith(".local", StringComparison.Ordinal))
        {
            return "mdns";
        }
        return "";
    }
}
