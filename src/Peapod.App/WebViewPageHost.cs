using System.Text.Json;
using Peapod.Core;
using AwAUI.Imaging;
using AwAUI.WebView;

namespace Peapod;

/// <summary>
/// 一页被测页面的 WebView 宿主：把引擎的 IPageHost 能力接到 AwAUI.WebViewController 上，
/// 并负责页面加固（禁弹窗、禁权限、IPC 锁定到自己的 origin）与捕获预载脚本。
/// </summary>
public sealed class WebViewPageHost : IPageHost
{
    private readonly string _pageId;
    private string _origin;
    private readonly bool _isPrimary;
    private readonly Action<string, string, bool, string?, int?, int?>? _onNavCompleted;
    private readonly Action<string, string, bool>? _onNavStarted;
    private readonly Action<string>? _onDomReady;
    private readonly Action<string, string, string>? _onMessage;
    private readonly Action<string>? _onStateChanged;
    private readonly Action<string, string, string, string, string, string, string>? _onDialog;
    private readonly string? _profileDir;
    private bool _disposed;

    public WebViewPageHost(PageCreateRequest req,
        Action<string, string, bool, string?, int?, int?> onNavCompleted,
        Action<string> onDomReady,
        Action<string, string, string> onMessage,
        Action<string>? onStateChanged = null,
        Action<string, string, bool>? onNavStarted = null,
        Action<string, string, string, string, string, string, string>? onDialog = null,
        string lang = "zh")
    {
        _pageId = req.Page.Id;
        _origin = req.Origin;
        _isPrimary = req.Page.IsPrimary;
        _onNavCompleted = onNavCompleted;
        _onNavStarted = onNavStarted;
        _onDomReady = onDomReady;
        _onMessage = onMessage;
        _onStateChanged = onStateChanged;
        _onDialog = onDialog;

        var options = new WebViewCreationOptions
        {
            EnableDevTools = true,
            AllowJavaScript = true,
            AutoplayPolicy = WebViewAutoplayPolicy.AllowAll,
            MaxWebMessageBytes = 1 << 20,
        };
        if (!string.IsNullOrWhiteSpace(req.Request.UserAgent))
        {
            options.UserAgent = req.Request.UserAgent;
        }
        if (req.ShareStorage)
        {
            // 共享存储：所有页共用本任务专用的临时 profile（Cookie 与缓存互通），停止时由引擎删除。
            options.ProfileDirectory = !string.IsNullOrEmpty(req.ProfileDirectory)
                ? req.ProfileDirectory
                : Path.Combine(Path.GetTempPath(), "peapod-shared-" + Guid.NewGuid().ToString("N"));
        }
        else
        {
            // 每页独立的临时 profile：停任务时整目录删除，会话数据不留痕。
            _profileDir = Path.Combine(Path.GetTempPath(), "peapod-" + _pageId + "-" + Guid.NewGuid().ToString("N"));
            options.ProfileDirectory = _profileDir;
            options.IsIncognito = true;
        }
        if (_origin.Length > 0)
        {
            // 允许后端转发任意来源的消息，真正的 origin 锁由 AppServices 按页面当前地址逐条校验
            // （页面跳转到登录/重定向站点后仍可同步，同时阻止其它来源注入）。
            options.AllowedMessageOrigins.Add("*");
        }

        Controller = new WebViewController(options);
        Controller.AddPreloadScript(Scripts.CapturePreload(_pageId));
        if (!string.IsNullOrWhiteSpace(req.Page.InjectJS))
        {
            Controller.AddPreloadScript(Scripts.InjectedPreload(_pageId, req.Page.InjectJS));
        }
        if (req.Request.PrimaryOnly && !req.Page.IsPrimary)
        {
            Controller.AddPreloadScript(Scripts.PrimaryOnlyGuard(I18n.Tr(lang, "primaryOnly.guard")));
        }
        if (req.Request.Record)
        {
            Controller.AddPreloadScript(Scripts.DialogPreload(_pageId));
        }
        if (req.Request.Diagnostics)
        {
            Controller.AddPreloadScript(Scripts.DiagPreload());
        }

        // 导航在“提交前”就上报一次：主页面一旦开始导航，跟随页立即跟上（对齐 Go 版的 ContentLoading）。
        // 子框架导航不改页面状态，也不更新 IPC 的 origin 白名单。
        Controller.NavigationStarting += e =>
        {
            if (!e.IsMainFrame)
            {
                return;
            }
            _origin = Urls.OriginOf(e.Uri.ToString());
            _onNavStarted?.Invoke(_pageId, e.Uri.ToString(), e.IsRedirect);
        };

        Controller.NavigationCompleted += e =>
        {
            if (e.IsSuccess)
            {
                _origin = Urls.OriginOf(e.Uri.ToString());
            }
            if (!e.IsSuccess)
            {
                Console.Error.WriteLine(
                    $"[{_pageId}] nav failed {e.Uri}: {e.ErrorMessage} " +
                    $"(http={e.HttpStatusCode?.ToString() ?? "-"}, platformError={e.PlatformErrorCode?.ToString() ?? "-"})");
            }
            _onNavCompleted?.Invoke(_pageId, e.Uri.ToString(), e.IsSuccess, e.ErrorMessage, e.HttpStatusCode, e.PlatformErrorCode);
        };
        Controller.WebMessageReceived += e => _onMessage?.Invoke(_pageId, e.SourceOrigin, e.Message);
        Controller.InitializationFailed += e =>
            Console.Error.WriteLine($"[{_pageId}] webview init failed: {e.Reason} {e.Message}");
        Controller.StateChanged += e =>
        {
            if (e.CurrentState is WebViewState.Failed)
            {
                Console.Error.WriteLine(
                    $"[{_pageId}] webview failed: {Controller.FailureReason}" +
                    (string.IsNullOrEmpty(Controller.FailureMessage) ? string.Empty : $" — {Controller.FailureMessage}"));
            }
            _onStateChanged?.Invoke(_pageId);
            if (e.CurrentState == WebViewState.Ready)
            {
                _onDomReady?.Invoke(_pageId);
            }
        };
        // 弹窗与权限提示一律拒绝：外站链接不拖走跟随页，页面也不能悄悄申请设备权限。
        Controller.NewWindowRequested += e => e.Handled = true;
        Controller.PermissionRequested += e => e.Decision = WebPermissionDecision.Deny;
        Controller.ScriptDialogRequested += e =>
        {
            var kind = e.Kind switch
            {
                WebScriptDialogKind.Alert => "alert",
                WebScriptDialogKind.Confirm => "confirm",
                WebScriptDialogKind.Prompt => "prompt",
                WebScriptDialogKind.BeforeUnload => "beforeunload",
                _ => "alert",
            };
            var origin = !string.IsNullOrEmpty(e.Origin) ? e.Origin : _origin;
            _onDialog?.Invoke(_pageId, kind, string.Empty, e.Message ?? string.Empty, string.Empty, e.DefaultPromptText ?? string.Empty, origin);
            if (!_isPrimary)
            {
                // 跟随页上的原生弹窗不阻塞同步/回放：自动确认，prompt 返回默认值（仍记录文本）。
                e.Handled = true;
                e.Accepted = true;
                if (e.Kind == WebScriptDialogKind.Prompt)
                {
                    e.ResultText = e.DefaultPromptText ?? string.Empty;
                }
            }
        };
    }

