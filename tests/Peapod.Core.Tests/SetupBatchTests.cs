using System.Diagnostics;
using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class SetupBatchTests
{
    private static Operation Op(string type, string selector, string? value = null)
    {
        var op = new Operation
        {
            Type = type,
            Anchor = new Anchor("css", selector),
            Timestamp = 1,
        };
        if (value is not null)
        {
            op.Value = JsonSerializer.SerializeToElement(value, Json.Options);
        }
        return op;
    }

    [Fact]
    public async Task OperationQueue_CoalescesContinuousSameAnchorTail()
    {
        var q = new OperationQueue(TimeSpan.Zero);
        Assert.True(q.Push(Op("input", "#q", "a")));
        Assert.True(q.Push(Op("input", "#q", "ab")));
        Assert.Equal(1, q.Count);
        var first = await q.PopAsync();
        Assert.NotNull(first);
        Assert.Equal("ab", first!.Value!.Value.GetString());

        Assert.True(q.Push(Op("input", "#q", "x")));
        Assert.True(q.Push(Op("click", "#q")));
        Assert.Equal(2, q.Count);
        await q.PopAsync();
        var click = await q.PopAsync();
        Assert.Equal("click", click!.Type);
    }

    [Fact]
    public async Task OperationQueue_PacesConsecutiveContinuousOperations()
    {
        var q = new OperationQueue(TimeSpan.FromMilliseconds(60));
        q.Push(Op("scroll", "body"));
        Assert.NotNull(await q.PopAsync());
        q.Push(Op("scroll", "body"));
        var sw = Stopwatch.StartNew();
        Assert.NotNull(await q.PopAsync());
        Assert.True(sw.ElapsedMilliseconds >= 40, $"elapsed {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task OperationQueue_CloseDrainsThenReturnsNull()
    {
        var q = new OperationQueue(TimeSpan.Zero);
        q.Push(Op("click", "#a"));
        q.Close();
        Assert.NotNull(await q.PopAsync());
        Assert.Null(await q.PopAsync());
        Assert.False(q.Push(Op("click", "#b")));
    }

    [Fact]
    public void BulkAddUrls_ReplacesBlankDefaultsAndAutoNames()
    {
        var app = new PeapodEngine();
        app.ResW = 390;
        app.ResH = 844;
        foreach (var cfg in app.Configs)
        {
            cfg.ResW = 390;
            cfg.ResH = 844;
        }
        var (n, err) = app.BulkAddUrls("https://example.com/en\nhttps://example.com/zh\nhttps://example.com/en\n");
        Assert.Null(err);
        Assert.Equal(3, n);
        Assert.Equal(3, app.Configs.Count);
        Assert.Equal(["en", "zh", "en-2"], app.Configs.Select(c => c.Name).ToArray());
        Assert.All(app.Configs, c =>
        {
            Assert.Equal(390, c.ResW);
            Assert.Equal(844, c.ResH);
        });
    }

    [Fact]
    public void BulkAddUrls_AppendsWhenExistingConfigured_AndAllOrNothing()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://primary.example.com";
        var (n, err) = app.BulkAddUrls("https://a.example.com\nhttps://b.example.com/x\n");
        Assert.Null(err);
        Assert.Equal(2, n);
        Assert.Equal(5, app.Configs.Count);
        Assert.Equal("a.example.com", app.Configs[3].Name);
        Assert.Equal("b.example.com/x", app.Configs[4].Name);

        var before = app.Configs.Count;
        var (_, bad) = app.BulkAddUrls("https://ok.example.com\nnot a url");
        Assert.NotNull(bad);
        Assert.Contains("2", bad);
        Assert.Equal(before, app.Configs.Count);

        var (_, many) = app.BulkAddUrls(string.Join('\n', Enumerable.Repeat("https://ok.example.com", 6)));
        Assert.NotNull(many);
        Assert.Equal(before, app.Configs.Count);

        app.Template = "https://{host}/";
        var (_, tmpl) = app.BulkAddUrls("https://ok.example.com");
        Assert.NotNull(tmpl);
    }

    [Fact]
    public void DuplicatePage_InsertsAfterSourceAndSuffixesName()
    {
        var app = new PeapodEngine();
        app.Configs[1].Name = "Staging";
        app.Configs[1].Url = "https://staging.example.com";
        app.Configs[1].Vars = "lang=de";
        app.Configs[1].ResW = 390;
        app.Configs[1].ResH = 844;
        Assert.True(app.DuplicatePage(app.Configs[1].Id));
        Assert.Equal(4, app.Configs.Count);
        var clone = app.Configs[2];
        Assert.NotEqual(app.Configs[1].Id, clone.Id);
        Assert.Equal("Staging 副本", clone.Name);
        Assert.Equal("https://staging.example.com", clone.Url);
        Assert.Equal("lang=de", clone.Vars);
        Assert.Equal(390, clone.ResW);
        Assert.Equal(844, clone.ResH);
        var tailId = app.Configs[3].Id;
        Assert.False(app.DuplicatePage("missing"));
        while (app.Configs.Count < 10)
        {
            app.AddPage();
        }
        Assert.False(app.DuplicatePage(app.Configs[0].Id));
        Assert.Equal(10, app.Configs.Count);
        Assert.Contains(app.Configs, c => c.Id == tailId);
    }

    [Fact]
    public void BuildRequest_CarriesSyncDelayPrimaryOnlyAndInjectJS()
    {
        var app = new PeapodEngine();
        app.Configs[0].Url = "https://a.com";
        app.Configs[1].Url = "https://b.com";
        app.Configs[0].InjectJS = "window.peapod.emit('ready', {ok:true});";
        app.SyncDelay = "250";
        app.PrimaryOnly = true;
        var (req, err) = app.BuildRequest();
        Assert.Null(err);
        Assert.Equal(250, req.SyncDelayMs);
        Assert.True(req.PrimaryOnly);
        Assert.Equal(app.Configs[0].InjectJS, req.Pages[0].InjectJS);
        Assert.Equal("", req.Pages[1].InjectJS);

        app.Configs[0].InjectJS = new string('x', PeapodEngine.MaxInjectJSBytes + 1);
        var (_, tooLong) = app.BuildRequest();
        Assert.NotNull(tooLong);
        Assert.Contains("65536", tooLong);
    }

    [Fact]
    public void Scripts_InjectedPreloadWrapsSourceAndBridge()
    {
        var script = Scripts.InjectedPreload("p1", "console.log('hi')");
        Assert.Contains("window.peapod", script);
        Assert.Contains("injectedEvent", script);
        Assert.Contains("console.log", script);
        Assert.Equal("", Scripts.InjectedPreload("p1", "   "));

        var guard = Scripts.PrimaryOnlyGuard("Primary page only");
        Assert.Contains("__peapodPrimaryOnly", guard);
        Assert.Contains("Primary page only", guard);
    }
}
