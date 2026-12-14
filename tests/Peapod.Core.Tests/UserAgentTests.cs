using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class UserAgentTests
{
    [Fact]
    public void Resolve_DefaultFollowsViewMode()
    {
        Assert.Equal(UserAgents.MobileUA, UserAgents.Resolve(UserAgents.Default, "", "mobile"));
        Assert.Equal(string.Empty, UserAgents.Resolve(UserAgents.Default, "", "desktop"));
        Assert.Equal(string.Empty, UserAgents.Resolve(null, null, "desktop"));
    }

    [Fact]
    public void Resolve_ExplicitPresetWins()
    {
        var ipad = Array.Find(UserAgents.Presets, p => p.Key == "ipad").Ua;
        Assert.Equal(ipad, UserAgents.Resolve("ipad", "", "desktop"));
        Assert.Contains("SM-X710", UserAgents.Resolve("androidTablet", "", "desktop"));
    }

    [Fact]
    public void Resolve_EmptyCustomFallsBackToMode()
    {
        Assert.Equal(string.Empty, UserAgents.Resolve(UserAgents.Custom, "   ", "desktop"));
        Assert.Equal(UserAgents.MobileUA, UserAgents.Resolve(UserAgents.Custom, "   ", "mobile"));
        Assert.Equal("MyAgent/1.0", UserAgents.Resolve(UserAgents.Custom, "  MyAgent/1.0 ", "desktop"));
    }

    [Fact]
    public void Resolve_UnknownPresetFallsBackToMode()
    {
        Assert.Equal(string.Empty, UserAgents.Resolve("nope", "", "desktop"));
        Assert.Equal(UserAgents.MobileUA, UserAgents.Resolve("nope", "", "mobile"));
    }

    [Fact]
    public void TabletPresetOmitsMobileToken()
    {
        var tablet = Array.Find(UserAgents.Presets, p => p.Key == "androidTablet").Ua;
        Assert.DoesNotContain(" Mobile ", tablet);
        var phone = Array.Find(UserAgents.Presets, p => p.Key == "android").Ua;
        Assert.Contains(" Mobile ", phone);
    }
}