    public WebViewController Controller { get; }

    /// <summary>原生快照不可用时的屏幕区域抓取兜底（见 PlatformCapture）。</summary>
    public Func<Task<byte[]?>>? CaptureOverride { get; set; }

    public Uri? InitialUri { get; init; }


    public void LoadUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            OnUi(() => Controller.Navigate(uri));
        }
    }

    public void Reload() => OnUi(() => Controller.Reload());

    /// <summary>WebKitGTK 对象有线程亲和性：所有控制器调用都回到 UI 线程执行。</summary>
    private static void OnUi(Action action)
    {
        var dispatcher = AppServices.UiDispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }
        dispatcher.Post(action);
    }

    private static async Task<T> OnUiAsync<T>(Func<Task<T>> action, TimeSpan timeout)
    {
        var dispatcher = AppServices.UiDispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return await action().ConfigureAwait(false);
        }
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            _ = Run();
            async Task Run()
            {
                try
                {
                    tcs.TrySetResult(await action().ConfigureAwait(false));
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }
        });
        return await tcs.Task.WaitAsync(timeout).ConfigureAwait(false);
    }

    public Task<JsonElement?> EvalAsync(string script, TimeSpan timeout) =>
        OnUiAsync(() => EvalCoreAsync(script), timeout);

    private async Task<JsonElement?> EvalCoreAsync(string script)
    {
        // WebKitGTK 在页面刚就绪时的首次求值偶发失败（GError 未透出细节）；
        // 重试一次即可覆盖这类瞬时错误，仍失败则原样抛出。
        WebScriptResult result;
        for (var attempt = 0; ; attempt++)
        {
            result = await Controller.EvaluateScriptAsync(script).ConfigureAwait(false);
            if (result.Succeeded || attempt >= 1)
            {
                break;
            }
            await Task.Delay(250).ConfigureAwait(false);
        }
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(result.ErrorMessage ?? "script evaluation failed");
        }
        var json = result.JsonResult;
        if (string.IsNullOrWhiteSpace(json) || json == "undefined")
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            // 脚本返回了非 JSON（例如 undefined/字符串），按无结果处理。
            return null;
        }
    }

    public async Task<byte[]?> CaptureAsync(CancellationToken ct)
    {
        // 优先使用 AwAUI 0.2.16+ 的原生 WebView 快照（Win32 WebView2 / Linux WebKitGTK / macOS WKWebView）：
        // 不依赖窗口可见或被遮挡，也不会抓到叠在上面的其他窗口。失败时再退回屏幕区域抓取。
        try
        {
            if ((Controller.Capabilities & WebViewCapabilities.SnapshotCapture) != 0)
            {
                using var bitmap = await Controller.CaptureSnapshotAsync(ct).ConfigureAwait(false);
                if (bitmap is not null)
                {
                    return PngCodec.Encode(bitmap);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{_pageId}] native snapshot failed: {ex.Message}");
        }

        if (CaptureOverride is { } capture)
        {
            return await capture().ConfigureAwait(false);
        }
        return null;
    }

    public Task ClearSessionAsync() =>
        OnUiAsync(async () =>
        {
            try
            {
                await Controller.ClearBrowsingDataAsync(WebViewBrowsingDataKinds.All).ConfigureAwait(false);
            }
            catch
            {
                // 部分后端不支持按类清除；随后的 profile 目录删除兜底。
            }
            return true;
        }, TimeSpan.FromSeconds(10));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        try
        {
            // 释放原生 WebView 也必须在 UI 线程（WebKitGTK 对象线程亲和），否则会 SIGSEGV。
            var dispatcher = AppServices.UiDispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
            {
                var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dispatcher.Post(() =>
                {
                    try
                    {
                        Controller.Dispose();
                    }
                    finally
                    {
                        done.TrySetResult();
                    }
                });
                done.Task.Wait(TimeSpan.FromSeconds(5));
            }
            else
            {
                Controller.Dispose();
            }
        }
        catch
        {
            // 已释放。
        }
        if (_profileDir is not null)
        {
            // WebKit 子进程退出需要一点时间；立即删掉 profile 目录会让它们崩掉，
            // 因此放到后台并带重试（最多 ~5s），失败就交给系统回收临时目录。
            var dir = _profileDir;
            _ = Task.Run(async () =>
            {
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    try
                    {
                        if (Directory.Exists(dir))
                        {
                            Directory.Delete(dir, recursive: true);
                        }
                        return;
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return;
                    }
                    await Task.Delay(500).ConfigureAwait(false);
                }
            });
        }
    }
}
