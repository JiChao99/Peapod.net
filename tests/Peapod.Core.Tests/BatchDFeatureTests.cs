using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class BatchDFeatureTests
{
    [Fact]
    public void CanvasLayout_SetAndFitUpdatesPageAndConfig()
    {
        var app = new PeapodEngine();
        var p1 = new PageRecord { Id = "p1", Name = "One", ResW = 1280, ResH = 800, CanvasX = 0, CanvasY = 0, CanvasW = 400 };
        var p2 = new PageRecord { Id = "p2", Name = "Two", ResW = 1280, ResH = 800, CanvasX = 500, CanvasY = 0, CanvasW = 400 };
        app._pages["p1"] = p1;
        app._pages["p2"] = p2;
        app._order.Add("p1");
        app._order.Add("p2");
        app.Configs[0].CanvasW = 400;
        app.Configs[1].CanvasX = 500;
        app.Configs[1].CanvasW = 400;

        app.SetCanvasLayout("p1", 30, 40, 600);
        Assert.Equal(30, p1.CanvasX);
        Assert.Equal(40, p1.CanvasY);
        Assert.Equal(600, p1.CanvasW);
        Assert.Equal(600, app.Configs[0].CanvasW);

        app.FitCanvasLayout(700, 700);
        Assert.True(p1.CanvasW >= PeapodEngine.CanvasMinWidth);
        Assert.True(p2.CanvasX + p2.CanvasW <= 700 + PeapodEngine.CanvasMaxWidth);
        Assert.True(p1.CanvasY < 100);
    }

    [Fact]
    public void McpCalls_AreBoundedAndSnapshotted()
    {
        var app = new PeapodEngine();
        for (var i = 0; i < 25; i++)
        {
            app.RecordMcpCall("peapod_status", i % 2 == 0, "detail " + i);
        }
        var calls = app.McpCallsSnapshot();
        Assert.Equal(20, calls.Count);
        Assert.Contains("detail 24", calls[^1].Detail);
        Assert.Equal("peapod_status", calls[^1].Name);
    }
}
