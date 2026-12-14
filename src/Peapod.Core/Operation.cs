using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

/// <summary>页面上的一个元素定位：selector 是完整 CSS 选择器，type 只是提示。</summary>
public sealed record Anchor(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("selector")] string Selector);

/// <summary>
/// 一次被捕获的用户操作。Value 保留原始 JSON（空字符串也算有值），与回放脚本里
/// hasOwnProperty('value') 的判定一致。对应 Go 版 synchronizer.go 的 operation。
/// </summary>
public sealed class Operation
{
    public const string NavBarrier = "__follow_nav__";

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("anchor")]
    public Anchor Anchor { get; set; } = new("css", string.Empty);

    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Value { get; set; }

    [JsonPropertyName("checked")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Checked { get; set; }

    [JsonPropertyName("scrollX")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ScrollX { get; set; }

    [JsonPropertyName("scrollY")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ScrollY { get; set; }

    [JsonPropertyName("timestamp")]
    public double Timestamp { get; set; }

    public static readonly HashSet<string> Types =
    ["click", "input", "change", "select", "scroll", "submit"];

    /// <summary>宿主侧策略：已知类型、selector 有界、value 有界。</summary>
    public static string? Validate(Operation? op)
    {
        if (op is null)
        {
            return "unknown operation type \"\"";
        }
        if (!Types.Contains(op.Type))
        {
            return $"unknown operation type \"{op.Type}\"";
        }
        if (op.Anchor is null || (op.Anchor.Type != "id" && op.Anchor.Type != "name" && op.Anchor.Type != "css"))
        {
            return $"unknown anchor type \"{op.Anchor?.Type}\"";
        }
        if (string.IsNullOrEmpty(op.Anchor.Selector) || op.Anchor.Selector.Length > 2048)
        {
            return "selector out of bounds";
        }
        if (op.Value is { } v && v.GetRawText().Length > 10000)
        {
            return "value out of bounds";
        }
        return null;
    }

    /// <summary>从异常文本里提取稳定的失败码。</summary>
    public static string ErrorCode(string message)
    {
        foreach (var code in new[] { "ANCHOR_TIMEOUT", "INVALID_LOCATOR", "AMBIGUOUS", "NOT_FOUND", "SENSITIVE" })
        {
            if (message.Contains(code, StringComparison.Ordinal))
            {
                return code;
            }
        }
        return "REPLAY_FAILED";
    }
}

/// <summary>一个被暂停的同步目标，展示在面板里。</summary>
public sealed record SyncError(
    [property: JsonPropertyName("targetId")] string TargetId,
    [property: JsonPropertyName("operation")] string Operation,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);
