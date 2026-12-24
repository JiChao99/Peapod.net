using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class OptimizationUxTests
{
    [Fact]
    public async Task RecorderStop_DrainsQueuedOperationsIntoScript()
    {
        var dir = Path.Combine(Path.GetTempPath(), "peapod-rec-drain-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var app = new PeapodEngine();
            var notices = new List<string>();
            var rec = new Recorder(app, "task-1", dir, "en",
                captureFn: _ => Task.FromResult<byte[]?>(null),
                settled: () => false,
                notice: notices.Add);
            var op = new Operation { Type = "input", Anchor = new Anchor("css", "#q"), Timestamp = 1 };
            for (var i = 0; i < 6; i++)
            {
                rec.Seq++;
                rec.RecordOp(app, op, "guest");
            }
            rec.Stop();
            await rec.RunAsync().WaitAsync(TimeSpan.FromSeconds(5));
            var lines = File.ReadAllLines(Path.Combine(dir, "script.jsonl")).Where(l => l.Trim().Length > 0).ToList();
            Assert.Equal(6, lines.Count);
            var summary = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                File.ReadAllText(Path.Combine(dir, "summary.json")), Json.Options)!;
            Assert.Equal(6, summary["operations"].GetInt32());
            Assert.Equal(6, summary["dispatched"].GetInt32());
            Assert.Contains(notices, n => n.Contains("Recording saved", StringComparison.Ordinal));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RecordingView_ReadsBoundedPrefixAndOrdersShotsByPageOrder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "peapod-rec-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var jsonl = Path.Combine(dir, "dialogs.jsonl");
            var lines = Enumerable.Range(1, 2000).Select(i => "{\"seq\":" + i + ",\"text\":\"popup-" + i + "\"}");
            File.WriteAllText(jsonl, string.Join("\n", lines) + "\n");
            var got = RecordingView.ReadJsonLines(jsonl, 4096);
            Assert.True(got.Count > 0);
            Assert.True(got.Count < 2000);
            Assert.All(got, l => Assert.True(JsonDocument.Parse(l) is not null));

            var shots = new[]
            {
                Path.Combine(dir, "ja-jp.png"),
                Path.Combine(dir, "en-us.png"),
                Path.Combine(dir, "zh-cn_2.png"),
                Path.Combine(dir, "zh-cn.png"),
                Path.Combine(dir, "extra.png"),
            };
            var ordered = RecordingView.OrderStepShots(shots, ["en-us", "zh-cn", "zh-cn", "ja-jp"]);
            Assert.Equal(["en-us.png", "zh-cn.png", "zh-cn_2.png", "ja-jp.png", "extra.png"],
                ordered.Select(p => Path.GetFileName(p)!).ToArray());
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CanvasLayout_ClampsExtremeCoordinatesAndWidths()
    {
        var app = new PeapodEngine();
        var page = new PageRecord { Id = "p1", Name = "One", ResW = 1280, ResH = 800 };
        app._pages["p1"] = page;
        app._order.Add("p1");
        app.Configs[0].CanvasX = 0;
        app.Configs[0].CanvasY = 0;
        app.Configs[0].CanvasW = 400;
        app.SetCanvasLayout("p1", 1e12, -50, 1e12);
        Assert.Equal(PeapodEngine.CanvasMaxCoord, page.CanvasX);
        Assert.Equal(0, page.CanvasY);
        Assert.Equal(PeapodEngine.CanvasMaxWidth, page.CanvasW);
        Assert.Equal(PeapodEngine.CanvasMaxCoord, app.Configs[0].CanvasX);
    }

    [Fact]
    public void McpStartRequest_RecordsRecentTaskFromResolvedRequest()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-recent-mcp-" + Guid.NewGuid().ToString("N"));
        try
        {
            var app = new PeapodEngine { RecentTaskRoot = root };
            var args = System.Text.Json.Nodes.JsonNode.Parse(
                """{"pages":[{"url":"https://a.com/","name":"Prod"},{"url":"https://b.com/","name":"Staging"}],"viewMode":"mobile","record":true}""")!.AsObject();
            var (req, err) = McpTools.ResolveStartRequest(app, args);
            Assert.Null(err);
            app.RememberRecentTaskFromRequest(req!);
            var recents = RecentTaskStore.Load(root);
            Assert.Single(recents);
            Assert.Equal("Prod", recents[0].Title);
            Assert.Equal("mobile", recents[0].Profile.ViewMode);
            Assert.True(recents[0].Profile.Record);
            Assert.Equal(2, recents[0].Profile.Pages.Count);
            Assert.Equal("https://a.com/", recents[0].Profile.Pages[0].Url);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RecordingView_SafeArtifactPathRejectsTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-rec-safe");
        var inside = RecordingView.SafeArtifactPath(root, "dialogs/0001-Page.png");
        Assert.NotNull(inside);
        Assert.StartsWith(Path.GetFullPath(root), inside!, StringComparison.OrdinalIgnoreCase);
        Assert.Null(RecordingView.SafeArtifactPath(root, "../outside.png"));
        Assert.Null(RecordingView.SafeArtifactPath(root, "dialogs/../../outside.png"));
        Assert.Null(RecordingView.SafeArtifactPath(root, ""));
    }
}
