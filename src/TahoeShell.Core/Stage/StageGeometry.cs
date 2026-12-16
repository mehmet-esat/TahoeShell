using TahoeShell.Core.MenuBar;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;

namespace TahoeShell.Core.Stage;

/// <summary>Sahne Yöneticisi geometrisi: pencerelerin saklanacağı ekran dışı yer ve şeritteki yuvalar.</summary>
public static class StageGeometry
{
    /// <summary>Yuva ölçüleri (DIP): genişlik, en çok yükseklik, sol boşluk, yuvalar arası; ekran dışı pay (piksel).</summary>
    public const float SlotW = 190, SlotMaxH = 130, Left = 18, Gap = 26;
    public const int Margin = 100;

    /// <summary>
    /// Windows'un MonitorFromRect(NEAREST) kuralı: en büyük kesişimli monitör, hiçbiriyle kesişmiyorsa en yakını.
    /// Eşitlikte ilk monitör.
    /// </summary>
    public static int NearestMonitor(Rect r, IReadOnlyList<Rect> monitors)
    {
        int best = 0;
        long bestArea = 0;
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            long w = Math.Min(r.Right, m.Right) - Math.Max(r.Left, m.Left);
            long h = Math.Min(r.Bottom, m.Bottom) - Math.Max(r.Top, m.Top);
            if (w > 0 && h > 0 && w * h > bestArea) { bestArea = w * h; best = i; }
        }
        if (bestArea > 0) return best;
        double bestDist = double.MaxValue;
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            double dx = Math.Max(0, Math.Max(m.Left - r.Right, r.Left - m.Right));
            double dy = Math.Max(0, Math.Max(m.Top - r.Bottom, r.Top - m.Bottom));
            double d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Pencerenin (boyutu korunarak) taşınacağı sol üst köşe: tüm monitörlerin dışında ve en yakın monitörü
    /// <paramref name="home"/> olan ilk aday (alt, üst, sol, sağ). Başka monitöre "en yakın" düşen pencere o
    /// monitörün DPI'ını alıp boyut değiştirirdi. Uygun aday yoksa null: pencereye dokunulmaz.
    /// </summary>
    public static (int X, int Y)? OffscreenSpot(Rect window, IReadOnlyList<Rect> monitors, int home)
    {
        if (monitors.Count == 0 || home < 0 || home >= monitors.Count) return null;
        int w = window.Right - window.Left, h = window.Bottom - window.Top;
        int minLeft = monitors.Min(m => m.Left), minTop = monitors.Min(m => m.Top);
        int maxRight = monitors.Max(m => m.Right), maxBottom = monitors.Max(m => m.Bottom);
        (int X, int Y)[] candidates =
        [
            (window.Left, maxBottom + Margin),
            (window.Left, minTop - h - Margin),
            (minLeft - w - Margin, window.Top),
            (maxRight + Margin, window.Top),
        ];
        foreach (var c in candidates)
        {
            var r = new Rect(c.X, c.Y, c.X + w, c.Y + h);
            if (NearestMonitor(r, monitors) == home) return c;
        }
        return null;
    }

    /// <summary>
    /// Şerit yuvaları, <paramref name="area"/> (monitöre göre piksel; menü çubuğu ile dock arası) içinde solda,
    /// dikeyde ortalı. Sığmazsa yuvalar ve aralıklar aynı oranla küçülür.
    /// </summary>
    public static Box[] Slots(Box area, int count, float scale)
    {
        if (count <= 0) return [];
        float w = SlotW * scale, h = SlotMaxH * scale, gap = Gap * scale;
        float total = count * h + (count - 1) * gap;
        if (total > area.H)
        {
            float f = area.H / total;
            w *= f; h *= f; gap *= f;
            total = area.H;
        }
        float x = area.X + Left * scale, y = area.Y + (area.H - total) / 2;
        var slots = new Box[count];
        for (int i = 0; i < count; i++) slots[i] = new Box(x, y + i * (h + gap), w, h);
        return slots;
    }

    /// <summary>Kaynağı oranını koruyarak yuvaya sığdırır, yuvada ortalar.</summary>
    public static Box Fit(Box slot, float srcW, float srcH)
    {
        if (srcW <= 0 || srcH <= 0) return slot;
        float w = slot.W, h = slot.W * srcH / srcW;
        if (h > slot.H) { h = slot.H; w = slot.H * srcW / srcH; }
        return new Box(slot.X + (slot.W - w) / 2, slot.Y + (slot.H - h) / 2, w, h);
    }
}
