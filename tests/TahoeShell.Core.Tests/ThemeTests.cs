using TahoeShell.Core.Theming;

namespace TahoeShell.Core.Tests;

public class ThemeTests
{
    // Değerler: onaylanan koyu mod taslağı (docs/superpowers/specs/assets/koyu-mod-taslak.html),
    // açık mod = "Açık · koyu yazı" seçeneği (kullanıcı kararı 2026-11-12).

    [Fact]
    public void Light_values_match_approved_mock()
    {
        Assert.Equal(new Rgba(255, 255, 255, 242), Themes.Light.EdgeLightStrong); // .95
        Assert.Equal(new Rgba(255, 255, 255, 115), Themes.Light.EdgeLightWeak);   // .45
        Assert.Equal(new Rgba(0x2f, 0x6b, 0xff, 255), Themes.Light.Accent);
        Assert.Equal(1.7f, Themes.Light.Saturation);
        Assert.Equal(1.12f, Themes.Light.Brightness);
        Assert.Equal(new Rgba(0x1d, 0x1d, 0x1f, 255), Themes.Light.Text);
    }

    [Fact]
    public void Dark_values_match_approved_mock()
    {
        Assert.Equal(new Rgba(44, 44, 52, 158), Themes.Dark.TintTop);   // .62
        Assert.Equal(new Rgba(255, 255, 255, 97), Themes.Dark.EdgeLightStrong); // .38
        Assert.Equal(1.5f, Themes.Dark.Saturation);
        Assert.Equal(0.82f, Themes.Dark.Brightness);
        Assert.Equal(new Rgba(0xf5, 0xf5, 0xf7, 255), Themes.Dark.Text);
    }

    [Fact]
    public void For_returns_matching_theme()
    {
        Assert.Same(Themes.Light, Themes.For(ThemeMode.Light));
        Assert.Same(Themes.Dark, Themes.For(ThemeMode.Dark));
    }

    [Fact]
    public void Text_contrasts_with_theme()
    {
        Assert.True(Themes.Light.Text.R < 64);
        Assert.True(Themes.Dark.Text.R > 191);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(0.5, 128)]
    [InlineData(1, 255)]
    [InlineData(2, 255)]
    public void Lerp_clamps_and_rounds(double t, byte expected) =>
        Assert.Equal(expected, Rgba.Lerp(new(0, 0, 0, 0), new(255, 255, 255, 255), t).R);

    [Fact]
    public void Style_lerp_endpoints_equal_inputs()
    {
        Assert.Equal(Themes.Light, GlassStyle.Lerp(Themes.Light, Themes.Dark, 0));
        Assert.Equal(Themes.Dark, GlassStyle.Lerp(Themes.Light, Themes.Dark, 1));
    }

    [Fact]
    public void Style_lerp_midpoint_interpolates_floats()
    {
        var mid = GlassStyle.Lerp(Themes.Light, Themes.Dark, 0.5);
        Assert.Equal((Themes.Light.Saturation + Themes.Dark.Saturation) / 2, mid.Saturation, 3);
    }

    [Fact]
    public void Fallback_fill_is_translucent_but_readable()
    {
        foreach (var s in new[] { Themes.Light, Themes.Dark })
            Assert.InRange(s.FallbackFill.A, (byte)200, (byte)245);
    }
}
