namespace TahoeShell.Core.MenuBar;

/// <summary>
/// Pencere düğmeleri (macOS "trafik ışıkları"): Windows'un küçült/büyüt/kapat alanının üstüne konan kırmızı-sarı-yeşil
/// daireler. Alan önce DWM'nin bildirdiği düğme alanından; DWM boş bildiriyorsa (uygulama düğmeleri kendisi çiziyor)
/// yalnızca boyutu bilinen uygulamalarda tahmin edilir, bilinmeyende dokunulmaz.
/// </summary>
public static class TrafficLightRules
{
    public const float Diameter = 12, Gap = 8, RightPad = 14;

    /// <summary>Düğmeleri kendisi çizen, boyutu ölçülmüş uygulamalar (DIP): genişlik, yükseklik.</summary>
    private static readonly Dictionary<string, (float W, float H)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["claude.exe"] = (138, 36),
        ["applicationframehost.exe"] = (138, 32), // Mağaza (UWP) uygulamaları
    };

    /// <param name="window">GetWindowRect (görünmez kenarlık dahil).</param>
    /// <param name="visible">DWMWA_EXTENDED_FRAME_BOUNDS (görünen çerçeve).</param>
    /// <param name="dwmButtons">DWMWA_CAPTION_BUTTON_BOUNDS, pencereye göre; boş olabilir.</param>
    /// <returns>Kaplanacak alan (ekran pikseli) ya da null (dokunma).</returns>
    public static Rect? Area(Rect window, Rect visible, Rect dwmButtons, float scale, string exeName, bool hasCaption)
    {
        if (visible.Width <= 0 || visible.Height <= 0) return null;
        if (dwmButtons.Width > 0 && dwmButtons.Height > 0)
        {
            int left = window.Left + dwmButtons.Left, top = Math.Max(visible.Top, window.Top + dwmButtons.Top);
            int right = Math.Min(visible.Right, window.Left + dwmButtons.Right), bottom = window.Top + dwmButtons.Bottom;
            if (right - left < 20 || bottom - top < 10) return null;
            return new Rect(left, top, right, bottom);
        }
        if (!hasCaption || !Known.TryGetValue(exeName, out var k)) return null;
        int w = (int)MathF.Round(k.W * scale), h = (int)MathF.Round(k.H * scale);
        if (visible.Width < w * 2) return null;
        return new Rect(visible.Right - w, visible.Top, visible.Right, visible.Top + h);
    }

    /// <summary>Dairelerin merkezlerinin x'i (DIP, alanın solundan): kırmızı, sarı, yeşil. Sağa yaslı.</summary>
    public static float CenterX(int index, float areaWidthDip)
    {
        float clusterW = 3 * Diameter + 2 * Gap;
        float x0 = MathF.Max(0, areaWidthDip - RightPad - clusterW);
        return x0 + Diameter / 2 + index * (Diameter + Gap);
    }

    /// <summary>Tıklanan düğme (0 kapat, 1 küçült, 2 büyüt) ya da -1; her dairenin çevresinde ±(Gap/2+Diameter/2) sütun.</summary>
    public static int Hit(float xDip, float areaWidthDip)
    {
        for (int i = 0; i < 3; i++)
            if (MathF.Abs(xDip - CenterX(i, areaWidthDip)) <= (Diameter + Gap) / 2) return i;
        return -1;
    }
}
