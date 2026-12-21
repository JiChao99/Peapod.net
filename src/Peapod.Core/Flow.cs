using System.Text.Json.Serialization;

namespace Peapod.Core;

public sealed class FlowPageSnapshot
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("isPrimary")] public bool IsPrimary { get; set; }
    [JsonPropertyName("syncOn")] public bool SyncOn { get; set; }
    [JsonPropertyName("syncing")] public bool Syncing { get; set; }
    [JsonPropertyName("pending")] public int Pending { get; set; }
    [JsonPropertyName("diverged")] public bool Diverged { get; set; }
}

public sealed class FlowStep
{
    [JsonPropertyName("seq")] public int Seq { get; set; }
    [JsonPropertyName("at")] public DateTime At { get; set; }
    [JsonPropertyName("source")] public string Source { get; set; } = string.Empty;
    [JsonPropertyName("operation")] public Operation Operation { get; set; } = new();
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("recSeq")] public int RecSeq { get; set; }
    [JsonIgnore] public string RecDir { get; set; } = string.Empty;
    [JsonPropertyName("pages")] public List<FlowPageSnapshot> Pages { get; set; } = [];
}

public static class FlowFormat
{
    public static string StepLabel(FlowStep step, string lang)
    {
        if (step.Operation.Type == "navigate")
        {
            return I18n.Tr(lang, "flow.navigate", step.Operation.Anchor.Selector);
        }
        return DescribeOperation(step.Operation, lang);
    }

    public static string DescribeOperation(Operation op, string lang)
    {
        var selector = op.Anchor?.Selector ?? string.Empty;
        var value = op.Value is { } v
            ? (v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText())
            : "";
        return op.Type switch
        {
            "click" => I18n.Tr(lang, "op.click", selector),
            "submit" => I18n.Tr(lang, "op.submit", selector),
            "scroll" => I18n.Tr(lang, "op.scroll", selector),
            "input" => I18n.Tr(lang, "op.input", value, selector),
            "change" => I18n.Tr(lang, "op.change", value, selector),
            "select" => I18n.Tr(lang, "op.select", value, selector),
            _ => $"{op.Type} {selector}",
        };
    }
}
