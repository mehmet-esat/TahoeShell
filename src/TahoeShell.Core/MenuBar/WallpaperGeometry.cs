namespace TahoeShell.Core.MenuBar;

/// <summary>Windows duvar kağıdı yerleşimleri (IDesktopWallpaper DESKTOP_WALLPAPER_POSITION sırası).</summary>
public enum WallpaperFit { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

public readonly record struct SourceRect(double X, double Y, double Width, double Height);

public static class WallpaperGeometry
{
    /// <summary>
    /// Monitörün üst <paramref name="stripPx"/> piksellik şeridinin görüntüde denk geldiği bölge.
    /// Şerit görüntünün dışındaysa (sığdır/ortala boşluğu) null: o zaman arka plan rengi geçerlidir.
    /// Döşe ve yay yaklaşık olarak sırasıyla ortala ve doldur gibi ele alınır.
    /// </summary>
    public static SourceRect? TopStripSource(int imageW, int imageH, int monitorW, int monitorH, int stripPx, WallpaperFit fit)
    {
        if (imageW <= 0 || imageH <= 0 || monitorW <= 0 || monitorH <= 0) return null;

        double scale, offX, offY; // görüntü pikseli → ekran pikseli: ekran = görüntü * scale + off
        switch (fit)
        {
            case WallpaperFit.Stretch:
                return Clamp(0, 0, imageW, stripPx * (double)imageH / monitorH, imageW, imageH);

            case WallpaperFit.Fit:
                scale = Math.Min((double)monitorW / imageW, (double)monitorH / imageH);
                break;

            case WallpaperFit.Center:
            case WallpaperFit.Tile:
                scale = 1;
                break;

            default: // Fill, Span
                scale = Math.Max((double)monitorW / imageW, (double)monitorH / imageH);
                break;
        }
        offX = (monitorW - imageW * scale) / 2;
        offY = (monitorH - imageH * scale) / 2;

        // Şerit ekranda y=[0, stripPx); görüntü ekranda offY'den başlıyor.
        if (offY >= stripPx) return null;

        double y0 = (Math.Max(0, 0 - offY)) / scale;
        double y1 = (stripPx - offY) / scale;
        double x0 = Math.Max(0, -offX) / scale;
        double x1 = Math.Min(monitorW - offX, imageW * scale) / scale;
        return Clamp(x0, y0, x1 - x0, y1 - y0, imageW, imageH);
    }

    private static SourceRect Clamp(double x, double y, double w, double h, int imageW, int imageH)
    {
        x = Math.Clamp(x, 0, imageW - 1);
        y = Math.Clamp(y, 0, imageH - 1);
        w = Math.Clamp(w, 1, imageW - x);
        h = Math.Clamp(h, 1, imageH - y);
        return new SourceRect(x, y, w, h);
    }
}
