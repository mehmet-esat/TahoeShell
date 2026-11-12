using TahoeShell.Core.Panels;
using TahoeShell.Core.Theming;

namespace TahoeShell.Core.Tests;

public class PanelRulesTests
{
    [Fact]
    public void Same_panel_click_closes_other_switches()
    {
        Assert.Null(PanelRules.Next(PanelKind.Volume, PanelKind.Volume));
        Assert.Equal(PanelKind.ControlCenter, PanelRules.Next(PanelKind.Volume, PanelKind.ControlCenter));
        Assert.Equal(PanelKind.Network, PanelRules.Next(null, PanelKind.Network));
    }

    [Fact]
    public void Back_from_detail_then_close()
    {
        var s = new CcState();
        s.Show(CcView.Bluetooth);
        Assert.True(s.Back());
        Assert.Equal(CcView.Main, s.View);
        Assert.False(s.Back());
    }

    [Fact]
    public void Busy_gate_ignores_reentry()
    {
        var g = new BusyGate();
        Assert.True(g.TryEnter());
        Assert.True(g.IsBusy);
        Assert.False(g.TryEnter());
        g.Exit();
        Assert.False(g.IsBusy);
        Assert.True(g.TryEnter());
    }

    [Fact]
    public void Panel_colors_match_taslak()
    {
        Assert.Equal(new Rgba(0x2f, 0x6b, 0xff, 255), PanelColors.For(ThemeMode.Dark).IconOnBg);
        Assert.Equal(new Rgba(255, 255, 255, 255), PanelColors.For(ThemeMode.Light).Fill);
        Assert.Equal(new Rgba(255, 255, 255, 36), PanelColors.For(ThemeMode.Dark).Track);
        Assert.Equal(new Rgba(0, 0, 0, 26), PanelColors.For(ThemeMode.Light).Track);
    }
}
