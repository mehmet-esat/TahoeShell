using TahoeShell.Core.MenuBar;
using TahoeShell.Core.Stage;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;

namespace TahoeShell.Core.Tests;

public class StageGeometryTests
{
    // Kullanıcının düzeni (fiziksel piksel): 2560×1440 ana monitör, üstünde 4K %150.
    private static readonly Rect M1 = new(0, 0, 2560, 1440), M2 = new(-595, -2160, 3245, 0);
    private static readonly Rect[] Both = [M1, M2];

    private static Rect Moved(Rect w, (int X, int Y) spot) =>
        new(spot.X, spot.Y, spot.X + (w.Right - w.Left), spot.Y + (w.Bottom - w.Top));

    private static bool Intersects(Rect a, Rect b) =>
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    [Fact]
    public void Main_monitor_window_goes_below()
    {
        var w = new Rect(-8, 20, 2568, 1328); // büyütülmüş pencere
        var spot = StageGeometry.OffscreenSpot(w, Both, home: 0);
        Assert.NotNull(spot);
        var r = Moved(w, spot.Value);
        Assert.True(spot.Value.Y >= 1540);
        Assert.False(Intersects(r, M1) || Intersects(r, M2));
        Assert.Equal(0, StageGeometry.NearestMonitor(r, Both));
    }

    [Fact]
    public void Upper_monitor_window_goes_above()
    {
        // Alta konsa en yakın monitör ana monitör olurdu: DPI değişir, pencere boyut değiştirir.
        var w = new Rect(-606, -2129, 3256, 11);
        var spot = StageGeometry.OffscreenSpot(w, Both, home: 1);
        Assert.NotNull(spot);
        var r = Moved(w, spot.Value);
        Assert.False(Intersects(r, M1) || Intersects(r, M2));
        Assert.Equal(1, StageGeometry.NearestMonitor(r, Both));
        Assert.True(r.Bottom <= -2260);
    }

    [Fact]
    public void No_candidate_returns_null()
    {
        var grid = new List<Rect>();
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++) grid.Add(new Rect(x * 100, y * 100, x * 100 + 100, y * 100 + 100));
        Assert.Null(StageGeometry.OffscreenSpot(new Rect(110, 110, 190, 190), grid, home: 4));
    }

    [Fact]
    public void Nearest_prefers_largest_overlap()
    {
        Assert.Equal(1, StageGeometry.NearestMonitor(new Rect(-100, -500, 500, 100), Both));
        Assert.Equal(0, StageGeometry.NearestMonitor(new Rect(100, -50, 300, 400), Both));
    }

    [Fact]
    public void Slots_are_centered_and_sized()
    {
        var slots = StageGeometry.Slots(new Box(0, 28, 2560, 1292), 3, scale: 1);
        Assert.Equal(3, slots.Length);
        Assert.All(slots, s => { Assert.Equal(18, s.X); Assert.Equal(190, s.W); Assert.Equal(130, s.H); });
        Assert.Equal(28 + (1292 - (3 * 130 + 2 * 26)) / 2f, slots[0].Y);
        Assert.Equal(slots[0].Y + 130 + 26, slots[1].Y);
    }

    [Fact]
    public void Slots_scale_with_dpi()
    {
        var slots = StageGeometry.Slots(new Box(0, 42, 3840, 2118), 1, scale: 1.5f);
        Assert.Equal(27, slots[0].X);
        Assert.Equal(285, slots[0].W);
        Assert.Equal(195, slots[0].H);
    }

    [Fact]
    public void Slots_shrink_to_fit()
    {
        var slots = StageGeometry.Slots(new Box(0, 0, 800, 500), 6, scale: 1);
        Assert.True(slots[^1].Y + slots[^1].H <= 500.01f);
        for (int i = 1; i < slots.Length; i++) Assert.True(slots[i].Y >= slots[i - 1].Y + slots[i - 1].H);
        Assert.Equal(190f / 130f, slots[0].W / slots[0].H, 3);
    }

    [Fact]
    public void Fit_keeps_aspect()
    {
        var b = StageGeometry.Fit(new Box(0, 0, 190, 130), 2560, 1440);
        Assert.Equal(0, b.X);
        Assert.Equal(190, b.W);
        Assert.Equal(106.875f, b.H, 3);
        Assert.Equal(11.5625f, b.Y, 3);
    }

    [Fact]
    public void Fit_tall_window_uses_full_height()
    {
        var b = StageGeometry.Fit(new Box(10, 20, 190, 130), 600, 1000);
        Assert.Equal(130, b.H);
        Assert.Equal(78, b.W, 3);
        Assert.Equal(10 + (190 - 78) / 2f, b.X, 3);
    }
}
