using AwA.Arc;
using AwAUI;
using AwAUI.Threading;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>
/// 应用服务集合：引擎、平台宿主工厂、MCP 端点与主窗口引用。
/// 引擎与 UI 解耦，这里负责把 WebView 平台能力接进引擎。
/// </summary>
public sealed class AppServices : IDisposable
{
    public static AppServices? Instance { get; private set; }

    public AppServices()
    {
        Engine = new PeapodEngine();
        Engine.PageFactory = CreatePageAsync;
        Engine.CaptureFn = CapturePageAsync;
        _origins = new Dictionary<string, string>(StringComparer.Ordinal);
        Mcp = McpServer.Start(Engine, msg => Console.Error.WriteLine(msg));
        Instance = this;
    }

    /// <summary>UI 线程调度器：WebKitGTK 对象有线程亲和性，脚本求值/导航必须回到 UI 线程。</summary>
    public static IDispatcher? UiDispatcher { get; set; }

    public PeapodEngine Engine { get; }
    public McpServer? Mcp { get; }
    public Window? Window { get; set; }

    private readonly Dictionary<string, string> _origins;

    private async Task<IPageHost> CreatePageAsync(PageCreateRequest req)
    {
        var host = new WebViewPageHost(req,
            onNavCompleted: (id, url, ok, err, status, platformError) =>
            {
                if (ok)
                {
                    UpdateOrigin(id, url);
                }
                Engine.HandleNavigationCompleted(id, url, ok, err, status, platformError);
            },
            onDomReady: id => Engine.HandleDomReady(id),
            onMessage: (id, origin, message) => OnGuestMessage(id, origin, message),
            onNavStarted: (id, url, isRedirect) =>
            {
                UpdateOrigin(id, url);
                Engine.HandleNavigationStarted(id, url, isRedirect);
            },
            onDialog: (id, kind, role, text, selector, value, origin) => OnGuestDialog(id, origin, kind, role, text, selector, value),
            lang: Engine.CurrentLang)
        {
            InitialUri = Uri.TryCreate(req.Page.Url, UriKind.Absolute, out var initial) ? initial : null,
        };
        lock (_origins)
        {
            _origins[req.Page.Id] = req.Origin;
        }
        host.CaptureOverride = () => PlatformCapture.CapturePageAsync(req.Page);
        return host;
    }

    private void UpdateOrigin(string pageId, string url)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            return;
        }
        var origin = Urls.OriginOf(url);
        if (origin.Length == 0)
        {
            return;
        }
        lock (_origins)
        {
            _origins[pageId] = origin;
        }
    }

    /// <summary>访客页面通过 window.awaui.postMessage 上报的捕获操作。</summary>
    private void OnGuestMessage(string pageId, string origin, string message)
    {
        string expected;
        lock (_origins)
        {
            expected = _origins.GetValueOrDefault(pageId) ?? string.Empty;
        }
        if (expected.Length == 0)
        {
            return;
        }
        CapturePayload? payload;
        try
        {
            payload = System.Text.Json.JsonSerializer.Deserialize<CapturePayload>(message, Json.Options);
        }
        catch (Exception)
        {
            // 页面内容不可信：畸形或异常消息一律忽略，不能影响宿主。
            return;
        }
        if (payload is null)
        {
            return;
        }
        if (string.Equals(payload.Type, "injectedEvent", StringComparison.Ordinal))
        {
            var err = Engine.InjectedEvent(pageId, origin, expected, payload.Name ?? string.Empty, payload.Payload ?? string.Empty);
            if (err is not null && err != "injected event rate limit exceeded")
            {
                Console.Error.WriteLine($"[{pageId}] injected event rejected: {err}");
            }
            return;
        }
        if (string.Equals(payload.Type, "dialog", StringComparison.Ordinal))
        {
            OnGuestDialog(pageId, origin, payload.Kind ?? "dialog", payload.Role ?? string.Empty, payload.Text ?? string.Empty, payload.Selector ?? string.Empty, payload.Value ?? string.Empty);
            return;
        }
        if (payload.Operation is null)
        {
            return;
        }
        Engine.CaptureFromGuest(payload.PageId ?? pageId, origin, expected, payload.Operation);
    }

    private void OnGuestDialog(string pageId, string origin, string kind, string role, string text, string selector, string value)
    {
        string expected;
        lock (_origins)
        {
            expected = _origins.GetValueOrDefault(pageId) ?? string.Empty;
        }
        if (expected.Length == 0)
        {
            return;
        }
        Engine.HandleDialog(pageId, origin, expected, kind, role, text, selector, value);
    }

    private Task<byte[]?> CapturePageAsync(PageRecord page) =>
        page.Host is { } host
            ? host.CaptureAsync(CancellationToken.None)
            : Task.FromResult<byte[]?>(null);

    public void Dispose()
    {
        Mcp?.Dispose();
        Instance = null;
    }
}

/// <summary>访客页面上报的载荷：{pageId, operation} 或注入脚本事件 {type, pageId, name, payload}。</summary>
public sealed class CapturePayload
{
    public string? Type { get; set; }
    public string? PageId { get; set; }
    public Operation? Operation { get; set; }
    public string? Name { get; set; }
    public string? Payload { get; set; }
    public string? Kind { get; set; }
    public string? Role { get; set; }
    public string? Text { get; set; }
    public string? Selector { get; set; }
    public string? Value { get; set; }
}
