using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class CliShimTests
{
    private static string WriteDiscovery(string dir, string url, string token)
    {
        var path = Path.Combine(dir, "Peapod", "mcp.json");
        McpDiscoveryFile.Write(path, url, token);
        return path;
    }

    [Fact]
    public void CliSkill_PrintsEmbeddedSkillAndVersion()
    {
        Assert.True(Cli.SkillIsPeapod(Cli.SkillText));
        Assert.Contains("peapod_verify", Cli.SkillText);

        var stdout = new StringWriter();
        var stderr = new StringWriter();
        Assert.True(Cli.TryRun(["skill"], TextReader.Null, stdout, stderr, out var code));
        Assert.Equal(0, code);
        Assert.Equal(Cli.SkillText, stdout.ToString());

        stdout = new StringWriter();
        Assert.True(Cli.TryRun(["--version"], TextReader.Null, stdout, stderr, out code));
        Assert.Equal(0, code);
        Assert.Equal(Cli.AppVersion, stdout.ToString().Trim());

        Assert.False(Cli.TryRun(["some-gui-arg"], TextReader.Null, stdout, stderr, out _));
    }

    [Fact]
    public void CliSkillInstall_PreservesNonPeapodSkill()
    {
        var root = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dirs = new[]
            {
                Path.Combine(root, "claude", "peapod"),
                Path.Combine(root, "agents", "peapod"),
            };
            var (installed, skipped, error) = Cli.InstallSkill(dirs);
            Assert.Null(error);
            Assert.Equal(2, installed.Count);
            Assert.Empty(skipped);
            foreach (var dir in dirs)
            {
                Assert.Equal(Cli.SkillText, File.ReadAllText(Path.Combine(dir, "SKILL.md")));
            }

            var customDir = Path.Combine(root, "custom");
            Directory.CreateDirectory(customDir);
            var customPath = Path.Combine(customDir, "SKILL.md");
            File.WriteAllText(customPath, "---\nname: other\n---\nkeep me\n");
            (installed, skipped, error) = Cli.InstallSkill([customDir]);
            Assert.Null(error);
            Assert.Empty(installed);
            Assert.Single(skipped);
            Assert.Contains("keep me", File.ReadAllText(customPath));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Theory]
    [InlineData("---\nname: \"peapod\"\n---\nbody\n", true)]
    [InlineData("---\nname: peapod # ours\n---\nbody\n", true)]
    [InlineData("---\nname: other\ndescription: |\n  name: peapod\n---\nbody\n", false)]
    [InlineData("---\r\nname: peapod\r\n---\r\nbody\r\n", true)]
    public void SkillIsPeapod_ParsesFrontMatterNameOnly(string data, bool want)
    {
        Assert.Equal(want, Cli.SkillIsPeapod(data));
    }

    [Fact]
    public void McpDiscovery_RequiresLoopbackAndCredentials()
    {
        var dir = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "mcp.json");
            foreach (var (url, ok) in new (string, bool)[]
            {
                ("http://127.0.0.1:1234/mcp/", true),
                ("http://localhost:1234/mcp/", true),
                ("http://[::1]:1234/mcp/", true),
                ("http://example.com/mcp/", false),
                ("https://10.0.0.1/mcp/", false),
                ("http://user@127.0.0.1:1234/mcp/", false),
            })
            {
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { url, token = "tok" }));
                var threw = false;
                try
                {
                    var d = McpDiscoveryFile.Read(path);
                    Assert.Equal("tok", d.Token);
                }
                catch (InvalidDataException)
                {
                    threw = true;
                }
                Assert.Equal(!ok, threw);
            }
            File.WriteAllText(path, """{"url":"http://127.0.0.1:1/mcp/","token":""}""");
            Assert.Throws<InvalidDataException>(() => McpDiscoveryFile.Read(path));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task McpShim_DefersAppStartUntilToolCall()
    {
        const string token = "test-token";
        using var upstream = new FakeUpstream(token);
        var dir = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        var discPath = Path.Combine(dir, "Peapod", "mcp.json");
        var starts = 0;
        try
        {
            var input = new StringBuilder();
            input.Append("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""").Append('\n');
            input.Append("""{"jsonrpc":"2.0","method":"notifications/initialized"}""").Append('\n');
            input.Append("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""").Append('\n');
            input.Append("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"peapod_status","arguments":{}}}""").Append('\n');
            input.Append("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"peapod_status","arguments":{}}}""").Append('\n');
            using var shim = new McpShim(new StringReader(input.ToString()), new StringWriter(), new StringWriter(), discPath, () =>
            {
                starts++;
                WriteDiscovery(dir, upstream.Url, token);
                return Task.CompletedTask;
            });
            shim.StartupWait = TimeSpan.FromSeconds(5);
            shim.ProbeWait = TimeSpan.FromMilliseconds(500);
            Assert.Equal(0, shim.Run());
            Assert.Equal(1, starts);
            Assert.Equal(2, upstream.PostCount);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task McpShim_UsesLiveEndpointWithoutStartingApp()
    {
        const string token = "live-token";
        using var upstream = new FakeUpstream(token);
        var dir = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var discPath = WriteDiscovery(dir, upstream.Url, token);
            var starts = 0;
            var stdout = new StringWriter();
            using var shim = new McpShim(
                new StringReader("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"peapod_status","arguments":{}}}"""),
                stdout, new StringWriter(), discPath, () =>
                {
                    starts++;
                    return Task.CompletedTask;
                });
            shim.StartupWait = TimeSpan.FromSeconds(2);
            Assert.Equal(0, shim.Run());
            Assert.Equal(0, starts);
            var response = JsonNode.Parse(stdout.ToString().Trim())!;
            Assert.Contains("status-ok", response.ToJsonString());
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task McpShim_ReturnsErrorOnUpstreamHttpError()
    {
        using var upstream = new FakeUpstream("good-token", rejectAuth: true);
        var dir = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var discPath = WriteDiscovery(dir, upstream.Url, "good-token");
            var stdout = new StringWriter();
            using var shim = new McpShim(
                new StringReader("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"peapod_status","arguments":{}}}"""),
                stdout, new StringWriter(), discPath);
            shim.StartupWait = TimeSpan.FromSeconds(2);
            Assert.Equal(0, shim.Run());
            var msg = JsonNode.Parse(stdout.ToString().Trim())!;
            Assert.Equal(3, msg["id"]!.GetValue<int>());
            var err = msg["error"]!["message"]!.GetValue<string>();
            Assert.True(err.Contains("401") || err.Contains("Unauthorized"), err);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void StartLock_PreventsDuplicateStartsAndRecoversStale()
    {
        var dir = Path.Combine(Path.GetTempPath(), "peapod-test-" + Guid.NewGuid().ToString("N"));
        var discPath = Path.Combine(dir, "Peapod", "mcp.json");
        try
        {
            using var a = new McpShim(TextReader.Null, new StringWriter(), new StringWriter(), discPath);
            using var b = new McpShim(TextReader.Null, new StringWriter(), new StringWriter(), discPath);
            var (releaseA, okA) = a.AcquireStartLock();
            Assert.True(okA);
            var (_, okB) = b.AcquireStartLock();
            Assert.False(okB);
            releaseA();
            var (releaseB, okB2) = b.AcquireStartLock();
            Assert.True(okB2);
            releaseB();

            var lockPath = Path.Combine(dir, "Peapod", "mcp-start.lock");
            File.WriteAllText(lockPath, "old");
            File.SetLastWriteTimeUtc(lockPath, DateTime.UtcNow.AddHours(-1));
            var (releaseC, okC) = a.AcquireStartLock();
            Assert.True(okC);
            releaseC();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    /// <summary>测试用最小上游：GET 返回探活 400，POST 带 token 时返回工具结果。</summary>
    private sealed class FakeUpstream : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly string _token;
        private readonly bool _rejectAuth;
        private readonly Task _loop;
        public int PostCount;

        public FakeUpstream(string token, bool rejectAuth = false)
        {
            _token = token;
            _rejectAuth = rejectAuth;
            var port = FreePort();
            Url = $"http://127.0.0.1:{port}/mcp/";
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _loop = Task.Run(AcceptLoopAsync);
        }

        public string Url { get; }

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private async Task AcceptLoopAsync()
        {
            while (true)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch
                {
                    return;
                }
                _ = Task.Run(() => HandleAsync(ctx));
            }
        }

        private async Task HandleAsync(HttpListenerContext ctx)
        {
            try
            {
                var req = ctx.Request;
                var res = ctx.Response;
                if (req.HttpMethod == "GET")
                {
                    res.StatusCode = 400;
                    await WriteAsync(res, "Accept must contain 'text/event-stream' for GET requests").ConfigureAwait(false);
                    return;
                }
                if (_rejectAuth || req.Headers["Authorization"] != "Bearer " + _token)
                {
                    res.StatusCode = 401;
                    await WriteAsync(res, "invalid token").ConfigureAwait(false);
                    return;
                }
                Interlocked.Increment(ref PostCount);
                using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                var msg = JsonNode.Parse(body)!.AsObject();
                var id = msg["id"]?.DeepClone();
                var reply = new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = id,
                    ["result"] = new JsonObject
                    {
                        ["content"] = new JsonArray
                        {
                            new JsonObject { ["type"] = "text", ["text"] = "status-ok" },
                        },
                    },
                };
                res.StatusCode = 200;
                res.ContentType = "application/json; charset=utf-8";
                await WriteAsync(res, reply.ToJsonString()).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        private static async Task WriteAsync(HttpListenerResponse res, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
            res.Close();
        }

        public void Dispose()
        {
            try
            {
                _listener.Stop();
                _listener.Close();
            }
            catch
            {
            }
        }
    }
}
