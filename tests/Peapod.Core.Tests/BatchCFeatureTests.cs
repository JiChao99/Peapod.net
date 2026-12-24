using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class BatchCFeatureTests
{
    [Fact]
    public void ProfileStore_RoundTripsListAndDelete()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-profiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var app = new PeapodEngine();
            app.Configs[0].Name = "Prod";
            app.Configs[0].Url = "https://prod.example.com";
            app.Configs[0].InjectJS = "console.log('x')";
            app.Configs[1].Name = "Staging";
            app.Configs[1].Url = "https://staging.example.com";
            app.Configs[1].Vars = "lang=de";
            app.Template = "https://{host}/{lang}";
            app.ViewMode = "mobile";
            app.UaPreset = "iphone";
            app.PrimaryOnly = true;
            app.Diagnostics = true;
            app.SyncDelay = "250";
            var data = app.CaptureProfile();
            ProfileStore.Save("My Setup", data, root);
            Assert.Equal(["My Setup"], ProfileStore.List(root));
            var loaded = ProfileStore.Load("My Setup", root);
            Assert.Equal("mobile", loaded.ViewMode);
            Assert.Equal("iphone", loaded.UaPreset);
            Assert.True(loaded.PrimaryOnly);
            Assert.True(loaded.Diagnostics);
            Assert.Equal("250", loaded.SyncDelay);
            Assert.Equal("console.log('x')", loaded.Pages[0].InjectJS);

            var target = new PeapodEngine();
            var err = target.ApplyProfile(loaded);
            Assert.Null(err);
            Assert.Equal("mobile", target.ViewMode);
            Assert.Equal("iphone", target.UaPreset);
            Assert.Equal("https://{host}/{lang}", target.Template);
            Assert.Equal("Prod", target.Configs[0].Name);
            Assert.Equal("Staging", target.Configs[1].Name);
            Assert.True(ProfileStore.Delete("My Setup", root));
            Assert.Empty(ProfileStore.List(root));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void ApplyProfile_AllowsSinglePageAndRejectsBadPageCountAndOversizedScript()
    {
        var app = new PeapodEngine();
        Assert.Null(app.ApplyProfile(new ProfileData { Pages = [new ProfilePage { Url = "https://a.com" }] }));
        Assert.NotNull(app.ApplyProfile(new ProfileData { Pages = [] }));
        Assert.NotNull(app.ApplyProfile(new ProfileData
        {
            Pages =
            [
                new ProfilePage { Url = "https://a.com", InjectJS = new string('x', PeapodEngine.MaxInjectJSBytes + 1) },
                new ProfilePage { Url = "https://b.com" },
            ],
        }));
    }

    [Fact]
    public void RecentTaskStore_SanitizesStripsScriptsAndCapsAtThree()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-recent-" + Guid.NewGuid().ToString("N"));
        try
        {
            var list = Enumerable.Range(0, 5).Select(i => new RecentTask
            {
                Title = i == 0 ? "" : "Task " + i,
                SavedAt = "2026-12-21T10:00:0" + i + "Z",
                Profile = new ProfileData
                {
                    ViewMode = "desktop",
                    Pages =
                    [
                        new ProfilePage { Name = "P", Url = "https://a.com", InjectJS = "alert(1)" },
                        new ProfilePage { Name = "Q", Url = "https://b.com" },
                    ],
                },
            }).ToList();
            RecentTaskStore.Save(list, root);
            var loaded = RecentTaskStore.Load(root);
            Assert.Equal(3, loaded.Count);
            Assert.Equal("P", loaded[0].Title);
            Assert.All(loaded, t => Assert.All(t.Profile.Pages, p => Assert.Equal("", p.InjectJS)));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080/", "loopback")]
    [InlineData("http://localhost:3000/", "localhost")]
    [InlineData("http://10.0.0.5/", "private")]
    [InlineData("http://192.168.1.2/", "private")]
    [InlineData("http://172.20.0.1/", "private")]
    [InlineData("http://169.254.1.1/", "link-local")]
    [InlineData("http://printer.local/", "mdns")]
    [InlineData("http://100.64.1.1/", "shared-address")]
    [InlineData("https://example.com/", "")]
    public void NavigationPolicy_ClassifiesLocalAndPrivateTargets(string url, string reason)
    {
        var policy = NavigationPolicy.Default;
        var warning = policy.ForUrl(url);
        if (reason.Length == 0)
        {
            Assert.Null(warning);
        }
        else
        {
            Assert.NotNull(warning);
            Assert.Equal(reason, warning!.Reason);
        }
    }

    [Fact]
    public void NavigationPolicy_AllowlistAndWarnSwitch()
    {
        var policy = new NavigationPolicy(true, NavigationPolicy.NormalizeAllowlist("127.0.0.1, [::1]; staging.local"));
        Assert.Null(policy.ForUrl("http://127.0.0.1:8080/"));
        Assert.Null(policy.ForUrl("http://staging.local/"));
        Assert.NotNull(policy.ForUrl("http://localhost/"));
        var off = new NavigationPolicy(false, []);
        Assert.Null(off.ForUrl("http://127.0.0.1/"));
    }

    [Fact]
    public void Engine_SetNavigationPolicyUpdatesWarnings()
    {
        var app = new PeapodEngine();
        var warnings = app.WarningsForUrls(["http://127.0.0.1:8080/", "https://example.com/"]);
        Assert.Single(warnings);
        Assert.Equal("loopback", warnings[0].Reason);
        app.SetNavigationPolicy(true, "127.0.0.1");
        Assert.Empty(app.WarningsForUrls(["http://127.0.0.1:8080/"]));
        app.SetNavigationPolicy(false, "");
        Assert.Empty(app.WarningsForUrls(["http://localhost/"]));
    }

    [Fact]
    public void Scripts_DialogPreloadAndCapturePreloadCoverPopups()
    {
        var capture = Scripts.CapturePreload("p1");
        Assert.Contains("wrapNativeDialog('confirm'", capture);
        Assert.Contains("type: 'dialog'", capture);
        var dialog = Scripts.DialogPreload("p1");
        Assert.Contains("__peapodDialog", dialog);
        Assert.Contains("MutationObserver", dialog);
        Assert.Contains("type: 'dialog'", dialog);
    }
}
