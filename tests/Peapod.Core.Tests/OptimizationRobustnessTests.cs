using System.Text;
using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class OptimizationRobustnessTests
{
    [Fact]
    public void ReplayLoadScript_HandlesBomCrlfAndRejectsOversizedLinesOrTooManyOps()
    {
        var dir = Path.Combine(Path.GetTempPath(), "peapod-replay-hard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var line = JsonSerializer.Serialize(new ScriptLine(
                1, "2026-01-01T00:00:00Z", "guest", "https://a.com/",
                new Operation { Type = "click", Anchor = new Anchor("css", "#go"), Timestamp = 1 }), Json.Compact);
            var bomPath = Path.Combine(dir, "bom.jsonl");
            File.WriteAllText(bomPath, line + "\r\n" + line + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Assert.Equal(2, Replay.LoadScript(bomPath).Count);

            var longPath = Path.Combine(dir, "long.jsonl");
            File.WriteAllText(longPath, new string('x', Replay.MaxLineBytes + 1) + "\n");
            var longEx = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(longPath));
            Assert.Contains("exceeds", longEx.Message);

            var manyPath = Path.Combine(dir, "many.jsonl");
            using (var w = new StreamWriter(manyPath, false, new UTF8Encoding(false)))
            {
                for (var i = 0; i <= Replay.MaxOperations; i++)
                {
                    w.Write(line);
                    w.Write('\n');
                }
            }
            var manyEx = Assert.Throws<InvalidDataException>(() => Replay.LoadScript(manyPath));
            Assert.Contains("operations", manyEx.Message);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void EvidenceScan_SurvivesMalformedMetadataAndCapsItems()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-evidence-hard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var shots = Path.Combine(root, "screenshots", "shot_20260101-000000");
            Directory.CreateDirectory(shots);
            File.WriteAllBytes(Path.Combine(shots, "a.png"), [1, 2, 3]);

            var rec1 = Path.Combine(root, "recordings", "recording_20260101-000001");
            Directory.CreateDirectory(rec1);
            File.WriteAllText(Path.Combine(rec1, "summary.json"), """{"operations":"many","endedAt":123}""");
            var rec2 = Path.Combine(root, "recordings", "recording_20260101-000002");
            Directory.CreateDirectory(rec2);
            File.WriteAllText(Path.Combine(rec2, "summary.json"), "{not json");
            var rec3 = Path.Combine(root, "recordings", "recording_20260101-000003");
            Directory.CreateDirectory(rec3);
            File.WriteAllText(Path.Combine(rec3, "summary.json"), new string(' ', (int)Evidence.MaxMetadataBytes + 10));

            var ver = Path.Combine(root, "verifications", "verification_20260101-000004");
            Directory.CreateDirectory(ver);
            File.WriteAllText(Path.Combine(ver, "verification.json"), """{"status":5,"endedAt":[],"pages":{}}""");

            var items = Evidence.ScanAt(root, "en");
            Assert.Equal(5, items.Count);
            Assert.Contains(items, i => i.Kind == "screenshot");
            Assert.Contains(items, i => i.Kind == "verification");
            Assert.Equal(3, items.Count(i => i.Kind == "recording"));
            Assert.All(items.Where(i => i.Kind == "recording" && i.Title.EndsWith("000001", StringComparison.Ordinal)),
                i => Assert.Equal("", i.Meta));

            for (var i = 0; i < 100; i++)
            {
                Directory.CreateDirectory(Path.Combine(root, "screenshots", "extra_" + i.ToString("D3")));
            }
            Assert.True(Evidence.ScanAt(root, "en").Count <= Evidence.MaxPerKind);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Artifacts_SanitizeReservedNamesAndAvoidBatchDirCollisions()
    {
        Assert.Equal("_CON", Artifacts.SanitizeFileName("CON"));
        Assert.Equal("_aux.txt", Artifacts.SanitizeFileName("aux.txt"));
        Assert.Equal("name", Artifacts.SanitizeFileName("  name.  "));
        Assert.Equal("", Artifacts.SanitizeFileName("..."));
        Assert.Equal("a_b", Artifacts.SanitizeFileName("a/b"));
        Assert.Equal("a_b", Artifacts.SanitizeFileName("a\u0001b"));
        Assert.True(Artifacts.IsReservedDeviceName("NUL.tar"));

        var root = Path.Combine(Path.GetTempPath(), "peapod-batch-" + Guid.NewGuid().ToString("N"));
        try
        {
            var a = Artifacts.BatchDir(root, "run");
            var b = Artifacts.BatchDir(root, "run");
            Assert.NotEqual(a, b);
            Assert.True(Directory.Exists(a));
            Assert.True(Directory.Exists(b));
            Assert.True(a.EndsWith("run_" + a.Split('_')[^1], StringComparison.Ordinal) ||
                        a.Contains("_2", StringComparison.Ordinal) || b.Contains("_2", StringComparison.Ordinal));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ProfileAndRecentStores_RejectUnsafeNamesAndCorruptFiles()
    {
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName(""));
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName(new string('x', ProfileStore.MaxNameLength + 1)));
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName("CON"));
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName("a/b"));
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName("bad\nname"));
        Assert.Throws<ArgumentException>(() => ProfileStore.ValidateName("trailing."));
        Assert.Equal("My Setup", ProfileStore.ValidateName("  My Setup  "));

        var root = Path.Combine(Path.GetTempPath(), "peapod-store-hard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.Throws<ArgumentException>(() => ProfileStore.Save("bad/name", new ProfileData(), root));
            Assert.False(ProfileStore.Delete("bad/name", root));
            File.WriteAllText(Path.Combine(root, "ok.json"), "{}");
            File.WriteAllText(Path.Combine(root, ".hidden.json"), "{}");
            File.WriteAllText(Path.Combine(root, "notes.txt"), "x");
            Assert.Equal(["ok"], ProfileStore.List(root));
            File.WriteAllText(Path.Combine(root, "broken.json"), "{bad");
            Assert.Throws<InvalidDataException>(() => ProfileStore.Load("broken", root));

            var recentPath = RecentTaskStore.PathFor(root);
            File.WriteAllText(recentPath, "{bad json");
            Assert.Empty(RecentTaskStore.Load(root));

            var nullPages = new RecentTask { Title = "bad", Profile = new ProfileData { Pages = null! } };
            var nullPage = new RecentTask { Title = "bad2", Profile = new ProfileData { Pages = [null!] } };
            Assert.Empty(RecentTaskStore.Sanitize([nullPages, nullPage, null!]));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Urls_RejectControlWhitespaceBackslashAndOverlongValues()
    {
        Assert.NotNull(Urls.Validate("https://example.com/a b", "en"));
        Assert.NotNull(Urls.Validate("https://example.com/\n", "en"));
        Assert.NotNull(Urls.Validate("https://example.com\\@evil.com", "en"));
        Assert.NotNull(Urls.Validate("https://example.com/" + new string('a', Urls.MaxUrlLength), "en"));
        Assert.Null(Urls.Validate("  https://example.com/a%20b  ", "en"));
    }
}
