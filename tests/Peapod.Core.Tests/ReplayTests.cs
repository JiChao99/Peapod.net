using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class ReplayTests
{
    private static string WriteScript(params string[] lines)
    {
        var path = Path.Combine(Path.GetTempPath(), "peapod-script-" + Guid.NewGuid().ToString("N") + ".jsonl");
        File.WriteAllText(path, string.Join("\n", lines) + "\n");
        return path;
    }

    private static string Line(string type = "click", string selector = "#go") =>
        JsonSerializer.Serialize(new ScriptLine(
            1,
            "2026-01-01T00:00:00Z",
            "guest",
            "https://a.com/",
            new Operation { Type = type, Anchor = new Anchor("css", selector), Timestamp = 1 }), Json.Compact);

    [Fact]
    public void LoadScript_ReadsOperations()
    {
        var path = WriteScript(Line(), Line("scroll", "body"));
        try
        {
            var ops = Replay.LoadScript(path);
            Assert.Equal(2, ops.Count);
            Assert.Equal("click", ops[0].Type);
            Assert.Equal("scroll", ops[1].Type);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadScript_SkipsBlankLines()
    {
        var path = WriteScript("", Line(), "", "  ");
        try
        {
            Assert.Single(Replay.LoadScript(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadScript_FailsOnMalformedLineWithLineNumber()
    {
        var path = WriteScript(Line(), "{not json");
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(path));
            Assert.Contains("line 2", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadScript_FailsOnInvalidOperation()
    {
        var path = WriteScript(Line("hover"));
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(path));
            Assert.Contains("unknown operation type", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadScript_FailsWhenEmpty()
    {
        var path = WriteScript("");
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(path));
            Assert.Contains("no operations", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadScript_RejectsOversizedScripts()
    {
        var path = Path.Combine(Path.GetTempPath(), "peapod-big-" + Guid.NewGuid().ToString("N") + ".jsonl");
        try
        {
            using (var fs = File.Create(path))
            {
                fs.SetLength(Replay.MaxScriptBytes + 1);
            }
            var ex = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(path));
            Assert.Contains("exceeds", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DelayFromMs_ClampsAndDefaults()
    {
        Assert.Equal(Replay.DefaultDelay, Replay.DelayFromMs(null));
        Assert.Equal(TimeSpan.Zero, Replay.DelayFromMs(0));
        Assert.Equal(TimeSpan.FromMilliseconds(250), Replay.DelayFromMs(250));
        Assert.Equal(TimeSpan.FromSeconds(5), Replay.DelayFromMs(99999));
        Assert.Equal(TimeSpan.Zero, Replay.DelayFromMs(-5));
    }
}
