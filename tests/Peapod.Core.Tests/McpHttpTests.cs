using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class McpHttpTests
{
    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static HttpClient Client()
    {
        var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
        return new HttpClient(handler);
    }

    [Fact]
    public async Task Endpoint_EnforcesAuthOrderOriginProbeAndMethodRules()
    {
        var port = FreePort();
        var url = $"http://127.0.0.1:{port}/mcp/";
        var token = "secret-token";
        var engine = new PeapodEngine();
        using var server = new McpServer(engine, url, token);
        using var client = Client();

        // Unauthenticated methods must get 401 before method routing (no method oracle).
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Put })
        {
            using var req = new HttpRequestMessage(method, url);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // Wrong token also 401.
        using (var req = new HttpRequestMessage(HttpMethod.Post, url))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "wrong");
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // GET probe contract: 400 with Accept + text/event-stream guidance.
        using (var req = new HttpRequestMessage(HttpMethod.Get, url))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Contains("Accept", body, StringComparison.Ordinal);
            Assert.Contains("text/event-stream", body, StringComparison.Ordinal);
        }

        // PUT authenticated -> 405 + Allow header.
        using (var req = new HttpRequestMessage(HttpMethod.Put, url))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, resp.StatusCode);
            Assert.Contains("POST", resp.Content.Headers.Allow);
        }

        // Cross-origin lookalikes and wrong ports are rejected.
        foreach (var origin in new[] { "http://localhost.evil.com", $"http://127.0.0.1:{FreePortOther(port)}", "null" })
        {
            using var req = JsonPost(url, token, origin);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        // Matching loopback origin succeeds.
        using (var req = JsonPost(url, token, $"http://127.0.0.1:{port}"))
        using (var resp = await client.SendAsync(req))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Contains("Peapod opens 1-10 pages", body);
        }

        // Oversized body is rejected with 413.
        using (var req = new HttpRequestMessage(HttpMethod.Post, url))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Content = new ByteArrayContent(new byte[(1 << 20) + 16]);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            try
            {
                using var resp = await client.SendAsync(req);
                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            }
            catch (HttpRequestException)
            {
                // 部分平台在服务端提前关闭连接时表现为连接重置；服务端侧仍需已拒绝超大请求。
            }
        }
    }

    private static int FreePortOther(int port)
    {
        for (var i = 0; i < 100; i++)
        {
            var candidate = FreePort();
            if (candidate != port)
            {
                return candidate;
            }
        }
        return port == 65535 ? 65534 : port + 1;
    }

    private static HttpRequestMessage JsonPost(string url, string token, string origin)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.TryAddWithoutValidation("Origin", origin);
        req.Content = new StringContent(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""",
            Encoding.UTF8, "application/json");
        return req;
    }
}
