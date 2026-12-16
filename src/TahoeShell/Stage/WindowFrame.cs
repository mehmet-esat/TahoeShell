using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

namespace TahoeShell.Stage;

/// <summary>
/// Pencerenin görünen çerçevesi (DWMWA_EXTENDED_FRAME_BOUNDS). GetWindowRect Windows 11'in görünmez boyutlandırma
/// kenarlarını (yanlarda ve altta ~7 px) ve büyütülmüş pencerenin monitörden taşan 8 px'ini de sayar; küçük resimde bu
/// kenarlar saydam çıkıyor, arkadaki gölge çerçeve gibi görünüyordu (2026-12-16).
/// </summary>
internal static class WindowFrame
{
    /// <summary>Pencere dikdörtgeninden görünen çerçeveye içe doğru paylar.</summary>
    public readonly record struct Insets(int Left, int Top, int Right, int Bottom);

    public static Insets InsetsOf(nint h)
    {
        if (!GetWindowRect(h, out var w) || DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out var f, Marshal.SizeOf<RECT>()) != 0)
            return default;
        var i = new Insets(f.left - w.left, f.top - w.top, w.right - f.right, w.bottom - f.bottom);
        // Saçma değerler (yarım yüklenmiş pencere): pay yok say.
        return i.Left < 0 || i.Top < 0 || i.Right < 0 || i.Bottom < 0 || i.Left > 32 || i.Top > 32 || i.Right > 32 || i.Bottom > 32
            ? default : i;
    }

    /// <summary>Pencere dikdörtgeni → görünen çerçeve.</summary>
    public static RECT Shrink(RECT window, Insets i) =>
        new() { left = window.left + i.Left, top = window.top + i.Top, right = window.right - i.Right, bottom = window.bottom - i.Bottom };

    /// <summary>Görünen çerçeve → pencere dikdörtgeni.</summary>
    public static RECT Grow(RECT frame, Insets i) =>
        new() { left = frame.left - i.Left, top = frame.top - i.Top, right = frame.right + i.Right, bottom = frame.bottom + i.Bottom };

    /// <summary>DWM küçük resminin kaynak dikdörtgeni (pencereye göre): yalnızca görünen çerçeve.</summary>
    public static RECT? SourceCrop(nint h)
    {
        if (!GetWindowRect(h, out var w)) return null;
        var i = InsetsOf(h);
        if (i == default) return null;
        return new RECT { left = i.Left, top = i.Top, right = w.right - w.left - i.Right, bottom = w.bottom - w.top - i.Bottom };
    }

    private const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, uint attr, out RECT value, int size);
}
