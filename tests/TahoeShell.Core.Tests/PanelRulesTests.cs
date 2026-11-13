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

    [Theory]
    [InlineData(ThemeMode.Dark)]
    [InlineData(ThemeMode.Light)]
    public void Control_center_on_state_is_white_circle_with_blue_glyph_like_tahoe(ThemeMode mode)
    {
        var c = PanelColors.For(mode);
        Assert.Equal(new Rgba(255, 255, 255, 255), c.TileOnBg);
        Assert.Equal(new Rgba(0x2f, 0x6b, 0xff, 255), c.TileOnFg);
        // Menü çubuğu panelleri (bağlı ağ, varsayılan cihaz, anahtar) taslaktaki mavide kalır.
        Assert.Equal(new Rgba(0x2f, 0x6b, 0xff, 255), c.IconOnBg);
    }

    [Fact]
    public void Control_center_slider_track_is_light_translucent_in_dark_theme_like_tahoe()
    {
        var c = PanelColors.For(ThemeMode.Dark);
        Assert.Equal(new Rgba(255, 255, 255, 77), c.TileTrack);   // ~%30, orijinalde boş kısım açık
        Assert.Equal(new Rgba(255, 255, 255, 64), c.TileButtonBg); // ses çıkışı düğmesi ~%25
        Assert.Equal(new Rgba(255, 255, 255, 36), c.Track);        // menü çubuğu panelleri taslakta kalır
    }
}
