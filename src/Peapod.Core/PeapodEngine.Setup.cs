using System.Globalization;
using System.Text;

namespace Peapod.Core;

public sealed partial class PeapodEngine
{
    // ---------------------------------------------------------------- 批量添加 / 复制页面

    public static List<string> ParseUrlLines(string? raw)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(raw))
        {
            return lines;
        }
        foreach (var line in raw.Replace("\r\n", "\n").Split('\n'))
        {
            var s = line.Trim();
            if (s.Length > 0)
            {
                lines.Add(s);
            }
        }
        return lines;
    }

    private static readonly HashSet<string> CommonLocaleCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "af","am","ar","az","be","bg","bn","bs","ca","cs","cy","da","de","el","en","es","et","eu",
        "fa","fi","fil","fr","ga","gl","gu","ha","he","hi","hr","hu","hy","id","ig","is","it","ja",
        "ka","kk","km","kn","ko","ky","lo","lt","lv","mk","ml","mn","mr","ms","mt","my","nb","ne",
        "nl","no","pa","pl","pt","ro","ru","rw","si","sk","sl","so","sq","sr","sv","sw","ta","te",
        "th","tl","tr","uk","ur","uz","vi","xh","yo","zh","zu",
    };

    public static bool LooksLikeLocale(string? segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return false;
        }
        var parts = segment.Split('-');
        if (parts.Length is < 1 or > 2 || !CommonLocaleCodes.Contains(parts[0]))
        {
            return false;
        }
        if (parts.Length == 1)
        {
            return true;
        }
        var region = parts[1];
        if (region.Length is < 2 or > 4)
        {
            return false;
        }
        foreach (var ch in region)
        {
            if (!char.IsAsciiLetterOrDigit(ch))
            {
                return false;
            }
        }
        return true;
    }

    public static string DefaultPageName(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return text;
        }
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 0 && LooksLikeLocale(segments[0]))
        {
            return segments[0];
        }
        var name = uri.Host;
        var path = uri.AbsolutePath.Trim('/');
        if (path.Length > 0)
        {
            name += "/" + path;
        }
        return name;
    }

    private static string UniqueName(string baseName, HashSet<string> used)
    {
        if (used.Add(baseName))
        {
            return baseName;
        }
        for (var i = 2; ; i++)
        {
            var candidate = baseName + "-" + i.ToString(CultureInfo.InvariantCulture);
            if (used.Add(candidate))
            {
                return candidate;
            }
        }
    }

    private bool ConfigsAreBlankDefaultsLocked()
    {
        if (Configs.Count == 0)
        {
            return true;
        }
        foreach (var cfg in Configs)
        {
            if (!string.IsNullOrWhiteSpace(cfg.Name) || !string.IsNullOrWhiteSpace(cfg.Url) ||
                !string.IsNullOrWhiteSpace(cfg.Vars) || !string.IsNullOrWhiteSpace(cfg.InjectJS) ||
                cfg.ResW != ResW || cfg.ResH != ResH)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// 把粘贴的 URL 列表生成设置行（全有或全无）：空白默认行会被替换，否则追加，最多 10 页。
    /// 自动命名优先取首段 locale，否则取 host/path，并自动加数字后缀去重。
    /// </summary>
    public (int Added, string? Error) BulkAddUrls(string raw)
    {
        lock (_mu)
        {
            if (!string.IsNullOrWhiteSpace(Template))
            {
                return (0, Tr("err.bulkPlain"));
            }
            var lines = ParseUrlLines(raw);
            if (lines.Count == 0)
            {
                return (0, Tr("err.bulkEmpty"));
            }
            var replace = ConfigsAreBlankDefaultsLocked();
            var existing = replace ? 0 : Configs.Count;
            if (existing + lines.Count > 10)
            {
                return (0, Tr("err.bulkTooMany", lines.Count, existing));
            }
            for (var i = 0; i < lines.Count; i++)
            {
                var err = Urls.Validate(lines[i], CurrentLang);
                if (err is not null)
                {
                    return (0, Tr("err.bulkURL", i + 1, err));
                }
            }
            var used = new HashSet<string>(StringComparer.Ordinal);
            if (!replace)
            {
                foreach (var cfg in Configs)
                {
                    if (!string.IsNullOrWhiteSpace(cfg.Name))
                    {
                        used.Add(cfg.Name.Trim());
                    }
                }
            }
            var names = new List<string>(lines.Count);
            foreach (var line in lines)
            {
                names.Add(UniqueName(DefaultPageName(line), used));
            }
            if (replace)
            {
                Configs.Clear();
            }
            for (var i = 0; i < lines.Count; i++)
            {
                ConfigSeq++;
                Configs.Add(new PageConfig
                {
                    Id = "c" + ConfigSeq.ToString(CultureInfo.InvariantCulture),
                    Name = names[i],
                    Url = lines[i],
                    ResW = ResW,
                    ResH = ResH,
                });
            }
            return (lines.Count, null);
        }
    }

    /// <summary>复制一行设置并插到源行之后；副本名称加“副本”后缀，最多 10 页。</summary>
    public bool DuplicatePage(string id)
    {
        lock (_mu)
        {
            if (Configs.Count >= 10)
            {
                return false;
            }
            var idx = Configs.FindIndex(c => c.Id == id);
            if (idx < 0)
            {
                return false;
            }
            var src = Configs[idx];
            ConfigSeq++;
            var clone = new PageConfig
            {
                Id = "c" + ConfigSeq.ToString(CultureInfo.InvariantCulture),
                Name = string.IsNullOrWhiteSpace(src.Name) ? src.Name : Tr("ui.page.copyName", src.Name.Trim()),
                Url = src.Url,
                Vars = src.Vars,
                ResW = src.ResW,
                ResH = src.ResH,
                InjectJS = src.InjectJS,
            };
            Configs.Insert(idx + 1, clone);
            return true;
        }
    }

    // ---------------------------------------------------------------- 自由画布布局

    private const double CanvasMargin = 24;
    private const double CanvasDefaultWidth = 420;
    public const double CanvasMinWidth = 240;
    public const double CanvasMaxWidth = 1280;
    public const double CanvasHeaderHeight = 40;
    public const double CanvasMaxCoord = 20_000;

    private static List<(double X, double Y, double W)> CanvasDefaultLayouts(StartRequest req)
    {
        var result = new List<(double, double, double)>(req.Pages.Count);
        var cols = req.Pages.Count <= 1 ? 1 : req.Pages.Count <= 4 ? 2 : 3;
        for (var i = 0; i < req.Pages.Count; i++)
        {
            var rp = req.Pages[i];
            if (req.ViewMode == "free" && rp.CanvasW > 0)
            {
                result.Add((Math.Max(0, rp.CanvasX), Math.Max(0, rp.CanvasY), Math.Clamp(rp.CanvasW, CanvasMinWidth, CanvasMaxWidth)));
                continue;
            }
            var col = i % cols;
            var row = i / cols;
            var w = CanvasDefaultWidth;
            var h = w * rp.ResH / Math.Max(1, rp.ResW) + CanvasHeaderHeight;
            var x = CanvasMargin + col * (w + CanvasMargin);
            var y = CanvasMargin + row * (h + CanvasMargin);
            result.Add((x, y, w));
        }
        return result;
    }

    public void SetCanvasLayout(string pageId, double x, double y, double w)
    {
        lock (_mu)
        {
            if (!_pages.TryGetValue(pageId, out var p) || p.Closed)
            {
                return;
            }
            p.CanvasX = Math.Clamp(x, 0, CanvasMaxCoord);
            p.CanvasY = Math.Clamp(y, 0, CanvasMaxCoord);
            p.CanvasW = Math.Clamp(w, CanvasMinWidth, CanvasMaxWidth);
            var idx = _order.IndexOf(pageId);
            if (idx >= 0 && idx < Configs.Count)
            {
                Configs[idx].CanvasX = p.CanvasX;
                Configs[idx].CanvasY = p.CanvasY;
                Configs[idx].CanvasW = p.CanvasW;
            }
        }
        PushState();
    }

    public void FitCanvasLayout(double availableWidth, double availableHeight)
    {
        lock (_mu)
        {
            var pages = _order.Select(id => _pages.GetValueOrDefault(id)).Where(p => p is not null && !p.Closed).Cast<PageRecord>().ToList();
            if (pages.Count == 0)
            {
                return;
            }
            double minX = pages.Min(p => p.CanvasX), minY = pages.Min(p => p.CanvasY);
            double maxX = pages.Max(p => p.CanvasX + p.CanvasW);
            double maxY = pages.Max(p => p.CanvasY + p.CanvasW * p.ResH / Math.Max(1, p.ResW) + CanvasHeaderHeight);
            var contentW = Math.Max(1, maxX - minX);
            var contentH = Math.Max(1, maxY - minY);
            var scale = Math.Min(availableWidth / contentW, availableHeight / contentH);
            scale = Math.Clamp(scale, 0.2, 1.0);
            foreach (var p in pages)
            {
                p.CanvasX = Math.Clamp((p.CanvasX - minX) * scale + CanvasMargin, 0, CanvasMaxCoord);
                p.CanvasY = Math.Clamp((p.CanvasY - minY) * scale + CanvasMargin, 0, CanvasMaxCoord);
                p.CanvasW = Math.Clamp(p.CanvasW * scale, CanvasMinWidth, CanvasMaxWidth);
                var idx = _order.IndexOf(p.Id);
                if (idx >= 0 && idx < Configs.Count)
                {
                    Configs[idx].CanvasX = p.CanvasX;
                    Configs[idx].CanvasY = p.CanvasY;
                    Configs[idx].CanvasW = p.CanvasW;
                }
            }
        }
        PushState();
    }

    // ---------------------------------------------------------------- 注入脚本事件

    private readonly Dictionary<string, (double Tokens, DateTime At)> _injectTokens = new(StringComparer.Ordinal);

    /// <summary>记录注入脚本通过 window.peapod.emit 上报的事件（每页限流、环形缓冲 50 条）。</summary>
    public string? InjectedEvent(string callerPageId, string origin, string expectedOrigin, string name, string payload)
    {
        lock (_mu)
        {
            if (_status is not ("starting" or "running"))
            {
                return null;
            }
            if (!_pages.TryGetValue(callerPageId, out var p) || p.Closed)
            {
                return "forbidden";
            }
            if (expectedOrigin.Length > 0 && !string.Equals(origin, expectedOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return "forbidden";
            }
            var now = DateTime.UtcNow;
            if (!_injectTokens.TryGetValue(callerPageId, out var bucket))
            {
                bucket = (50, now);
            }
            else
            {
                var elapsed = (now - bucket.At).TotalSeconds;
                bucket = (Math.Min(50, bucket.Tokens + elapsed * 20), now);
            }
            if (bucket.Tokens < 1)
            {
                _injectTokens[callerPageId] = bucket;
                return "injected event rate limit exceeded";
            }
            _injectTokens[callerPageId] = (bucket.Tokens - 1, now);
            var clippedName = ClipUtf8(string.IsNullOrWhiteSpace(name) ? "event" : name.Trim(), 64);
            var clippedPayload = ClipUtf8(payload ?? string.Empty, 4000);
            p.InjectedEvents.Add(new InjectedEvent(
                now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
                clippedName, clippedPayload));
            if (p.InjectedEvents.Count > 50)
            {
                p.InjectedEvents.RemoveRange(0, p.InjectedEvents.Count - 50);
            }
            return null;
        }
    }

    /// <summary>记录页面弹窗（DOM 弹窗/提示或原生 alert/confirm/prompt）到当前录制。</summary>
    public void HandleDialog(string callerPageId, string origin, string expectedOrigin,
        string kind, string role, string text, string selector, string value)
    {
        lock (_mu)
        {
            if (_status is not ("starting" or "running"))
            {
                return;
            }
            if (!_pages.TryGetValue(callerPageId, out var p) || p.Closed)
            {
                return;
            }
            if (expectedOrigin.Length > 0 && !string.Equals(origin, expectedOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            var r = _rec;
            if (r is null)
            {
                return;
            }
            r.RecordDialog(p,
                ClipUtf8((kind ?? string.Empty).Trim().ToLowerInvariant(), 32),
                ClipUtf8((role ?? string.Empty).Trim().ToLowerInvariant(), 64),
                ClipUtf8(text ?? string.Empty, 4000),
                ClipUtf8(selector ?? string.Empty, 512),
                ClipUtf8(value ?? string.Empty, 200));
        }
    }

    internal async Task<(byte[]? Png, string? Error)> CaptureDialogAsync(string taskId, string pageId, TimeSpan timeout)
    {
        PageRecord? page;
        lock (_mu)
        {
            if (_taskId != taskId || _status is not ("running" or "starting"))
            {
                return (null, "page is no longer running");
            }
            page = _pages.GetValueOrDefault(pageId);
            if (page is null || page.Closed)
            {
                return (null, "page is no longer running");
            }
        }
        var flight = JoinCaptureFlight(page);
        var (png, err) = await WaitCaptureAsync(flight, timeout).ConfigureAwait(false);
        return (png, err?.Message);
    }

    private static string ClipUtf8(string value, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }
        var bytes = Encoding.UTF8.GetBytes(value);
        return Encoding.UTF8.GetString(bytes, 0, maxBytes);
    }
}
