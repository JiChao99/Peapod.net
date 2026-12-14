namespace Peapod.Core;

/// <summary>
/// 设备模拟用的 User-Agent 预设。只改变 UA 字符串，不改变渲染引擎
/// （引擎仍是平台 webview：WebView2 / WKWebView / WebKitGTK）。
/// 对应 Go 版 ua.go。
/// </summary>
public static class UserAgents
{
    public const string Default = "default"; // 跟随视图模式：mobile → mobileUA，desktop → 引擎默认
    public const string Custom = "custom";   // 用户自填；留空时回落到视图模式
    public const string MobileUA =
        "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";

    /// <summary>面板下拉框里的内置选项顺序；标签在 i18n 目录 "ui.ua.&lt;key&gt;"。</summary>
    public static readonly (string Key, string Ua)[] Presets =
    [
        (Default, ""),
        ("iphone", MobileUA),
        ("ipad", "Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1"),
        ("android", "Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Mobile Safari/537.36"),
        // 平板 UA 省略 "Mobile" 标记，站点据此区分手机与平板。
        ("androidTablet", "Mozilla/5.0 (Linux; Android 15; SM-X710) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36"),
        ("chrome", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36"),
        ("edge", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36 Edg/142.0.0.0"),
        ("firefox", "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:145.0) Gecko/20100101 Firefox/145.0"),
        ("safari", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15"),
        (Custom, ""),
    ];

    /// <summary>未显式选择 UA 时的隐式默认：移动任务伪装 iPhone Safari，桌面任务保持引擎 UA。</summary>
    public static string ForMode(string viewMode) => viewMode == "mobile" ? MobileUA : string.Empty;

    /// <summary>把预设、自定义文本与视图模式映射为页面创建时应用的 UA；空串表示引擎默认。</summary>
    public static string Resolve(string? preset, string? custom, string viewMode)
    {
        switch (preset)
        {
            case Custom:
                if (!string.IsNullOrWhiteSpace(custom))
                {
                    return custom.Trim();
                }
                break;
            case null or Default:
                break;
            default:
                foreach (var (key, ua) in Presets)
                {
                    if (key == preset)
                    {
                        return ua;
                    }
                }
                break;
        }
        return ForMode(viewMode);
    }
}
