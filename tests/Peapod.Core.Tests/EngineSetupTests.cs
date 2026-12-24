using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

/// <summary>设置表单解析：普通模式的 URL 继承与模板模式的变体渲染（对应 Go 的 buildRequest 测试）。</summary>
public class EngineSetupTests
{
    private static PeapodEngine PlainEngine()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com/";
        app.Configs[1].Url = "https://b.com/";
        app.Configs[2].Url = "https://c.com/";
        return app;
    }

    [Fact]
    public void BuildRequest_PlainModeInheritsPrimaryUrl()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com/";
        app.Configs[1].Url = "";
        app.Configs[2].Url = "";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal(3, req.Pages.Count);
        Assert.Equal("https://a.com/", req.Pages[1].Url);
        Assert.Equal("https://a.com", req.Pages[1].Base);
        Assert.Equal(req.Pages[0].Url, req.Pages[2].Url);
    }

    [Fact]
    public void BuildRequest_PlainModeRequiresPrimaryUrl()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "";
        var (_, err) = app.BuildRequest();
        Assert.NotNull(err);
        Assert.Contains("主页面", err);
    }

    [Fact]
    public void BuildRequest_RejectsNonHttpScheme()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "ftp://a.com";
        app.Configs[1].Url = "https://b.com";
        var (_, err) = app.BuildRequest();
        Assert.NotNull(err);
        Assert.Contains("http/https", err);
    }

    [Fact]
    public void BuildRequest_TemplateModeRendersVariantsAndBases()
    {
        var app = new PeapodEngine();
        app.Configs.Clear();
        app.Configs.Add(new PageConfig { Id = "c1", Vars = "host=a.com, lang=en", ResW = 1280, ResH = 800 });
        app.Configs.Add(new PageConfig { Id = "c2", Vars = "host=b.com, lang=de", ResW = 1280, ResH = 800 });
        app.Configs.Add(new PageConfig { Id = "c3", Vars = "host=c.com, lang=en", Url = "/shop?x=1", ResW = 1280, ResH = 800 });
        app.Template = "https://{host}/{lang}";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal(["https://a.com/en/", "https://b.com/de/", "https://c.com/en/shop?x=1"],
            req.Pages.Select(p => p.Url).ToArray());
        Assert.Equal(["https://a.com/en", "https://b.com/de", "https://c.com/en"],
            req.Pages.Select(p => p.Base).ToArray());
        // 跨模板基址的跟随：主页面 /en/cart → 跟随页 /de
        Assert.Equal("https://b.com/de/cart",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://a.com/en/cart"));
    }

    [Fact]
    public void BuildRequest_TemplateModeReportsMissingAndBadVars()
    {
        var app = new PeapodEngine();
        app.Template = "https://{host}/{lang}";
        app.Configs[0].Vars = "host=a.com";
        var (_, err) = app.BuildRequest();
        Assert.NotNull(err);
        Assert.Contains("lang", err);

        app.Configs[0].Vars = "host=a.com, lang=en, oops";
        (_, err) = app.BuildRequest();
        Assert.NotNull(err);

        app.Configs[0].Vars = "lang=en";
        (_, err) = app.BuildRequest();
        Assert.NotNull(err);
    }

    [Fact]
    public void BuildRequest_RejectsFragmentAndBareQueryTemplateBase()
    {
        foreach (var tmpl in new[] { "https://{host}/?", "https://{host}/{lang}#x" })
        {
            var app = new PeapodEngine();
            app.Template = tmpl;
            app.Configs[0].Vars = "host=a.com, lang=en";
            app.Configs[1].Vars = "host=b.com, lang=de";
            var (_, err) = app.BuildRequest();
            Assert.NotNull(err);
            Assert.Contains("模板基址", err);
        }
    }

    [Fact]
    public void BuildRequest_TemplateQueryVariantsAndFollow()
    {
        var app = new PeapodEngine();
        app.Template = "https://{host}/?lang={lang}";
        app.Configs[0].Vars = "host=example.com, lang=en";
        app.Configs[1].Vars = "host=example.com, lang=zh";
        app.Configs[2].Vars = "host=example.com, lang=ja";
        app.Configs[2].Url = "/shop?lang=ja&cur=usd";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal("https://example.com/?lang=en", req.Pages[0].Url);
        Assert.Equal("https://example.com?lang=en", req.Pages[0].Base);
        Assert.Equal("https://example.com/shop?cur=usd&lang=ja", req.Pages[2].Url);
        Assert.Equal("https://example.com/shop?lang=en", Template.Preview("https://{host}/?lang={lang}", "host=example.com, lang=en", "/shop"));
        Assert.Equal("https://example.com/home?page=3&lang=zh",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://example.com/home?page=3&lang=en"));
        Assert.Equal("https://example.com/home?lang=zh",
            NavFollow.MapNavigation(req.Pages[0].Base, req.Pages[1].Base, "https://example.com/home"));
    }

    [Fact]
    public void BuildRequest_RejectsFullUrlInTemplatePath()
    {
        var app = new PeapodEngine();
        app.Template = "https://{host}/{lang}";
        app.Configs[0].Vars = "host=a.com, lang=en";
        app.Configs[0].Url = "https://a.com/en/shop";
        var (_, err) = app.BuildRequest();
        Assert.NotNull(err);
        Assert.Contains("完整网址", err);
    }

    [Fact]
    public void MigrateConfigsIntoTemplate_RewritesMatchingUrls()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com/en/shop?x=1#top";
        app.Configs[1].Url = "https://b.com/de";
        app.Configs[2].Url = "https://other.net/";
        app.Template = "https://{host}/{lang}";
        Assert.True(app.MigrateConfigsIntoTemplate());
        Assert.Equal("host=a.com, lang=en", app.Configs[0].Vars);
        Assert.Equal("/shop?x=1#top", app.Configs[0].Url);
        Assert.Equal("host=b.com, lang=de", app.Configs[1].Vars);
        Assert.Equal("", app.Configs[1].Url);
        Assert.Equal("https://other.net/", app.Configs[2].Url);
        Assert.False(app.MigrateConfigsIntoTemplate());
        app.Configs[2].Vars = "host=other.net, lang=en";
        app.Configs[2].Url = "/other";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal("https://a.com/en/shop?x=1#top", req.Pages[0].Url);
        Assert.Equal("https://b.com/de/", req.Pages[1].Url);
    }

    [Fact]
    public void BuildRequest_TrailingSlashTemplateDoesNotDoubleSeparator()
    {
        var app = new PeapodEngine();
        app.Template = "https://{host}/{lang}/";
        app.Configs[0].Vars = "host=a.com, lang=en";
        app.Configs[0].Url = "/shop";
        app.Configs[1].Vars = "host=b.com, lang=de";
        app.Configs[2].Vars = "host=c.com, lang=en";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal("https://a.com/en/shop", req.Pages[0].Url);
        Assert.Equal("https://a.com/en", req.Pages[0].Base);
    }

    [Fact]
    public void BuildRequest_RejectsBadEscapeInAssembledUrl()
    {
        var app = new PeapodEngine();
        app.Template = "https://{host}/{lang}";
        app.Configs[0].Vars = "host=a.com, lang=en";
        app.Configs[0].Url = "/shop%zz";
        app.Configs[1].Vars = "host=b.com, lang=de";
        var (_, err) = app.BuildRequest();
        Assert.NotNull(err);
        Assert.Contains("URL 无效", err);
    }

    [Fact]
    public void BuildRequest_AppliesResolutionClampAndDefaults()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com/";
        app.Configs[1].Url = "https://b.com/";
        app.Configs[1].ResW = 10;
        app.Configs[1].ResH = 9999;
        var (req, _) = app.BuildRequest();
        Assert.Equal(200, req.Pages[1].ResW);
        Assert.Equal(3840, req.Pages[1].ResH);
        Assert.Equal(1280, req.Pages[0].ResW);
    }

    [Fact]
    public void BuildRequest_ResolvesUserAgentFromPresetAndMode()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com/";
        app.Configs[1].Url = "https://b.com/";
        app.ViewMode = "mobile";
        var (req, _) = app.BuildRequest();
        Assert.Equal(UserAgents.MobileUA, req.UserAgent);

        app.UaPreset = "ipad";
        (req, _) = app.BuildRequest();
        Assert.Contains("iPad", req.UserAgent);
    }

    [Fact]
    public void PageCountBounds_AreEnforced()
    {
        var app = new PeapodEngine();
        app.Configs.RemoveAt(1);
        app.Configs.RemoveAt(1);
        app.Configs[0].Url = "https://a.com/";
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Single(req.Pages);

        var empty = new PeapodEngine();
        empty.Configs.Clear();
        var (_, emptyErr) = empty.BuildRequest();
        Assert.NotNull(emptyErr);
        Assert.Contains("1 到 10", emptyErr);

        while (app.Configs.Count < 10)
        {
            app.AddPage();
        }
        // 到达上限后再添加也无效。
        app.AddPage();
        Assert.Equal(10, app.Configs.Count);
    }

    [Fact]
    public void RemovePage_KeepsOneAndNeverRemovesPrimary()
    {
        var app = new PeapodEngine();
        app.RemovePage(app.Configs[0].Id);
        Assert.Equal(3, app.Configs.Count);
        app.RemovePage(app.Configs[1].Id);
        app.RemovePage(app.Configs[1].Id);
        Assert.Single(app.Configs);
        Assert.Equal("c1", app.Configs[0].Id);
        app.RemovePage(app.Configs[0].Id);
        Assert.Single(app.Configs);
    }
}
