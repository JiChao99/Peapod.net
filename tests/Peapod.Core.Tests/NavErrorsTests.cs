using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class NavErrorsTests
{
    [Theory]
    [InlineData(0, "UNKNOWN")]
    [InlineData(7, "TIMEOUT")]
    [InlineData(13, "NAME_NOT_RESOLVED")]
    [InlineData(14, "OPERATION_CANCELED")]
    [InlineData(18, "PROXY_AUTH_REQUIRED")]
    [InlineData(99, "WEB_ERROR_99")]
    public void WebErrorName_MapsWebView2Codes(int code, string name)
        => Assert.Equal(name, NavErrors.WebErrorName(code));

    [Theory]
    [InlineData(-999, "OPERATION_CANCELED")]
    [InlineData(-1001, "TIMEOUT")]
    [InlineData(-1005, "CONNECTION_ABORTED")]
    [InlineData(-1009, "DISCONNECTED")]
    [InlineData(-1204, "CERT_EXPIRED")]
    [InlineData(-1234, "NS_ERROR_-1234")]
    public void NsErrorName_MapsMacOSCodes(int code, string name)
        => Assert.Equal(name, NavErrors.NsErrorName(code));

    [Theory]
    [InlineData(300, "LOAD_FAILED")]
    [InlineData(100, "LOAD_FAILED")]
    [InlineData(301, "CONNECTION_ABORTED")]
    [InlineData(303, "OPERATION_CANCELED")]
    [InlineData(305, "WEBKIT_ERROR_305")]
    public void WebkitErrorName_MapsLinuxCodes(int code, string name)
        => Assert.Equal(name, NavErrors.WebkitErrorName(code));

    [Fact]
    public void SameDocumentUrl_IgnoresFragmentOnly()
    {
        Assert.True(NavErrors.SameDocumentUrl("https://a.com/p", "https://a.com/p#top"));
        Assert.False(NavErrors.SameDocumentUrl("https://a.com/p", "https://a.com/q"));
        Assert.False(NavErrors.SameDocumentUrl("https://a.com/p", "https://b.com/p"));
    }

    [Fact]
    public void InferFailure_PrefersPlatformErrorCodeOverLocalizedDescription()
    {
        // 描述换语言（例如本地化错误文本）也不影响：AwAUI 已透出平台原生错误码。
        var (code, name) = PeapodEngine.InferFailure(
            "https://missing.invalid", "错误描述」（本地化）", 0, platformErrorCode: 13);
        Assert.Equal(13, code);
        Assert.Equal(NavErrors.NavErrorName(13), name);

        // 原生码按运行平台映射；这里只断言原样保留并调用平台映射表。
        var (macCode, macName) = PeapodEngine.InferFailure("https://x", "ignored", 0, platformErrorCode: -1001);
        Assert.Equal(-1001, macCode);
        Assert.Equal(NavErrors.NavErrorName(-1001), macName);

        var (webkitCode, webkitName) = PeapodEngine.InferFailure("https://x", "ignored", 0, platformErrorCode: 300);
        Assert.Equal(300, webkitCode);
        Assert.Equal(NavErrors.NavErrorName(300), webkitName);
    }

    [Fact]
    public void InferFailure_FallsBackWhenPlatformCodeIsUnknown()
    {
        // WebView2 对 HTTP 错误页可能只给 UNKNOWN(0) 或空平台码：退回 HTTP 状态兜底。
        var (code, name) = PeapodEngine.InferFailure("https://a.com/404", "", 404, platformErrorCode: 0);
        Assert.Equal(8, code);
        Assert.Equal("HTTP_INVALID_SERVER_RESPONSE", name);

        var (_, timeoutName) = PeapodEngine.InferFailure("https://a.com", "request timed out", 0, platformErrorCode: null);
        Assert.Equal("TIMEOUT", timeoutName);
    }
}
