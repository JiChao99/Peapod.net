using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peapod.Core;

/// <summary>共享 JSON 选项：camelCase（与 Go 版 json 标签一致）、null 忽略、缩进输出。</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>单行输出：script.jsonl 这类按行分隔的格式必须用它。</summary>
    public static readonly JsonSerializerOptions Compact = new(Options)
    {
        WriteIndented = false,
    };
}
