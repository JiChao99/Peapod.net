using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class FollowTests
{
    [Theory]
    [InlineData("https://a.com", "https://b.com", "https://a.com/step2?x=1#top", "https://b.com/step2?x=1#top")]
    [InlineData("https://a.com", "https://b.com", "https://a.com", "https://b.com")]
    [InlineData("https://a.com", "https://b.com", "https://a.com?q=1", "https://b.com?q=1")]
    [InlineData("https://a.com", "https://b.com", "https://a.com#frag", "https://b.com#frag")]
    [InlineData("http://a.com:8080", "http://b.com:9090", "http://a.com:8080/x", "http://b.com:9090/x")]
    // 同域名、不同路径前缀（模板式基址）。
    [InlineData("https://x.com/en", "https://x.com/de", "https://x.com/en/shop?x=1", "https://x.com/de/shop?x=1")]
    [InlineData("https://x.com/en", "https://x.com/de", "https://x.com/en", "https://x.com/de")]
    // 落在主页面变体空间之外：不跟随。
    [InlineData("https://a.com", "https://b.com", "https://elsewhere.com/x", "")]
    [InlineData("https://a.com", "https://b.com", "https://a.com.evil.com/x", "")]
    [InlineData("https://x.com/en", "https://x.com/de", "https://x.com/english/x", "")]
    [InlineData("", "https://b.com", "https://a.com/x", "")]
    public void MapNavigation_TranslatesToFollowerBase(string primaryBase, string followerBase, string raw, string want)
    {
        Assert.Equal(want, NavFollow.MapNavigation(primaryBase, followerBase, raw));
    }

    [Fact]
    public void InferPlainBases_HandlesPathAndQueryVariants()
    {
        var cases = new (string Name, string[] Urls, string[] Want)[]
        {
            ("locale variants",
                ["https://x.com/en-us/docs", "https://x.com/zh-cn/docs", "https://x.com/ja-jp/docs"],
                ["https://x.com/en-us", "https://x.com/zh-cn", "https://x.com/ja-jp"]),
            ("identical urls",
                ["https://x.com/docs/intro", "https://x.com/docs/intro"],
                ["https://x.com", "https://x.com"]),
            ("query variants",
                ["https://x.com/?lang=0", "https://x.com/?lang=2"],
                ["https://x.com?lang=0", "https://x.com?lang=2"]),
            ("shared query values",
                ["https://x.com/?lang=0", "https://x.com/?lang=0"],
                ["https://x.com", "https://x.com"]),
            ("query variant absent on one page",
                ["https://x.com/?lang=0", "https://x.com/?lang=2", "https://x.com/"],
                ["https://x.com?lang=0", "https://x.com?lang=2", "https://x.com"]),
            ("path and query variants",
                ["https://x.com/en?lang=0", "https://x.com/de?lang=2"],
                ["https://x.com/en?lang=0", "https://x.com/de?lang=2"]),
            ("shared first segment",
                ["https://x.com/docs/a", "https://x.com/docs/b"],
                ["https://x.com", "https://x.com"]),
            ("different hosts",
                ["https://a.com/en-us/p", "https://b.com/zh-cn/p"],
                ["https://a.com", "https://b.com"]),
            ("root among variants",
                ["https://x.com/en-us/p", "https://x.com/zh-cn/p", "https://x.com/"],
                ["https://x.com/en-us", "https://x.com/zh-cn", "https://x.com"]),
        };
        foreach (var c in cases)
        {
            var got = NavFollow.InferPlainBases(c.Urls);
            Assert.Equal(c.Want, got);
        }
    }

    [Fact]
    public void BuildRequest_PreservesPathVariantsForFollowers()
    {
        var engine = new PeapodEngine();
        engine.Configs.Clear();
        engine.Configs.Add(new PageConfig { Id = "c1", Url = "https://x.com/en-us/docs" });
        engine.Configs.Add(new PageConfig { Id = "c2", Url = "https://x.com/zh-cn/docs" });
        engine.Configs.Add(new PageConfig { Id = "c3", Url = "https://x.com/ja-jp/docs" });
        var (req, err) = engine.BuildRequest();
        Assert.Null(err);
        Assert.Equal(
            ["https://x.com/en-us", "https://x.com/zh-cn", "https://x.com/ja-jp"],
            req.Pages.Select(p => p.Base).ToArray());
        Assert.Equal(
            "https://x.com/zh-cn/products?q=1",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://x.com/en-us/products?q=1"));
    }

    [Fact]
    public void BuildRequest_PreservesQueryVariantsForFollowers()
    {
        var engine = new PeapodEngine();
        engine.Configs.Clear();
        engine.Configs.Add(new PageConfig { Id = "c1", Url = "https://example.com/?lang=0" });
        engine.Configs.Add(new PageConfig { Id = "c2", Url = "https://example.com/?lang=2" });
        var (req, err) = engine.BuildRequest();
        Assert.Null(err);
        Assert.Equal("https://example.com/?lang=0", req.Pages[0].Url);
        Assert.Equal("https://example.com/?lang=2", req.Pages[1].Url);
        Assert.Equal("https://example.com/home?lang=2",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://example.com/home"));
        Assert.Equal("https://example.com/home?page=3&lang=2",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://example.com/home?page=3&lang=0"));
    }

    [Fact]
    public void SameFollowUrl_ComparesSemanticDocumentIdentity()
    {
        var cases = new (string A, string B, bool Want)[]
        {
            ("https://x.com/s?lang=2&page=2", "https://x.com/s?lang=2&page=2", true),
            ("https://x.com/s?lang=2&page=2", "https://x.com/s?page=2&lang=2", true),
            ("https://X.com/s", "https://x.com/s", true),
            ("https://x.com/s?lang=2", "https://x.com/s?lang=0", false),
            ("https://x.com/s?lang=2", "https://x.com/s", false),
            ("https://x.com/s", "https://x.com/t", false),
            ("https://x.com/s#top", "https://x.com/s#bottom", false),
            ("https://x.com/s#top", "https://x.com/s", false),
            ("https://x.com/?t=a&t=b", "https://x.com/?t=b&t=a", false),
            ("https://x.com/s?q=100%", "https://x.com/s?q=100%", true),
            ("https://x.com/s?q=100%&lang=2", "https://x.com/s?lang=2&q=100%", false),
            ("", "https://x.com", false),
        };
        foreach (var c in cases)
        {
            Assert.Equal(c.Want, NavFollow.SameFollowUrl(c.A, c.B));
        }

        var normalized = new (string A, string B, bool Want)[]
        {
            ("https://x.com/zh", "https://x.com/zh/", true),
            ("https://x.com/zh/", "https://x.com/zh", true),
            ("https://x.com/zh", "https://x.com/en", false),
            ("https://x.com/zh?a=1", "https://x.com/zh/?a=1", true),
            ("https://x.com/zh?a=1", "https://x.com/zh?a=2", false),
            ("https://x.com/", "https://x.com", true),
        };
        foreach (var c in normalized)
        {
            Assert.Equal(c.Want, NavFollow.SameFollowUrlNormalized(c.A, c.B));
        }
    }

    [Fact]
    public void FollowTargetsAndReconcile_AcceptReorderedQueryVariants()
    {
        var app = new PeapodEngine { _status = "running" };
        var primary = new PageRecord
        {
            Id = "p1",
            Base = "https://x.com?lang=0",
            Url = "https://x.com/shop?page=2&lang=0",
            IsPrimary = true,
            Host = new FakeHost(),
        };
        var follower = new PageRecord
        {
            Id = "p2",
            Base = "https://x.com?lang=2",
            Url = "https://x.com/?lang=2",
            SyncOn = true,
            Status = "ready",
            Host = new FakeHost(),
        };
        app._pages["p1"] = primary;
        app._pages["p2"] = follower;
        app._order.AddRange(["p1", "p2"]);
        app._primaryId = "p1";
        follower.NavPendingAt = DateTime.UtcNow;

        var targets = app.FollowTargetsLocked(primary, "https://x.com/shop?page=2&lang=0");
        Assert.Empty(targets);
        Assert.Equal("https://x.com/shop?page=2&lang=2", follower.PendingNav);

        follower.NavPendingAt = default;
        follower.Url = "https://x.com/shop?lang=2&page=2";
        Assert.Equal(string.Empty, app.ReconcileNavLocked(follower, false));
        Assert.Empty(app.FollowTargetsLocked(primary, "https://x.com/shop?page=2&lang=0"));
    }

    private sealed class FakeHost : IPageHost
    {
        public readonly List<string> Loaded = [];
        public void LoadUrl(string url) => Loaded.Add(url);
        public void Reload() { }
        public Task<System.Text.Json.JsonElement?> EvalAsync(string script, TimeSpan timeout) =>
            Task.FromResult<System.Text.Json.JsonElement?>(null);
        public Task<byte[]?> CaptureAsync(CancellationToken ct) => Task.FromResult<byte[]?>(null);
        public Task ClearSessionAsync() => Task.CompletedTask;
        public void Dispose() { }
    }

    private static (PeapodEngine App, PageRecord Primary, PageRecord F1, PageRecord F2, FakeHost H1, FakeHost H2) Fixture()
    {
        var app = new PeapodEngine { _status = "running" };
        var h1 = new FakeHost();
        var h2 = new FakeHost();
        var primary = new PageRecord
        {
            Id = "p1",
            Base = "https://a.com",
            Url = "https://a.com/step2",
            IsPrimary = true,
            Host = new FakeHost(),
        };
        var f1 = new PageRecord { Id = "p2", Base = "https://b.com", Url = "https://b.com/step1", SyncOn = true, Status = "ready", Host = h1 };
        var f2 = new PageRecord { Id = "p3", Base = "https://c.com", Url = "https://c.com/step1", SyncOn = true, Status = "ready", Host = h2 };
        app._pages["p1"] = primary;
        app._pages["p2"] = f1;
        app._pages["p3"] = f2;
        app._order.AddRange(["p1", "p2", "p3"]);
        app._primaryId = "p1";
        return (app, primary, f1, f2, h1, h2);
    }

    [Fact]
    public void FollowTargets_MapsEveryFollower()
    {
        var (app, primary, _, _, _, _) = Fixture();
        var targets = app.FollowTargetsLocked(primary, "https://a.com/step2");
        Assert.Equal(2, targets.Count);
        Assert.Equal("https://b.com/step2", targets[0].Url);
        Assert.Equal("https://c.com/step2", targets[1].Url);
    }

    [Theory]
    [InlineData("starting")]
    [InlineData("sync-off")]
    [InlineData("paused")]
    [InlineData("closed")]
    [InlineData("already-at-target")]
    [InlineData("replay-queued")]
    [InlineData("replay-may-navigate")]
    [InlineData("outside-variant-space")]
    public void FollowTargets_SkipsIneligibleFollowers(string scenario)
    {
        var (app, primary, f1, f2, _, _) = Fixture();
        var raw = "https://a.com/step2";
        switch (scenario)
        {
            case "starting":
                app._status = "starting";
                break;
            case "sync-off":
                f1.SyncOn = false;
                f2.SyncOn = false;
                break;
            case "paused":
                f1.Status = "paused";
                f2.Status = "paused";
                break;
            case "closed":
                f1.Closed = true;
                f2.Closed = true;
                break;
            case "already-at-target":
                f1.Url = "https://b.com/step2";
                f2.Url = "https://c.com/step2";
                break;
            case "replay-queued":
                f1.Queue.Push(new Operation { Type = "click" });
                f2.Queue.Push(new Operation { Type = "click" });
                break;
            case "replay-may-navigate":
                f1.NavPendingAt = DateTime.UtcNow;
                f2.NavPendingAt = DateTime.UtcNow;
                break;
            case "outside-variant-space":
                raw = "https://elsewhere.com/step2";
                break;
        }
        Assert.Empty(app.FollowTargetsLocked(primary, raw));
    }

    [Fact]
    public void FollowTargets_MixedStateFollowsOnlyEligible()
    {
        var (app, primary, f1, f2, _, _) = Fixture();
        f1.SyncOn = false;
        f2.NavPendingAt = DateTime.UtcNow - (PeapodEngine.NavFollowGrace + TimeSpan.FromSeconds(1));
        var targets = app.FollowTargetsLocked(primary, "https://a.com/step2");
        Assert.Single(targets);
        Assert.Equal("https://c.com/step2", targets[0].Url);
    }

    [Fact]
    public void EnqueueOp_MarksNavPendingOnlyForNavigatingOps()
    {
        var app = new PeapodEngine();
        var page = new PageRecord { Id = "p2", SyncOn = true, Status = "ready" };
        app.EnqueueOpLocked(page, new Operation { Type = "scroll", Anchor = new Anchor("css", "body") });
        Assert.Equal(default, page.NavPendingAt);
        app.EnqueueOpLocked(page, new Operation { Type = "click", Anchor = new Anchor("id", "next") });
        Assert.NotEqual(default, page.NavPendingAt);
    }

    // ---------------------------------------------------------------- 导航开始即跟随（对齐 Go 版 ContentLoading）

    [Fact]
    public void NavigationStarted_FollowsBeforeCompletion()
    {
        var (app, _, _, _, h1, h2) = Fixture();
        app.HandleNavigationStarted("p1", "https://a.com/step2");
        Assert.Equal(["https://b.com/step2"], h1.Loaded);
        Assert.Equal(["https://c.com/step2"], h2.Loaded);
    }

    [Fact]
    public void NavigationCompleted_DoesNotFollowTwiceAfterStart()
    {
        var (app, _, _, _, h1, h2) = Fixture();
        app.HandleNavigationStarted("p1", "https://a.com/step2");
        h1.Loaded.Clear();
        h2.Loaded.Clear();
        app.HandleNavigationCompleted("p1", "https://a.com/step2", true, null, 200);
        Assert.Empty(h1.Loaded);
        Assert.Empty(h2.Loaded);
    }

    [Fact]
    public void NavigationStarted_SkipsRedirectHops()
    {
        var (app, _, _, _, h1, h2) = Fixture();
        app.HandleNavigationStarted("p1", "https://a.com/step2", isRedirect: true);
        Assert.Empty(h1.Loaded);
        Assert.Empty(h2.Loaded);
    }

    [Fact]
    public void NavigationCompleted_FollowsWhenBackendSentNoStartEvent()
    {
        var (app, _, _, _, h1, _) = Fixture();
        app.HandleNavigationCompleted("p1", "https://a.com/step2", true, null, 200);
        Assert.Equal(["https://b.com/step2"], h1.Loaded);
    }

    [Fact]
    public void NavigationStarted_IgnoresFollowersAndRepeatedUrls()
    {
        var (app, _, _, _, h1, h2) = Fixture();
        // 跟随页自己的导航开始不触发跟随
        app.HandleNavigationStarted("p2", "https://b.com/step2");
        Assert.Empty(h1.Loaded);
        // 主页面同一 URL 重复上报（重发/重定向回同一地址）只跟随一次
        app.HandleNavigationStarted("p1", "https://a.com/step2");
        h1.Loaded.Clear();
        h2.Loaded.Clear();
        app.HandleNavigationStarted("p1", "https://a.com/step2");
        Assert.Empty(h1.Loaded);
        Assert.Empty(h2.Loaded);
    }

    [Fact]
    public void NavigationCompleted_NullHttpStatusDoesNotInvent200()
    {
        var (app, primary, _, _, _, _) = Fixture();
        app.HandleNavigationCompleted("p1", "https://a.com/step2", true, null);
        Assert.Equal(0, primary.HttpStatus);
        Assert.Null(primary.NavError);
    }

    [Fact]
    public void NavigationCompleted_PlatformErrorCodeDrivesStableFailureName()
    {
        var (app, primary, _, _, _, _) = Fixture();
        app.HandleNavigationCompleted("p1", "https://a.com/step2", false, "本地化描述", null, platformErrorCode: 13);
        Assert.Equal("error", primary.Status);
        Assert.NotNull(primary.NavError);
        Assert.Equal(13, primary.NavError!.Code);
        Assert.Equal("NAME_NOT_RESOLVED", primary.NavError.Name);
        Assert.Equal("本地化描述", primary.NavError.Description);
    }

    [Fact]
    public void NavigationCompleted_Http404WithoutErrorCodeMapsHttpFailure()
    {
        var (app, primary, _, _, _, _) = Fixture();
        app.HandleNavigationCompleted("p1", "https://a.com/missing", false, "", 404, platformErrorCode: 0);
        Assert.Equal(404, primary.HttpStatus);
        Assert.NotNull(primary.NavError);
        Assert.Equal(8, primary.NavError!.Code);
        Assert.Equal("HTTP_INVALID_SERVER_RESPONSE", primary.NavError.Name);
    }
}
