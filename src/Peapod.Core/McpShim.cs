using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Peapod.Core;

/// <summary>
/// stdio MCP 桥接（对应 Go 版 mcp_shim.go）：本地回答 initialize / tools/list，
/// 只有第一次真正调用工具时才读取发现文件并按需启动 Peapod，再把调用转发到本机 HTTP 端点。
/// </summary>
public sealed class McpShim : IDisposable
{
    public static readonly TimeSpan DefaultStartupWait = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan DefaultProbeWait = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(180);
    public static readonly TimeSpan DefaultStartLockStale = TimeSpan.FromSeconds(30);

    private readonly TextReader _stdin;
    private readonly TextWriter _stdout;
    private readonly TextWriter _stderr;
    private readonly string _discoveryPath;
    private readonly Func<Task>? _startApp;
    private readonly HttpClient _http;
    private McpDiscovery? _disc;

    public McpShim(TextReader stdin, TextWriter stdout, TextWriter stderr, string discoveryPath, Func<Task>? startApp = null)
    {
        _stdin = stdin;
        _stdout = stdout;
        _stderr = stderr;
        _discoveryPath = discoveryPath;
        _startApp = startApp;
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60),
        };
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal TimeSpan StartupWait { get; set; } = DefaultStartupWait;
    internal TimeSpan ProbeWait { get; set; } = DefaultProbeWait;
    internal TimeSpan RequestTimeout { get; set; } = DefaultRequestTimeout;
    internal TimeSpan StartLockStale { get; set; } = DefaultStartLockStale;

    /// <summary>运行 stdio 循环，直到 stdin 关闭；返回进程退出码。</summary>
    public int Run()
    {
        try
        {
            while (true)
            {
                var line = _stdin.ReadLine();
                if (line is null)
                {
                    return 0;
                }
                if (line.Length == 0)
                {
                    continue;
                }
                string? response;
                try
                {
                    response = DispatchAsync(line).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    response = ErrorBody(null, -32603, ex.Message);
                }
                if (response is null)
                {
                    continue;
                }
                _stdout.Write(response);
                _stdout.Write('\n');
                _stdout.Flush();
            }
        }
        catch (Exception ex)
        {
            try
            {
                _stderr.WriteLine("peapod MCP bridge: " + ex.Message);
            }
            catch
            {
            }
            return 1;
        }
    }

    internal async Task<string?> DispatchAsync(string body)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch (JsonException ex)
        {
            return ErrorBody(null, -32700, "parse error: " + ex.Message);
        }
        if (root is JsonArray batch)
        {
            var parts = new List<string>();
            foreach (var item in batch)
            {
                var one = await DispatchOneAsync(item).ConfigureAwait(false);
                if (one is not null)
                {
                    parts.Add(one);
                }
            }
            return parts.Count == 0 ? null : "[" + string.Join(",", parts) + "]";
        }
        return await DispatchOneAsync(root).ConfigureAwait(false);
    }

    private async Task<string?> DispatchOneAsync(JsonNode? node)
    {
        if (node is not JsonObject msg)
        {
            return ErrorBody(null, -32600, "invalid request");
        }
        var hasId = msg.TryGetPropertyValue("id", out var idNode) && idNode is not null;
        var id = hasId ? idNode!.DeepClone() : null;
        var method = TryGetString(msg, "method") ?? string.Empty;

        if (method.StartsWith("notifications/", StringComparison.Ordinal))
        {
            return null;
        }

        switch (method)
        {
            case "initialize":
            {
                var result = new JsonObject
                {
                    ["protocolVersion"] = "2025-06-18",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject
                    {
                        ["name"] = "peapod",
                        ["title"] = "Peapod",
                        ["version"] = Cli.AppVersion,
                    },
                    ["instructions"] = McpServer.Instructions,
                };
                return ResultBody(id, result);
            }
            case "ping":
                return ResultBody(id, new JsonObject());
            case "tools/list":
            {
                var tools = new JsonArray();
                foreach (var tool in McpTools.All)
                {
                    tools.Add(new JsonObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["inputSchema"] = JsonNode.Parse(tool.Schema),
                    });
                }
                return ResultBody(id, new JsonObject { ["tools"] = tools });
            }
            case "tools/call":
            {
                if (msg["params"] is not JsonObject parameters ||
                    TryGetString(parameters, "name") is not { Length: > 0 } name)
                {
                    return ErrorBody(id, -32602, "invalid params: tools/call requires a tool name");
                }
                if (parameters["arguments"] is { } argsNode && argsNode is not JsonObject)
                {
                    return ErrorBody(id, -32602, "invalid params: arguments must be an object");
                }
                try
                {
                    var response = await ForwardAsync(msg).ConfigureAwait(false);
                    return response;
                }
                catch (Exception ex)
                {
                    return ErrorBody(id, -32603, ex.Message);
                }
            }
            default:
                return ErrorBody(id, -32601, "method not found: " + method);
        }
    }

    private async Task<string> ForwardAsync(JsonObject request)
    {
        McpDiscovery disc = await EnsureReadyAsync().ConfigureAwait(false);
        try
        {
            return await PostAsync(disc, request.ToJsonString()).ConfigureAwait(false);
        }
        catch
        {
            // 下次调用会重新读取发现文件，适配应用重启后的新端口/token。
            _disc = null;
            throw;
        }
    }

    internal async Task<McpDiscovery> EnsureReadyAsync()
    {
        if (_disc is { } cached && await ProbeAsync(cached).ConfigureAwait(false))
        {
            return cached;
        }
        if (TryReadDiscovery(out var current, out _) && await ProbeAsync(current!).ConfigureAwait(false))
        {
            _disc = current;
            return current!;
        }

        var (release, acquired) = AcquireStartLock();
        try
        {
            if (acquired && _startApp is not null)
            {
                try
                {
                    await _startApp().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("could not start Peapod: " + ex.Message, ex);
                }
            }
            var deadline = DateTime.UtcNow + StartupWait;
            string lastErr = "discovery file not found";
            while (true)
            {
                if (TryReadDiscovery(out var disc, out var readErr))
                {
                    if (await ProbeAsync(disc!).ConfigureAwait(false))
                    {
                        _disc = disc;
                        return disc!;
                    }
                    lastErr = $"discovery file {_discoveryPath} is stale or Peapod is not answering";
                }
                else
                {
                    lastErr = readErr ?? "discovery file not readable";
                }
                if (DateTime.UtcNow >= deadline)
                {
                    throw new TimeoutException(
                        $"peapod is not running and its MCP server did not become ready within " +
                        $"{StartupWait.TotalSeconds:0}s ({lastErr}); start Peapod, then retry");
                }
                await Task.Delay(150).ConfigureAwait(false);
            }
        }
        finally
        {
            if (acquired)
            {
                release();
            }
        }
    }

    private bool TryReadDiscovery(out McpDiscovery? disc, out string? error)
    {
        try
        {
            disc = McpDiscoveryFile.Read(_discoveryPath);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            disc = null;
            error = ex.Message;
            return false;
        }
    }

    internal async Task<bool> ProbeAsync(McpDiscovery disc)
    {
        try
        {
            using var cts = new CancellationTokenSource(ProbeWait);
            using var req = new HttpRequestMessage(HttpMethod.Get, disc.Url);
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + disc.Token);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            var body = await ReadLimitedAsync(resp.Content, 4096, cts.Token).ConfigureAwait(false);
            return resp.StatusCode == HttpStatusCode.BadRequest &&
                   body.Contains("Accept", StringComparison.Ordinal) &&
                   body.Contains("text/event-stream", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private async Task<string> PostAsync(McpDiscovery disc, string payload)
    {
        using var cts = new CancellationTokenSource(RequestTimeout);
        using var req = new HttpRequestMessage(HttpMethod.Post, disc.Url);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + disc.Token);
        req.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        var body = await ReadLimitedAsync(resp.Content, 64 << 20, cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var clipped = body.Length > 300 ? body[..300] : body;
            throw new HttpRequestException(
                $"upstream HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}: {clipped}".TrimEnd());
        }
        var mediaType = resp.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (mediaType.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            return ParseSseJson(body);
        }
        return body.Trim();
    }

    private static string ParseSseJson(string body)
    {
        var last = string.Empty;
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }
            var data = line["data:".Length..].Trim();
            if (data.Length > 0 && data != "[DONE]")
            {
                last = data;
            }
        }
        if (last.Length == 0)
        {
            throw new InvalidDataException("upstream returned an empty SSE response");
        }
        return last;
    }

    private static async Task<string> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }
            if (ms.Length + read > maxBytes)
            {
                throw new InvalidDataException($"upstream response exceeds {maxBytes} bytes");
            }
            ms.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    internal (Action Release, bool Acquired) AcquireStartLock()
    {
        var dir = Path.GetDirectoryName(_discoveryPath) ?? string.Empty;
        try
        {
            if (dir.Length > 0)
            {
                Directory.CreateDirectory(dir);
            }
        }
        catch
        {
            return (() => { }, false);
        }
        var lockPath = Path.Combine(dir, "mcp-start.lock");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using (var fs = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var info = Encoding.UTF8.GetBytes($"{Environment.ProcessId} {DateTime.UtcNow:O}\n");
                    fs.Write(info, 0, info.Length);
                }
                return (() =>
                {
                    try
                    {
                        if (File.Exists(lockPath))
                        {
                            File.Delete(lockPath);
                        }
                    }
                    catch
                    {
                    }
                }, true);
            }
            catch (IOException)
            {
                try
                {
                    var fi = new FileInfo(lockPath);
                    if (fi.Exists && DateTime.UtcNow - fi.LastWriteTimeUtc > StartLockStale)
                    {
                        File.Delete(lockPath);
                        continue;
                    }
                }
                catch
                {
                }
                break;
            }
            catch
            {
                break;
            }
        }
        return (() => { }, false);
    }

    private static string? TryGetString(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string ResultBody(JsonNode? id, JsonObject result) =>
        JsonSerializer.Serialize(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["result"] = result,
        }, Json.Compact);

    private static string ErrorBody(JsonNode? id, int code, string message) =>
        JsonSerializer.Serialize(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        }, Json.Compact);

    public void Dispose() => _http.Dispose();
}
