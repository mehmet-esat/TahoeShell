using System.Globalization;

namespace TahoeShell.Core.MenuBar;

/// <summary>Piksel dikdörtgeni (sağ/alt hariç).</summary>
public readonly record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>Menü çubuğu saati: "Per 12 Kas 00:33" (tr-TR, iş parçacığı kültüründen bağımsız).</summary>
public static class ClockFormat
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Format(DateTime local) => local.ToString("ddd d MMM HH:mm", Turkish);
}

/// <summary>Menü çubuğu yazısının tonu: açık (beyaz) ya da koyu.</summary>
public enum TextTone { Light, Dark }

public static class TextToneRule
{
    /// <summary>Bu parlaklıktan itibaren arka plan açık sayılır ve koyu yazı seçilir.</summary>
    public const double DarkTextThreshold = 0.6;

    public static TextTone For(double meanRelativeLuminance) =>
        meanRelativeLuminance >= DarkTextThreshold ? TextTone.Dark : TextTone.Light;

    /// <summary>Duvar kağıdı okunamadıysa beyaz yazı (gölgeyle her zeminde okunur).</summary>
    public static TextTone ForOrDefault(double? meanRelativeLuminance) =>
        meanRelativeLuminance is { } l ? For(l) : TextTone.Light;

    /// <summary>BGRA piksellerin ortalama göreli parlaklığı (sRGB → doğrusal, Rec. 709 katsayıları).</summary>
    public static double RelativeLuminance(ReadOnlySpan<byte> bgra)
    {
        int count = bgra.Length / 4;
        if (count == 0) return 0;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            int o = i * 4;
            sum += 0.0722 * Linear(bgra[o]) + 0.7152 * Linear(bgra[o + 1]) + 0.2126 * Linear(bgra[o + 2]);
        }
        return sum / count;
    }

    private static readonly double[] LinearTable = BuildTable();

    private static double Linear(byte c) => LinearTable[c];

    private static double[] BuildTable()
    {
        var t = new double[256];
        for (int i = 0; i < 256; i++)
        {
            double s = i / 255.0;
            t[i] = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return t;
    }
}

/// <summary>Menü çubuğundaki bir öğe ve DIP cinsinden genişliği.</summary>
public readonly record struct BarItem(string Id, float WidthDip);

public sealed record MenuBarLayoutResult(IReadOnlyDictionary<string, float> X, IReadOnlyList<string> Hidden);

public static class MenuBarLayout
{
    public const float EdgeMargin = 16, LeftGap = 17, RightGap = 15;

    /// <summary>
    /// Sol öğeler soldan, sağ öğeler sağdan dizilir. Sol taraf sağ tarafa yetişirse sol genel menüler
    /// sağdan başlayarak gizlenir; ilk iki sol öğe (logo, uygulama adı) asla gizlenmez.
    /// </summary>
    public static MenuBarLayoutResult Arrange(IReadOnlyList<BarItem> left, IReadOnlyList<BarItem> right, float barWidthDip)
    {
        var x = new Dictionary<string, float>();
        float rx = barWidthDip - EdgeMargin;
        for (int i = right.Count - 1; i >= 0; i--)
        {
            rx -= right[i].WidthDip;
            x[right[i].Id] = rx;
            if (i > 0) rx -= RightGap;
        }
        float limit = right.Count > 0 ? rx - LeftGap : barWidthDip - EdgeMargin;

        int visible = left.Count;
        while (visible > 2 && LeftEnd(left, visible) > limit) visible--;

        float lx = EdgeMargin;
        for (int i = 0; i < visible; i++)
        {
            x[left[i].Id] = lx;
            lx += left[i].WidthDip + LeftGap;
        }
        var hidden = new List<string>();
        for (int i = visible; i < left.Count; i++) hidden.Add(left[i].Id);
        return new MenuBarLayoutResult(x, hidden);
    }

    private static float LeftEnd(IReadOnlyList<BarItem> left, int count)
    {
        float end = EdgeMargin;
        for (int i = 0; i < count; i++) end += left[i].WidthDip + (i > 0 ? LeftGap : 0);
        return end;
    }
}

