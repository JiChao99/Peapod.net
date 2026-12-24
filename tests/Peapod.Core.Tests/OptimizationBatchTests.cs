using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class OptimizationBatchTests
{
    private sealed class FakeHost : IPageHost
    {
        public void LoadUrl(string url) { }
        public void Reload() { }
        public Task<System.Text.Json.JsonElement?> EvalAsync(string script, TimeSpan timeout) =>
            Task.FromResult<System.Text.Json.JsonElement?>(null);
        public Task<byte[]?> CaptureAsync(CancellationToken ct) => Task.FromResult<byte[]?>(null);
        public Task ClearSessionAsync() => Task.CompletedTask;
        public void Dispose() { }
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("condition not met in time");
            }
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task SharedStorage_UsesUniquePerTaskProfileAndDeletesOnStop()
    {
        var app = new PeapodEngine { StartDelay = TimeSpan.Zero };
        var dirs = new List<string>();
        app.PageFactory = req =>
        {
            dirs.Add(req.ProfileDirectory);
            if (!string.IsNullOrEmpty(req.ProfileDirectory))
            {
                File.WriteAllText(Path.Combine(req.ProfileDirectory, "session.txt"), "secret");
            }
            return Task.FromResult<IPageHost>(new FakeHost());
        };
        app.Configs[0].Url = "https://a.com/";
        app.Configs[1].Url = "https://b.com/";
        app.Configs.RemoveAt(2);
        app.ShareStorage = true;
        Assert.Null(app.Launch(new StartRequest
        {
            Pages =
            [
                new ResolvedPage("Primary", "https://a.com/", "https://a.com", 1280, 800),
                new ResolvedPage("Page 2", "https://b.com/", "https://b.com", 1280, 800),
            ],
            ShareStorage = true,
        }));
        await WaitUntil(() => app.Status == "running");
        Assert.Equal(2, dirs.Count);
        Assert.NotEmpty(dirs[0]);
        Assert.Equal(dirs[0], dirs[1]);
        Assert.True(Directory.Exists(dirs[0]));
        Assert.True(File.Exists(Path.Combine(dirs[0], "session.txt")));

        Assert.Null(app.StopTask());
        await WaitUntil(() => app.Status == "idle");
        Assert.False(Directory.Exists(dirs[0]));
    }

    [Fact]
    public void Snapshot_IdleReportsZeroSyncDelay()
    {
        var app = new PeapodEngine();
        Assert.Equal(0, app.Snapshot().SyncDelayMs);
        app.SyncDelay = "500";
        Assert.Equal(0, app.Snapshot().SyncDelayMs);
    }

    [Fact]
    public void PrimaryOnlyGuardLabelIsLocalizedInAllCatalogs()
    {
        foreach (var lang in I18n.Languages)
        {
            var text = I18n.Tr(lang, "primaryOnly.guard");
            Assert.NotEqual("primaryOnly.guard", text);
            Assert.NotEmpty(text);
        }
    }
}
