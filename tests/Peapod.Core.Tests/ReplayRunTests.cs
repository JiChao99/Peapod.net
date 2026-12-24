using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class ReplayRunTests
{
    private sealed class FakeHost : IPageHost
    {
        public Func<string, JsonElement?>? Eval { get; set; }
        public void LoadUrl(string url) { }
        public void Reload() { }
        public Task<JsonElement?> EvalAsync(string script, TimeSpan timeout) =>
            Task.FromResult(Eval?.Invoke(script));
        public Task<byte[]?> CaptureAsync(CancellationToken ct) => Task.FromResult<byte[]?>(null);
        public Task ClearSessionAsync() => Task.CompletedTask;
        public void Dispose() { }
    }

    private static string ScriptPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "peapod-replay-" + Guid.NewGuid().ToString("N") + ".jsonl");
        File.WriteAllText(path, JsonSerializer.Serialize(new ScriptLine(
            1, "2026-01-01T00:00:00Z", "guest", "https://a.com/",
            new Operation { Type = "click", Anchor = new Anchor("css", "#go"), Timestamp = 1 }), Json.Compact) + "\n");
        return path;
    }

    [Fact]
    public async Task Replay_FailedPageIsCountedAndSurfacedBeforeCompletion()
    {
        var path = ScriptPath();
        try
        {
            var app = new PeapodEngine { _status = "running", _taskId = "task-1" };
            var host = new FakeHost { Eval = _ => null };
            var page = new PageRecord
            {
                Id = "p1",
                Name = "Primary",
                Url = "https://a.com/",
                Status = "ready",
                IsPrimary = true,
                SyncOn = true,
                Host = host,
            };
            app._pages["p1"] = page;
            app._order.Add("p1");
            app._primaryId = "p1";
            _ = app.ReplayWorkerAsync(page);

            var (steps, err) = app.StartReplay(path, TimeSpan.Zero);
            Assert.Null(err);
            Assert.Equal(1, steps);
            await WaitUntil(() => !app.Snapshot().Replay!.Active);
            var state = app.Snapshot();
            Assert.Equal(1, state.Replay!.Failed);
            Assert.Equal(1, state.Replay.Done);
            Assert.Equal(1, state.Replay.Total);
            Assert.Contains("失败", state.Notice);
            Assert.NotNull(page.LastError);
            Assert.Equal("INVALID_LOCATOR", page.LastError!.Code);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task WaitReplayQueues_WaitsUntilQueueDrains()
    {
        var app = new PeapodEngine { _status = "running", _taskId = "task-2" };
        var page = new PageRecord { Id = "p1", Status = "ready", SyncOn = true };
        app._pages["p1"] = page;
        app._order.Add("p1");
        page.Queue.Push(new Operation { Type = "click", Anchor = new Anchor("css", "#x") });
        var rp = new ReplayRun { TaskId = "task-2", Active = true, Total = 1 };
        var wait = app.WaitReplayQueuesAsync(rp);
        await Task.Delay(150);
        Assert.False(wait.IsCompleted);
        var op = await page.Queue.PopAsync();
        Assert.NotNull(op);
        await Task.Delay(100);
        Assert.False(wait.IsCompleted);
        page.Queue.Done();
        var err = await wait.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(string.Empty, err);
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
}
