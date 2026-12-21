using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class VerificationBatchTests
{
    [Fact]
    public void Normalize_AppliesDefaultsAndValidates()
    {
        var (checks, timeout, err) = Verification.Normalize(new VerificationRequest
        {
            Checks =
            [
                new VerificationCheck { Kind = "text", Value = "hello" },
                new VerificationCheck { Kind = "dom", Selector = "#ok" },
                new VerificationCheck { Kind = "http", Operator = "equals", Value = "200" },
            ],
            TimeoutMs = 1000,
        }, "en");
        Assert.Null(err);
        Assert.Equal(1000, timeout.TotalMilliseconds);
        Assert.Equal("contains", checks[0].Operator);
        Assert.Equal("visible", checks[1].Operator);
        Assert.Equal("200", checks[2].Value);

        var (_, _, bad) = Verification.Normalize(new VerificationRequest
        {
            Checks = [new VerificationCheck { Kind = "dom" }],
        }, "en");
        Assert.NotNull(bad);

        var (_, _, tooMany) = Verification.Normalize(new VerificationRequest
        {
            Checks = Enumerable.Range(0, 6).Select(_ => new VerificationCheck { Kind = "text", Value = "x" }).ToList(),
        }, "en");
        Assert.NotNull(tooMany);
    }

    [Fact]
    public void Evaluate_ChecksAllKinds()
    {
        var checks = new List<VerificationCheck>
        {
            new() { Kind = "text", Operator = "contains", Value = "Hello world" },
            new() { Kind = "text", Selector = "#note", Operator = "equals", Value = "note" },
            new() { Kind = "dom", Selector = "#ok", Operator = "visible" },
            new() { Kind = "url", Operator = "contains", Value = "/success" },
            new() { Kind = "http", Operator = "equals", Value = "200" },
            new() { Kind = "console", Operator = "clean" },
        };
        // Normalize rejects >5, so evaluate 5 at a time.
        var obs = new VerificationObservation
        {
            Href = "https://x.test/success",
            ReadyState = "complete",
            HttpStatus = 200,
            Text = "Hello   world",
            ConsoleErrors = [],
            DiagnosticsAvailable = true,
            Checks =
            [
                new VerificationObservedCheck { Index = 0 },
                new VerificationObservedCheck { Index = 1, Exists = true, Visible = true, Text = "note" },
                new VerificationObservedCheck { Index = 2, Exists = true, Visible = true },
            ],
        };
        var results = Verification.Evaluate(checks.Take(5).ToList(), obs);
        Assert.All(results, r => Assert.True(r.Pass, $"{r.Kind}: {r.Actual} {r.Error}"));
        Assert.Equal("200", results[4].Actual);

        var console = Verification.Evaluate([checks[5]], obs);
        Assert.True(console[0].Pass);
        obs.ConsoleErrors.Add("boom");
        Assert.False(Verification.Evaluate([checks[5]], obs)[0].Pass);
    }

    [Theory]
    [InlineData("页面应包含下单成功", "text", "contains", "下单成功")]
    [InlineData("页面不包含失败", "text", "not_contains", "失败")]
    [InlineData("页面应包含下单成功，并且 URL 包含 /success", "text", "contains", "下单成功")]
    [InlineData("page should contain Welcome", "text", "contains", "Welcome")]
    [InlineData("元素 #submit 可见", "dom", "visible", "")]
    [InlineData("selector #modal exists", "dom", "exists", "")]
    public void VerifyNl_ParsesCommonAssertions(string text, string kind, string op, string value)
    {
        var (checks, bad) = VerifyNl.Parse(text);
        Assert.Null(bad);
        Assert.NotEmpty(checks);
        Assert.Equal(kind, checks[0].Kind);
        Assert.Equal(op, checks[0].Operator);
        if (value.Length > 0)
        {
            Assert.Equal(value, checks[0].Value);
        }
    }

    [Fact]
    public void VerifyNl_ParsesUrlHttpConsoleAndReportsUnknown()
    {
        var (checks, bad) = VerifyNl.Parse("URL 包含 /success; 状态码 200; Console 无错误");
        Assert.Null(bad);
        Assert.Equal(3, checks.Count);
        Assert.Equal("url", checks[0].Kind);
        Assert.Equal("http", checks[1].Kind);
        Assert.Equal("200", checks[1].Value);
        Assert.Equal("console", checks[2].Kind);

        var (none, unknown) = VerifyNl.Parse("今天天气不错");
        Assert.Empty(none);
        Assert.Equal("今天天气不错", unknown);
    }

    [Fact]
    public void PageDiff_DetectsChangedLinesAndTitle()
    {
        var snaps = new List<PageDiffSnapshot>
        {
            new() { Id = "p1", Name = "Primary", Url = "https://a.test/", Title = "Shop", Text = "Hello\nWorld\nOnly primary" },
            new() { Id = "p2", Name = "Follower", Url = "https://b.test/", Title = "Shop", Text = "Hello\nWorld" },
            new() { Id = "p3", Name = "Other", Url = "https://c.test/", Title = "Other", Text = "Hello\nWorld\nOnly primary" },
        };
        var result = PageDiff.Compute(snaps);
        Assert.Equal(3, result.Pages.Count);
        Assert.False(result.Pages[0].Different);
        Assert.True(result.Pages[1].Different);
        Assert.Equal(1, result.Pages[1].Missing);
        Assert.True(result.Pages[2].Different);
        Assert.True(result.Pages[2].TitleDifferent);
        Assert.Equal(2, result.DifferentCount);
    }

    [Fact]
    public void Evidence_ScanAtMergesArtifactKindsNewestFirst()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-evidence-" + Guid.NewGuid().ToString("N"));
        try
        {
            var shotDir = Path.Combine(root, "screenshots", "batch_20261221-101010");
            Directory.CreateDirectory(shotDir);
            File.WriteAllBytes(Path.Combine(shotDir, "a.png"), [1, 2, 3]);
            var recDir = Path.Combine(root, "recordings", "recording_20261221-111111");
            Directory.CreateDirectory(recDir);
            File.WriteAllText(Path.Combine(recDir, "summary.json"), """{"operations":4,"endedAt":"2026-12-21T11:11:11.0000000Z"}""");
            var verDir = Path.Combine(root, "verifications", "verification_20261221-121212-abcd");
            Directory.CreateDirectory(verDir);
            File.WriteAllText(Path.Combine(verDir, "verification.json"), """{"status":"pass","pages":[{},{}],"endedAt":"2026-12-21T12:12:12.0000000Z"}""");
            File.WriteAllText(Path.Combine(verDir, "report.html"), "<html></html>");

            var items = Evidence.ScanAt(root, "en");
            Assert.Equal(3, items.Count);
            Assert.Equal("verification", items[0].Kind);
            Assert.False(items[0].IsDir);
            Assert.Contains("2 pages", items[0].Meta);
            Assert.Equal("recording", items[1].Kind);
            Assert.Contains("4 operations", items[1].Meta);
            Assert.Equal("screenshot", items[2].Kind);
            Assert.Contains("1 images", items[2].Meta);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
