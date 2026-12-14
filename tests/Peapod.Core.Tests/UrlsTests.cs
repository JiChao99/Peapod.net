using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class UrlsTests
{
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/path?a=1#b")]
    [InlineData("https://example.com:8443/x")]
    public void Validate_AcceptsHttpUrls(string url)
        => Assert.Null(Urls.Validate(url, "en"));

    [Theory]
    [InlineData("")]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@example.com")]
    [InlineData("https:///nohost")]
    public void Validate_RejectsUnsafeUrls(string url)
        => Assert.NotNull(Urls.Validate(url, "en"));

    [Fact]
    public void Validate_ErrorMessagesAreLocalized()
    {
        Assert.Equal("仅支持 http/https", Urls.Validate("ftp://x.com", "zh"));
        Assert.Equal("Only http/https supported", Urls.Validate("ftp://x.com", "en"));
    }

    [Theory]
    [InlineData("https://EXAMPLE.com:443/x", "https://example.com")]
    [InlineData("https://example.com", "https://example.com")]
    [InlineData("http://example.com:80/", "http://example.com")]
    [InlineData("https://example.com:8443/x", "https://example.com:8443")]
    [InlineData("http://localhost:3000/a", "http://localhost:3000")]
    public void OriginOf_NormalizesHostAndDefaultPort(string input, string expected)
        => Assert.Equal(expected, Urls.OriginOf(input));
}
