using System.Text.Json.Nodes;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class McpTests
{
    private static McpServer NewServer(PeapodEngine engine)
    {
        // 只用 DispatchAsync 做协议级测试：不起监听。
        return new McpServer(engine);
    }

    [Fact]
    public async Task Initialize_ReportsServerInfoAndInstructions()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""");
        Assert.NotNull(body);
        var msg = JsonNode.Parse(body!)!;
        Assert.Equal("2.0", msg["jsonrpc"]!.GetValue<string>());
        Assert.Equal("peapod", msg["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Contains("Peapod opens 1-10 pages", msg["result"]!["instructions"]!.GetValue<string>());
    }

    [Fact]
    public async Task Notifications_ReturnNoBody()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Null(body);
    }

    [Fact]
    public async Task ToolsList_ExposesTheElevenPeapodTools()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var msg = JsonNode.Parse(body!)!;
        var tools = msg["result"]!["tools"]!.AsArray();
        var names = tools.Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Equal(11, names.Count);
        foreach (var expected in new[]
        {
            "peapod_status", "peapod_start", "peapod_stop", "peapod_navigate", "peapod_reload",
            "peapod_set_sync", "peapod_send_operation", "peapod_replay", "peapod_screenshot", "peapod_verify", "peapod_diagnostics",
        })
        {
            Assert.Contains(expected, names);
        }
        foreach (var tool in tools)
        {
            Assert.NotNull(tool!["inputSchema"]);
            Assert.False(string.IsNullOrWhiteSpace(tool!["description"]!.GetValue<string>()));
        }
    }

    [Fact]
    public async Task UnknownMethod_ReturnsMethodNotFound()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync("""{"jsonrpc":"2.0","id":3,"method":"resources/list"}""");
        var msg = JsonNode.Parse(body!)!;
        Assert.Equal(-32601, msg["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task StatusTool_ReturnsIdleSnapshot()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"peapod_status","arguments":{}}}""");
        var msg = JsonNode.Parse(body!)!;
        var text = msg["result"]!["content"]![0]!["text"]!.GetValue<string>();
        var state = JsonNode.Parse(text)!;
        Assert.Equal("idle", state["status"]!.GetValue<string>());
        Assert.Empty(state["pages"]!.AsArray());
    }

    [Fact]
    public async Task StartTool_RejectsBadPageCount()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(
            """
            {"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"peapod_start",
             "arguments":{"pages":[]}}}
            """);
        var msg = JsonNode.Parse(body!)!;
        Assert.True(msg["result"]!["isError"]!.GetValue<bool>());
        var text = msg["result"]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("1", text);
    }

    [Fact]
    public void ResolveStartRequest_AllowsSinglePage()
    {
        var engine = new PeapodEngine();
        var args = JsonNode.Parse("""{"pages":[{"url":"https://a.com"}]}""")!.AsObject();
        var (req, err) = McpTools.ResolveStartRequest(engine, args);
        Assert.Null(err);
        Assert.Single(req!.Pages);
        Assert.Equal("https://a.com", req.Pages[0].Url);
    }

    [Fact]
    public async Task StartTool_RejectsNonHttpPrimaryUrl()
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(
            """
            {"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"peapod_start",
             "arguments":{"pages":[{"url":"ftp://a.com"},{"url":"https://b.com"}]}}}
            """);
        var msg = JsonNode.Parse(body!)!;
        Assert.True(msg["result"]!["isError"]!.GetValue<bool>());
        var text = msg["result"]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("http/https", text);
    }

    [Fact]
    public void ResolveStartRequest_TemplateModeUsesModeDefaults()
    {
        var engine = new PeapodEngine();
        var args = JsonNode.Parse(
            """
            {"template":"https://{host}/{lang}",
             "pages":[{"vars":"host=a.com, lang=en"},{"vars":"host=b.com, lang=de"}],
             "viewMode":"mobile"}
            """)!.AsObject();
        var (req, err) = McpTools.ResolveStartRequest(engine, args);
        Assert.Null(err);
        Assert.Equal("mobile", req!.ViewMode);
        Assert.Equal(UserAgents.MobileUA, req.UserAgent);
        Assert.Equal(390, req.Pages[0].ResW);
        Assert.Equal(844, req.Pages[0].ResH);
        Assert.Equal("https://a.com/en/", req.Pages[0].Url);
        Assert.Equal("Primary", req.Pages[0].Name);
        Assert.Equal("Page 2", req.Pages[1].Name);
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_navigate","arguments":{"url":42}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_set_sync","arguments":{"pageId":"p2","on":"yes"}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_screenshot","arguments":{"timeoutMs":"fast"}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_replay","arguments":{"scriptPath":"x.jsonl","delayMs":true}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_verify","arguments":{"checks":{"kind":"text"}}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_start","arguments":{"pages":[{"url":123}]}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_start","arguments":{"pages":[{"url":"https://a.com","resW":"wide"}]}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"peapod_diagnostics","arguments":{"pageId":9}}}""")]
    public async Task Tools_RejectWrongArgumentTypesWithoutInternalErrors(string request)
    {
        var engine = new PeapodEngine();
        using var server = NewServer(engine);
        var body = await server.DispatchAsync(request);
        var msg = JsonNode.Parse(body!)!;
        Assert.Null(msg["error"]);
        Assert.True(msg["result"]!["isError"]!.GetValue<bool>(), body);
        var text = msg["result"]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.True(text.Contains("must be", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("required", StringComparison.OrdinalIgnoreCase), text);
    }

    [Fact]
    public void ResolveStartRequest_RejectsNonFiniteOrWrongSyncDelay()
    {
        var engine = new PeapodEngine();
        var bad = JsonNode.Parse("""{"pages":[{"url":"https://a.com"}],"syncDelayMs":"slow"}""")!.AsObject();
        var (req, err) = McpTools.ResolveStartRequest(engine, bad);
        Assert.Null(req);
        Assert.Contains("number", err);
        var good = JsonNode.Parse("""{"pages":[{"url":"https://a.com"}],"syncDelayMs":250}""")!.AsObject();
        (req, err) = McpTools.ResolveStartRequest(engine, good);
        Assert.Null(err);
        Assert.Equal(250, req!.SyncDelayMs);
    }

    [Fact]
    public void CaptureTimeoutFromMs_ClampsToSupportedRange()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), McpTools.CaptureTimeoutFromMs(0));
        Assert.Equal(TimeSpan.FromSeconds(1), McpTools.CaptureTimeoutFromMs(1));
        Assert.Equal(TimeSpan.FromSeconds(60), McpTools.CaptureTimeoutFromMs(120000));
        Assert.Equal(TimeSpan.FromSeconds(2), McpTools.CaptureTimeoutFromMs(2000));
    }

    [Theory]
    [InlineData(0, "UNKNOWN")]
    [InlineData(7, "TIMEOUT")]
    public void DiagnosticsErrorNamesSurviveRoundTrip(int code, string name)
    {
        // navError 是诊断载荷的一部分，必须是稳定标签而不是平台原始码。
        var failure = new NavFailure("https://a.com", code, name, "boom");
        var json = System.Text.Json.JsonSerializer.Serialize(failure, Json.Options);
        var back = System.Text.Json.JsonSerializer.Deserialize<NavFailure>(json, Json.Options)!;
        Assert.Equal(name, back.Name);
        Assert.Equal(code, back.Code);
    }
}
