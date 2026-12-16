using TahoeShell.Core.Stage;

namespace TahoeShell.Core.Tests;

/// <summary>Örtülen şeridin sol kenarda açılması (macOS Sahne Yöneticisi gibi).</summary>
public class StripRevealTests
{
    [Fact]
    public void Edge_reveals_after_hold()
    {
        var r = new StripReveal();
        Assert.False(r.Update(0, atEdge: true, overStrip: false));
        Assert.False(r.Update(StripReveal.HoldMs - 1, atEdge: true, overStrip: false));
        Assert.True(r.Update(StripReveal.HoldMs, atEdge: true, overStrip: false));
    }

    [Fact]
    public void Passing_over_edge_does_not_reveal()
    {
        var r = new StripReveal();
        r.Update(0, atEdge: true, overStrip: false);
        Assert.False(r.Update(50, atEdge: false, overStrip: false));
        Assert.False(r.Update(StripReveal.HoldMs + 50, atEdge: true, overStrip: false)); // bekleme baştan
    }

    [Fact]
    public void Stays_open_while_pointer_on_strip()
    {
        var r = Revealed();
        Assert.True(r.Update(10_000, atEdge: false, overStrip: true));
    }

    [Fact]
    public void Closes_after_pointer_leaves_strip()
    {
        var r = Revealed();
        long t = StripReveal.HoldMs + 100;
        Assert.True(r.Update(t, atEdge: false, overStrip: false));
        Assert.True(r.Update(t + StripReveal.LeaveMs - 1, atEdge: false, overStrip: false));
        Assert.False(r.Update(t + StripReveal.LeaveMs, atEdge: false, overStrip: false));
    }

    [Fact]
    public void Coming_back_before_leave_delay_keeps_it_open()
    {
        var r = Revealed();
        long t = StripReveal.HoldMs + 100;
        r.Update(t, atEdge: false, overStrip: false);
        r.Update(t + 100, atEdge: false, overStrip: true);
        Assert.True(r.Update(t + 100 + StripReveal.LeaveMs - 1, atEdge: false, overStrip: false));
    }

    [Fact]
    public void Reset_closes()
    {
        var r = Revealed();
        r.Reset();
        Assert.False(r.Peeking);
        Assert.False(r.Update(StripReveal.HoldMs + 200, atEdge: false, overStrip: true)); // şeritte olmak tek başına açmaz
    }

    private static StripReveal Revealed()
    {
        var r = new StripReveal();
        r.Update(0, atEdge: true, overStrip: false);
        Assert.True(r.Update(StripReveal.HoldMs, atEdge: true, overStrip: false));
        return r;
    }
}
