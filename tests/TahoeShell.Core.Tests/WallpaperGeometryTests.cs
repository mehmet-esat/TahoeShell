using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Tests;

public class WallpaperGeometryTests
{
    // Monitör 2560×1440, şerit 28 px.

    [Fact]
    public void Fill_wider_image_takes_full_height_top_rows()
    {
        // 3840×1440 görüntü: ölçek 1 (yükseklik eşit), yatayda ortadan kırpılır.
        var s = WallpaperGeometry.TopStripSource(3840, 1440, 2560, 1440, 28, WallpaperFit.Fill);
        Assert.NotNull(s);
        Assert.Equal(640, s!.Value.X, 1);
        Assert.Equal(0, s.Value.Y, 1);
        Assert.Equal(2560, s.Value.Width, 1);
        Assert.Equal(28, s.Value.Height, 1);
    }

    [Fact]
    public void Fill_taller_image_crops_from_vertical_center()
    {
        // 2560×2880: ölçek 1, dikeyde ortadan kırpılır → üst şerit kaynakta y=720'de başlar.
        var s = WallpaperGeometry.TopStripSource(2560, 2880, 2560, 1440, 28, WallpaperFit.Fill)!.Value;
        Assert.Equal(720, s.Y, 1);
        Assert.Equal(28, s.Height, 1);
    }

    [Fact]
    public void Stretch_scales_rows_proportionally()
    {
        var s = WallpaperGeometry.TopStripSource(1280, 720, 2560, 1440, 28, WallpaperFit.Stretch)!.Value;
        Assert.Equal(0, s.Y, 1);
        Assert.Equal(1280, s.Width, 1);
        Assert.Equal(14, s.Height, 1);
    }

    [Fact]
    public void Fit_with_letterbox_over_strip_means_background_color()
    {
        // 2560×720 görüntü sığdırılınca üstte 360 px boşluk kalır → şerit arka plan renginde.
        Assert.Null(WallpaperGeometry.TopStripSource(2560, 720, 2560, 1440, 28, WallpaperFit.Fit));
    }

    [Fact]
    public void Fit_without_letterbox_uses_top_rows()
    {
        var s = WallpaperGeometry.TopStripSource(5120, 2880, 2560, 1440, 28, WallpaperFit.Fit)!.Value;
        Assert.Equal(0, s.Y, 1);
        Assert.Equal(56, s.Height, 1);
    }

    [Fact]
    public void Center_smaller_image_means_background_color() =>
        Assert.Null(WallpaperGeometry.TopStripSource(800, 600, 2560, 1440, 28, WallpaperFit.Center));

    [Fact]
    public void Strip_never_has_zero_height()
    {
        var s = WallpaperGeometry.TopStripSource(64, 36, 2560, 1440, 28, WallpaperFit.Stretch)!.Value;
        Assert.True(s.Height >= 1);
    }
}
