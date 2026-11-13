using System.Numerics;

namespace TahoeShell.Core.Expose;

/// <summary>Mission Control yerleşimi: pencereleri oranlarını koruyarak bir alana ızgara hâlinde sığdırır.</summary>
public static class ExposeLayout
{
    public readonly record struct Box(float X, float Y, float W, float H)
    {
        public Vector2 Center => new(X + W / 2, Y + H / 2);
    }

    /// <summary>
    /// Satır sayısını, pencerelerin toplam görünen alanı en büyük olacak şekilde seçer. Pencereler ekranda
    /// yukarıdan aşağı, soldan sağa sıralanıp yerleştirilir (kabaca eski yerlerine yakın kalsınlar).
    /// Hiçbir pencere gerçek boyutundan büyütülmez. Dönen kutular girdi sırasıyladır.
    /// </summary>
    public static Box[] Arrange(IReadOnlyList<Box> windows, Box area, float gap)
    {
        int n = windows.Count;
        if (n == 0) return [];
        var order = Enumerable.Range(0, n)
            .OrderBy(i => windows[i].Center.Y).ThenBy(i => windows[i].Center.X).ToArray();
        Box[]? best = null;
        float bestArea = -1;
        for (int rows = 1; rows <= n; rows++)
        {
            int cols = (n + rows - 1) / rows;
            float cellW = (area.W - (cols - 1) * gap) / cols, cellH = (area.H - (rows - 1) * gap) / rows;
            if (cellW <= 0 || cellH <= 0) continue;
            var result = new Box[n];
            float total = 0;
            for (int k = 0; k < n; k++)
            {
                int r = k / cols, c = k % cols;
                int inRow = Math.Min(cols, n - r * cols);
                // Son satır eksikse ortalanır.
                float rowOffset = (cols - inRow) * (cellW + gap) / 2;
                var w = windows[order[k]];
                float s = MathF.Min(1, MathF.Min(cellW / w.W, cellH / w.H));
                float bw = w.W * s, bh = w.H * s;
                float x = area.X + rowOffset + c * (cellW + gap) + (cellW - bw) / 2;
                float y = area.Y + r * (cellH + gap) + (cellH - bh) / 2;
                result[order[k]] = new Box(x, y, bw, bh);
                total += bw * bh;
            }
            if (total > bestArea) { bestArea = total; best = result; }
        }
        return best ?? [];
    }

    /// <summary>Animasyon ara değeri (ease-out kübik).</summary>
    public static Box Lerp(Box a, Box b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        float e = 1 - MathF.Pow(1 - t, 3);
        return new Box(a.X + (b.X - a.X) * e, a.Y + (b.Y - a.Y) * e, a.W + (b.W - a.W) * e, a.H + (b.H - a.H) * e);
    }
}
