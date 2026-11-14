using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Tests;

public class TrafficLightTests
{
    private static readonly Rect Win = new(-8, 20, 2568, 1376), Vis = new(0, 28, 2560, 1368);

    [Fact]
    public void Uses_dwm_bounds_clamped_to_visible_frame()
    {
        // Chrome: 1,5 ölçek, DWM alanı görünmez kenarlığın üstünden başlıyor.
        var win = new Rect(-606, -2129, 3256, 11);
        var vis = new Rect(-595, -2118, 3245, 0);
        var a = TrafficLightRules.Area(win, vis, new Rect(3630, 0, 3850, 44), 1.5f, "chrome.exe", true)!.Value;
        Assert.Equal(new Rect(3024, -2118, 3244, -2085), a);
    }

    [Fact]
    public void Known_app_without_dwm_bounds_gets_measured_size()
    {
        var a = TrafficLightRules.Area(Win, Vis, new Rect(2567, 0, 2567, 30), 1f, "claude.exe", true)!.Value;
        Assert.Equal(new Rect(2560 - 138, 28, 2560, 28 + 36), a);
    }

    [Theory]
    [InlineData("discord.exe", true)]   // bilinmiyor: dokunma
    [InlineData("claude.exe", false)]   // başlık stili yok
    public void Unknown_or_captionless_is_left_alone(string exe, bool caption) =>
        Assert.Null(TrafficLightRules.Area(Win, Vis, default, 1f, exe, caption));

    [Fact]
    public void Hit_columns_map_to_red_yellow_green()
    {
        float w = 138;
        Assert.Equal(0, TrafficLightRules.Hit(TrafficLightRules.CenterX(0, w), w));
        Assert.Equal(1, TrafficLightRules.Hit(TrafficLightRules.CenterX(1, w) + 5, w));
        Assert.Equal(2, TrafficLightRules.Hit(TrafficLightRules.CenterX(2, w) - 5, w));
        Assert.Equal(-1, TrafficLightRules.Hit(5, w));
        Assert.True(TrafficLightRules.CenterX(2, w) + TrafficLightRules.Diameter / 2 <= w - TrafficLightRules.RightPad + 0.01f);
    }
}
