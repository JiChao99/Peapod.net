using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

/// <summary>
/// 诊断里 httpStatus 的兜底：WebKitGTK 的 performance.navigation.responseStatus 恒为 0，
/// 此时用宿主侧（导航完成事件）的 HTTP 状态码补上。
/// </summary>
public class DiagnosticsTests
{
    static JsonElement Eval(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void PatchHttpStatus_FillsZeroFromHost()
    {
        var eval = Eval("""{"httpStatus":0,"title":"t","text":"x"}""");
        var patched = PeapodEngine.PatchHttpStatus(eval, 503);
        Assert.NotNull(patched);
        Assert.Equal(503, patched!.Value.GetProperty("httpStatus").GetInt32());
        Assert.Equal("host", patched.Value.GetProperty("httpStatusSource").GetString());
        // 其余字段原样保留
        Assert.Equal("t", patched.Value.GetProperty("title").GetString());
    }

    [Fact]
    public void PatchHttpStatus_KeepsPageValueWhenPresent()
    {
        var eval = Eval("""{"httpStatus":200}""");
        var patched = PeapodEngine.PatchHttpStatus(eval, 500);
        Assert.Equal(200, patched!.Value.GetProperty("httpStatus").GetInt32());
        Assert.False(patched.Value.TryGetProperty("httpStatusSource", out _));
    }

    [Fact]
    public void PatchHttpStatus_KeepsMissingFieldWhenHostHasNoStatus()
    {
        var eval = Eval("""{"httpStatus":0}""");
        var patched = PeapodEngine.PatchHttpStatus(eval, 0);
        Assert.Equal(0, patched!.Value.GetProperty("httpStatus").GetInt32());
    }

    [Fact]
    public void PatchHttpStatus_PassesThroughNonObjectAndNull()
    {
        Assert.Null(PeapodEngine.PatchHttpStatus(null, 200));
        var scalar = Eval("42");
        Assert.Equal(42, PeapodEngine.PatchHttpStatus(scalar, 200)!.Value.GetInt32());
    }

    [Fact]
    public void PatchHttpStatus_AddsFieldWhenPageOmitsIt()
    {
        var eval = Eval("""{"title":"t"}""");
        var patched = PeapodEngine.PatchHttpStatus(eval, 404);
        Assert.Equal(404, patched!.Value.GetProperty("httpStatus").GetInt32());
    }
}
