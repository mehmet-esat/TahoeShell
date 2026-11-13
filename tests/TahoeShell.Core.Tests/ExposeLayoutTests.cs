using TahoeShell.Core.Expose;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;

namespace TahoeShell.Core.Tests;

public class ExposeLayoutTests
{
    private static readonly Box Area = new(0, 0, 1000, 600);

    private static bool Overlap(Box a, Box b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    [Fact]
    public void Boxes_fit_area_do_not_overlap_and_keep_aspect()
    {
        var wins = new[] { new Box(0, 0, 1600, 900), new Box(100, 100, 800, 600), new Box(500, 300, 1200, 1000), new Box(50, 50, 400, 300), new Box(0, 0, 1920, 1080) };
        var r = ExposeLayout.Arrange(wins, Area, 20);
        Assert.Equal(wins.Length, r.Length);
        for (int i = 0; i < r.Length; i++)
        {
            Assert.True(r[i].X >= -0.01 && r[i].Y >= -0.01 && r[i].X + r[i].W <= 1000.01 && r[i].Y + r[i].H <= 600.01);
            Assert.Equal(wins[i].W / wins[i].H, r[i].W / r[i].H, 3);
            Assert.True(r[i].W <= wins[i].W + 0.01);
            for (int j = i + 1; j < r.Length; j++) Assert.False(Overlap(r[i], r[j]));
        }
    }

    [Fact]
    public void Single_small_window_is_not_enlarged_and_is_centered()
    {
        var r = ExposeLayout.Arrange([new Box(0, 0, 200, 100)], Area, 20);
        Assert.Equal(new Box(400, 250, 200, 100), r[0]);
        Assert.Empty(ExposeLayout.Arrange([], Area, 20));
    }

    [Fact]
    public void Lerp_hits_endpoints()
    {
        var a = new Box(0, 0, 10, 10);
        var b = new Box(100, 50, 20, 30);
        Assert.Equal(a, ExposeLayout.Lerp(a, b, 0));
        Assert.Equal(b, ExposeLayout.Lerp(a, b, 1));
    }
}
