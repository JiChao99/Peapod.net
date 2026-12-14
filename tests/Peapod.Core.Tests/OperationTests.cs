using System.Text.Json;
using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class OperationTests
{
    private static Operation Op(string type, string anchorType = "css", string selector = "#x", string? value = null)
    {
        var op = new Operation
        {
            Type = type,
            Anchor = new Anchor(anchorType, selector),
            Timestamp = 1.5,
        };
        if (value is not null)
        {
            op.Value = JsonSerializer.SerializeToElement(value, Json.Options);
        }
        return op;
    }

    [Fact]
    public void Validate_AcceptsKnownShapes()
    {
        Assert.Null(Operation.Validate(Op("click")));
        Assert.Null(Operation.Validate(Op("input", "id", "note", "hello")));
        Assert.Null(Operation.Validate(Op("scroll", "css", "body")));
    }

    [Theory]
    [InlineData("hover")]
    [InlineData("")]
    public void Validate_RejectsUnknownType(string type)
        => Assert.Contains("unknown operation type", Operation.Validate(Op(type)));

    [Theory]
    [InlineData("href")]
    [InlineData("xpath")]
    public void Validate_RejectsUnknownAnchorType(string anchorType)
        => Assert.Contains("unknown anchor type", Operation.Validate(Op("click", anchorType)));

    [Fact]
    public void Validate_RejectsMissingOrOversizedSelector()
    {
        Assert.Equal("selector out of bounds", Operation.Validate(Op("click", "css", "")));
        Assert.Equal("selector out of bounds", Operation.Validate(Op("click", "css", new string('a', 2049))));
    }

    [Fact]
    public void Validate_RejectsOversizedValue()
    {
        var op = Op("input", "css", "#x", new string('v', 10000));
        Assert.Equal("value out of bounds", Operation.Validate(op));
    }

    [Theory]
    [InlineData("ANCHOR_TIMEOUT: boom", "ANCHOR_TIMEOUT")]
    [InlineData("AMBIGUOUS", "AMBIGUOUS")]
    [InlineData("NOT_FOUND", "NOT_FOUND")]
    [InlineData("something exploded", "REPLAY_FAILED")]
    public void ErrorCode_ExtractsStableCode(string message, string code)
        => Assert.Equal(code, Operation.ErrorCode(message));

    [Fact]
    public void Operation_RoundTripsThroughJsonPreservingEmptyStringValue()
    {
        var op = Op("input", "name", "q", "");
        var text = JsonSerializer.Serialize(op, Json.Compact);
        Assert.Contains("\"value\":\"\"", text);
        var back = JsonSerializer.Deserialize<Operation>(text, Json.Options)!;
        Assert.Equal("input", back.Type);
        Assert.NotNull(back.Value);
        Assert.Equal(JsonValueKind.String, back.Value!.Value.ValueKind);
        Assert.Equal(string.Empty, back.Value.Value.GetString());
        Assert.Null(Operation.Validate(back));
    }

    [Fact]
    public void Operation_OmitsAbsentOptionalFields()
    {
        var op = Op("click");
        var text = JsonSerializer.Serialize(op, Json.Compact);
        Assert.DoesNotContain("checked", text);
        Assert.DoesNotContain("scrollX", text);
        Assert.DoesNotContain("value", text);
    }
}
