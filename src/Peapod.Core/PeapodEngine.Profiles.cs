using System.Globalization;

namespace Peapod.Core;

public sealed partial class PeapodEngine
{
    public ProfileData CaptureProfile()
    {
        lock (_mu)
        {
            var pages = new List<ProfilePage>(Configs.Count);
            foreach (var cfg in Configs)
            {
                pages.Add(new ProfilePage
                {
                    Name = cfg.Name,
                    Url = cfg.Url,
                    Vars = cfg.Vars,
                    InjectJS = cfg.InjectJS,
                    ResW = cfg.ResW,
                    ResH = cfg.ResH,
                    Canvas = cfg.CanvasW > 0 ? new ProfileCanvasLayout { Width = cfg.CanvasW, X = cfg.CanvasX, Y = cfg.CanvasY } : null,
                });
            }
            return new ProfileData
            {
                Template = Template,
                ViewMode = ViewMode,
                UaPreset = UaPreset,
                UaCustom = UaCustom,
                ShareStorage = ShareStorage,
                PrimaryOnly = PrimaryOnly,
                Record = Record,
                Diagnostics = Diagnostics,
                SyncDelay = SyncDelay,
                Pages = pages,
            };
        }
    }

    /// <summary>把设置方案载入表单（不可信输入：校验页数、模式、UA 预设、分辨率与脚本大小）。</summary>
    public string? ApplyProfile(ProfileData p)
    {
        if (p.Pages.Count is < 1 or > 10)
        {
            return Tr("err.profilesPages");
        }
        var preset = UserAgents.Default;
        foreach (var candidate in UserAgents.Presets)
        {
            if (candidate.Key == p.UaPreset)
            {
                preset = candidate.Key;
                break;
            }
        }
        var viewMode = p.ViewMode is "mobile" or "free" ? p.ViewMode : "desktop";
        var configs = new List<PageConfig>(p.Pages.Count);
        lock (_mu)
        {
            foreach (var page in p.Pages)
            {
                if (System.Text.Encoding.UTF8.GetByteCount(page.InjectJS ?? string.Empty) > MaxInjectJSBytes)
                {
                    return Tr("err.injectTooLong", MaxInjectJSBytes);
                }
                ConfigSeq++;
                configs.Add(new PageConfig
                {
                    Id = "c" + ConfigSeq.ToString(CultureInfo.InvariantCulture),
                    Name = page.Name ?? string.Empty,
                    Url = page.Url ?? string.Empty,
                    Vars = page.Vars ?? string.Empty,
                    InjectJS = page.InjectJS ?? string.Empty,
                    ResW = ClampRes(page.ResW, ResW),
                    ResH = ClampRes(page.ResH, ResH),
                    CanvasX = Math.Max(0, page.Canvas?.X ?? 0),
                    CanvasY = Math.Max(0, page.Canvas?.Y ?? 0),
                    CanvasW = page.Canvas is { Width: > 0 } c ? Math.Clamp(c.Width, 240, 1280) : 0,
                });
            }
            Configs.Clear();
            Configs.AddRange(configs);
            Template = p.Template ?? string.Empty;
            ViewMode = viewMode;
            LastViewMode = viewMode;
            ResW = Configs[0].ResW;
            ResH = Configs[0].ResH;
            UaPreset = preset;
            UaCustom = p.UaCustom ?? string.Empty;
            ShareStorage = p.ShareStorage;
            PrimaryOnly = p.PrimaryOnly;
            Record = p.Record;
            Diagnostics = p.Diagnostics;
            SyncDelay = SyncDelayOptions.Contains(p.SyncDelay) ? p.SyncDelay : "100";
        }
        PushState();
        return null;
    }

    public string? SaveProfile(string name)
    {
        try
        {
            ProfileStore.Save(name, CaptureProfile());
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? LoadProfile(string name)
    {
        try
        {
            var data = ProfileStore.Load(name);
            return ApplyProfile(data);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>测试可覆盖最近任务存储目录；默认使用用户 Pictures/Peapod。</summary>
    internal string? RecentTaskRoot { get; set; }

    public List<RecentTask> RecentTasks() => RecentTaskStore.Load(RecentTaskRoot);

    public void RememberRecentTask()
    {
        try
        {
            var profile = CaptureProfile();
            var title = profile.Pages.Count > 0
                ? (string.IsNullOrWhiteSpace(profile.Pages[0].Name) ? DefaultPageName(profile.Pages[0].Url) : profile.Pages[0].Name.Trim())
                : string.Empty;
            StoreRecentTask(RecentTaskRoot, new RecentTask
            {
                Title = title,
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
                Profile = profile,
            });
        }
        catch
        {
            // 最近任务持久化失败不影响启动。
        }
    }

    /// <summary>MCP 启动的任务也写入最近任务（按解析后的请求而不是当前表单）。</summary>
    public void RememberRecentTaskFromRequest(StartRequest req)
    {
        try
        {
            if (req.Pages.Count is < 1 or > 10)
            {
                return;
            }
            var pages = new List<ProfilePage>(req.Pages.Count);
            foreach (var p in req.Pages)
            {
                pages.Add(new ProfilePage
                {
                    Name = p.Name,
                    Url = p.Url,
                    ResW = p.ResW,
                    ResH = p.ResH,
                });
            }
            var first = req.Pages[0];
            var title = string.IsNullOrWhiteSpace(first.Name) ? DefaultPageName(first.Url) : first.Name.Trim();
            var defaultUa = UserAgents.ForMode(req.ViewMode);
            var isCustomUa = !string.IsNullOrEmpty(req.UserAgent) &&
                             !string.Equals(req.UserAgent, defaultUa, StringComparison.Ordinal);
            var delay = req.SyncDelayMs.ToString(CultureInfo.InvariantCulture);
            if (!SyncDelayOptions.Contains(delay))
            {
                delay = "100";
            }
            StoreRecentTask(RecentTaskRoot, new RecentTask
            {
                Title = title,
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
                Profile = new ProfileData
                {
                    Template = string.Empty,
                    ViewMode = req.ViewMode,
                    UaPreset = isCustomUa ? UserAgents.Custom : UserAgents.Default,
                    UaCustom = isCustomUa ? req.UserAgent : string.Empty,
                    ShareStorage = req.ShareStorage,
                    PrimaryOnly = req.PrimaryOnly,
                    Record = req.Record,
                    Diagnostics = req.Diagnostics,
                    SyncDelay = delay,
                    Pages = pages,
                },
            });
        }
        catch
        {
            // 最近任务持久化失败不影响启动。
        }
    }

    private static void StoreRecentTask(string? root, RecentTask task)
    {
        var existing = RecentTaskStore.Load(root);
        var next = new List<RecentTask> { task };
        foreach (var old in existing)
        {
            if (next.Count >= RecentTaskStore.MaxTasks)
            {
                break;
            }
            if (RecentKey(old) != RecentKey(task))
            {
                next.Add(old);
            }
        }
        RecentTaskStore.Save(next, root);
    }

    private static string RecentKey(RecentTask task)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(task.Profile.Template);
        foreach (var page in task.Profile.Pages)
        {
            sb.Append('|').Append(page.Url).Append('|').Append(page.Vars);
        }
        return sb.ToString();
    }

    public string? ApplyRecentTask(RecentTask task) => ApplyProfile(task.Profile);
}
