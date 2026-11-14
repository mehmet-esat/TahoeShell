using TahoeShell.Core.Config;
using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Tests;

public class HotCornerTests
{
    private static readonly Rect Mon = new(0, 0, 2560, 1440);
    private static readonly Rect Right = new(2560, -200, 4480, 880);

    [Theory]
    [InlineData(0, 0, HotCorner.TopLeft)]
    [InlineData(2559, 0, HotCorner.TopRight)]
    [InlineData(0, 1439, HotCorner.BottomLeft)]
    [InlineData(2559, 1439, HotCorner.BottomRight)]
    public void Corners_hit(int x, int y, HotCorner expected) => Assert.Equal(expected, HotCorners.Hit(x, y, Mon));

    [Theory]
    [InlineData(3, 0)]
    [InlineData(0, 5)]
    [InlineData(1280, 1439)]
    public void Near_corner_is_not_hit(int x, int y) => Assert.Null(HotCorners.Hit(x, y, Mon));

    [Fact]
    public void Second_monitor_with_offset() => Assert.Equal(HotCorner.TopRight, HotCorners.Hit(4479, -200, Right));

    [Fact]
    public void Defaults_and_set()
    {
        var cfg = new ShellConfig();
        Assert.Empty(cfg.HotCorners); // varsayılan kapalı
        HotCorners.Set(cfg, HotCorner.BottomLeft, HotCornerAction.MissionControl);
        Assert.Equal(HotCornerAction.MissionControl, HotCorners.Get(cfg, HotCorner.BottomLeft));
        HotCorners.Set(cfg, HotCorner.TopLeft, HotCornerAction.Lock);
        HotCorners.Set(cfg, HotCorner.BottomLeft, HotCornerAction.None);
        Assert.Equal(HotCornerAction.Lock, HotCorners.Get(cfg, HotCorner.TopLeft));
        Assert.False(cfg.HotCorners.ContainsKey("BottomLeft"));
    }

    [Fact]
    public void Unknown_value_is_none()
    {
        var cfg = new ShellConfig();
        cfg.HotCorners["TopLeft"] = "Uçur";
        Assert.Equal(HotCornerAction.None, HotCorners.Get(cfg, HotCorner.TopLeft));
    }
}