public static class AppName
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public const int MaxLength = 32;

    /// <summary>
    /// Yalnızca pencere başlığı bilinirken (Mağaza çerçevesi, yolu okunamayan korumalı süreç) ad: "Belge - Uygulama"
    /// biçiminde son parça uygulamadır; uzun başlık kısaltılır.
    /// </summary>
    public static string FromTitle(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle)) return "Uygulama";
        string t = windowTitle.Trim();
        int dash = t.LastIndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0 && dash + 3 < t.Length) t = t[(dash + 3)..].Trim();
        return t.Length <= MaxLength ? t : t[..(MaxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>Aktif uygulamanın menü çubuğunda görünen adı.</summary>
    public static string Display(string exePath, string? fileDescription, string? windowTitle = null)
    {
        string file = Path.GetFileName(exePath);
        if (file.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return "Gezgin";
        // Mağaza uygulamaları (Ayarlar, Hesap Makinesi…) ortak çerçeve sürecinde çalışır; adları pencere başlığıdır.
        if (file.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            return FromTitle(windowTitle);
        // Bazı uygulamalar (Mağaza Not Defteri) açıklamaya yalnızca dosya adını yazar: "Notepad.exe".
        if (!string.IsNullOrWhiteSpace(fileDescription) &&
            !fileDescription.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return fileDescription.Trim();

        string name = Path.GetFileNameWithoutExtension(file);
        if (name.Length == 0) return name;
        return char.ToUpper(name[0], Turkish) + name[1..];
    }
}

/// <summary>Monitörün ortasında bulunan üst pencerenin türü (tam ekran kararı için).</summary>
public enum WindowKind
{
    /// <summary>Sıradan uygulama penceresi.</summary>
    App,
    /// <summary>TahoeShell'in kendi penceresi (Spotlight, Mission Control...).</summary>
    Own,
    /// <summary>Masaüstü (Progman/WorkerW; duvar kağıdı programları da altında).</summary>
    Desktop,
    /// <summary>Explorer sürecinin masaüstü dışındaki pencereleri (Gezgin, Windows Alt+Tab, Görev Görünümü).</summary>
    Shell,
}

public static class FullscreenRule
{
    /// <summary>
    /// true/false; null: karar verilemez, önceki durum korunur. Kendi pencerelerimiz ve Explorer'ın ekranı kaplayan
    /// katmanları (Windows Alt+Tab, Görev Görünümü) null'dır: tam ekran oyunun üstüne geçici olarak gelirler,
    /// "tam ekran yok" sayılırsa çubuk ve dock oyunun üstünde açılıyordu.
    /// </summary>
    public static bool? Decide(WindowKind kind, Rect window, Rect monitor, bool isMaximized, bool visible, bool minimized)
    {
        if (kind == WindowKind.Own) return null;
        if (kind == WindowKind.Desktop || !visible || minimized) return false;
        bool full = IsFullscreen(window, monitor, false, isMaximized);
        if (kind == WindowKind.Shell) return full ? null : false;
        return full;
    }

    /// <summary>
    /// Pencere monitörü tamamen kaplıyorsa (kenarlık taşması dahil) ve masaüstü/kabuk değilse. Büyütülmüş
    /// (maximize) pencere yalnızca monitörle birebir aynı boyuttaysa sayılır: normal büyütülmüş pencere kenarlık
    /// kadar (≈8 px) taşar ve çubuk yer bırakınca monitörü kaplar; ama büyütülmüşken F11'e basılan pencere
    /// (Electron, tarayıcılar) büyütülmüş bayrağını korur ve tam olarak monitör boyutuna gelir.
    /// Büyütülmemiş ama boyutlandırılabilir (kalın kenarlıklı) pencere sayılmaz: tam ekrandan çıkınca monitörü
    /// kaplayan boyutta kalan uygulama penceresi çubuğu gizliyordu. Oyunlar ve F11 kenarlıksızdır.
    /// </summary>
    public static bool IsFullscreen(Rect window, Rect monitor, bool isDesktopOrShell, bool isMaximized = false, bool isResizable = false)
    {
        if (isDesktopOrShell) return false;
        bool covers = window.Left <= monitor.Left && window.Top <= monitor.Top &&
                      window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
        if (!covers) return false;
        if (!isMaximized) return !isResizable;
        const int tol = 1;
        return Math.Abs(window.Left - monitor.Left) <= tol && Math.Abs(window.Top - monitor.Top) <= tol &&
               Math.Abs(window.Right - monitor.Right) <= tol && Math.Abs(window.Bottom - monitor.Bottom) <= tol;
    }
}
