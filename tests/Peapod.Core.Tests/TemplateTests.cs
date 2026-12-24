using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class TemplateTests
{
    [Fact]
    public void ParseVars_ReadsAssignmentsAndWhitespace()
    {
        var (vars, bad) = Template.ParseVars("host=a.com, lang=en");
        Assert.Equal(string.Empty, bad);
        Assert.Equal("a.com", vars["host"]);
        Assert.Equal("en", vars["lang"]);

        (vars, bad) = Template.ParseVars(" host = a.com \n lang=en ");
        Assert.Equal(string.Empty, bad);
        Assert.Equal("a.com", vars["host"]);
        Assert.Equal("en", vars["lang"]);
    }

    [Theory]
    [InlineData("host=a.com, oops", "oops")]
    [InlineData("=a.com", "=a.com")]
    public void ParseVars_RejectsMalformedTokens(string input, string expected)
    {
        var (_, bad) = Template.ParseVars(input);
        Assert.Equal(expected, bad);
    }

    [Fact]
    public void ParseVars_EmptyInputYieldsNoVars()
    {
        var (vars, bad) = Template.ParseVars("");
        Assert.Equal(string.Empty, bad);
        Assert.Empty(vars);
    }

    [Fact]
    public void Render_SubstitutesPlaceholders()
    {
        var (rendered, missing) = Template.Render(
            "https://{host}/{lang}",
            new Dictionary<string, string> { ["host"] = "a.com", ["lang"] = "en" });
        Assert.Equal("https://a.com/en", rendered);
        Assert.Empty(missing);
    }

    [Fact]
    public void Render_ReportsMissingPlaceholders()
    {
        var (rendered, missing) = Template.Render(
            "https://{host}/{lang}",
            new Dictionary<string, string> { ["host"] = "a.com" });
        Assert.Equal(["lang"], missing);
        Assert.Contains("{lang}", rendered);
    }

    [Fact]
    public void Render_NoPlaceholdersIsPassThrough()
    {
        var (rendered, missing) = Template.Render("https://a.com", null);
        Assert.Equal("https://a.com", rendered);
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("https://a.com/en", "https://a.com/en", true)]
    [InlineData("https://a.com/en/", "https://a.com/en", true)]
    [InlineData("https://a.com/", "https://a.com", true)]
    [InlineData("https://a.com/en//", "https://a.com/en", true)]
    [InlineData("https://a.com/?lang=en", "https://a.com?lang=en", true)]
    [InlineData("https://a.com/?", "", false)]
    [InlineData("https://a.com/en#frag", "", false)]
    // 裸 '#' 有空片段，但同样会吞掉追加的路径。
    [InlineData("https://a.com/en#", "", false)]
    [InlineData("https://a.com#", "", false)]
    // origin 按普通模式归一化，路径前缀保留。
    [InlineData("https://EXAMPLE.com:443/en", "https://example.com/en", true)]
    [InlineData("https://Example.COM/en/", "https://example.com/en", true)]
    [InlineData("http://EXAMPLE.com:80/en", "http://example.com/en", true)]
    [InlineData("https://EXAMPLE.com:8443/en", "https://example.com:8443/en", true)]
    [InlineData("https://EXAMPLE.com:443/EN", "https://example.com/EN", true)]
    public void CleanBase_NormalizesAndRejectsQueryOrFragment(string input, string expected, bool ok)
    {
        var (clean, success) = Template.CleanBase(input);
        Assert.Equal(ok, success);
        Assert.Equal(expected, clean);
    }

    [Fact]
    public void Preview_RendersPathAndReportsMissingVars()
    {
        var cfg = new PageConfig { Vars = "host=a.com, lang=en", Url = "shop" };
        Assert.Equal("https://a.com/en/shop", Template.Preview("https://{host}/{lang}", cfg.Vars, cfg.Url));
        Assert.Contains("lang", Template.Preview("https://{host}/{lang}", "host=a.com", cfg.Url));
        // 尾斜杠模板不得出现双斜杠。
        Assert.Equal("https://a.com/en/shop",
            Template.Preview("https://{host}/{lang}/", "host=a.com, lang=en", "/shop"));
        // 查询串基址要报错，而不是拼出 https://a.com/?lang=en/shop
        Assert.Equal("https://a.com/shop?lang=en",
            Template.Preview("https://{host}/?lang={lang}", "host=a.com, lang=en", "/shop"));
    }
}
