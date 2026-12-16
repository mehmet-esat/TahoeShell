using System.Runtime.InteropServices;
using TahoeShell.Core.Stage;
using CoreRect = TahoeShell.Core.MenuBar.Rect;

namespace TahoeShell.Stage;

/// <summary>
/// Başka süreçlerin pencerelerini taşır (boyut, Z sırası ve büyütülmüş durum korunur). Bekçi süreç de kullanır:
/// kabuk çökünce ekran dışındaki pencereler eski yerine konur.
/// </summary>
internal static partial class WindowMover
{
    private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;

    private const int WPF_RESTORETOMAXIMIZED = 0x2;
    private const int SW_SHOWNORMAL = 1, SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public POINT ptMinPosition, ptMaxPosition;
        public RECT rcNormalPosition;
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindow(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, out RECT r);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowPlacement(nint h, ref WINDOWPLACEMENT wp);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPlacement(nint h, ref WINDOWPLACEMENT wp);

    private static WINDOWPLACEMENT NewPlacement() => new() { length = Marshal.SizeOf<WINDOWPLACEMENT>() };

    public static bool TryGetRect(nint h, out CoreRect r)
    {
        bool ok = GetWindowRect(h, out var w);
        r = new CoreRect(w.Left, w.Top, w.Right, w.Bottom);
        return ok;
    }

    /// <summary>Sol üst köşeyi taşır. Yönetici olarak çalışan pencerelerde Windows izin vermez: false.</summary>
    public static bool MoveTo(nint h, int x, int y) =>
        SetWindowPos(h, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    /// <summary>
    /// Kayıttaki pencereleri eski hâline koyar (kapatma, kapanış, çökme sonrası bekçi): yalnızca hâlâ var olan ve bizim
    /// koyduğumuz yerde duranları. Kullanıcının küçülttüğü pencere yeniden küçültülür (odak almadan; büyütülmüş açılacak
    /// olan SW_SHOWMINIMIZED ister: WPF_RESTORETOMAXIMIZED yalnızca onunla geçerli).
    /// </summary>
    public static void RestoreAll(IEnumerable<MovedWindow> moved)
    {
        foreach (var m in moved)
        {
            if (!CanRestore(m)) continue;
            if (m.Minimized) Place(m, m.Maximized ? SW_SHOWMINIMIZED : SW_SHOWMINNOACTIVE);
            else MoveTo((nint)m.Hwnd, m.Left, m.Top);
        }
    }

    /// <summary>Pencere sahneye geri gelir: eski yerine, küçültülerek şeride inmişse özgün durumunda (büyütülmüş/normal).</summary>
    public static void RestoreToStage(MovedWindow m)
    {
        if (!CanRestore(m)) return;
        if (m.Minimized) Place(m, m.Maximized ? SW_SHOWMAXIMIZED : SW_SHOWNORMAL);
        else MoveTo((nint)m.Hwnd, m.Left, m.Top);
    }

    private static bool CanRestore(MovedWindow m)
    {
        nint h = (nint)m.Hwnd;
        return IsWindow(h) && TryGetRect(h, out var r) && m.IsRestorable(r.Left, r.Top);
    }

    private static void Place(MovedWindow m, int showCmd)
    {
        var wp = NewPlacement();
        if (!GetWindowPlacement((nint)m.Hwnd, ref wp)) return;
        wp.flags = m.Maximized ? WPF_RESTORETOMAXIMIZED : 0;
        wp.showCmd = showCmd;
        wp.rcNormalPosition = new RECT { Left = m.NormalLeft, Top = m.NormalTop, Right = m.NormalRight, Bottom = m.NormalBottom };
        SetWindowPlacement((nint)m.Hwnd, ref wp);
    }

    /// <summary>
    /// Küçültülmüş pencereyi küçültülmemiş olarak ekran dışında açar (DWM küçültülmüş pencerenin canlı resmini çizmez;
    /// şeritte görünsün). <paramref name="spot"/>: pencerenin normal yerine göre ekran dışı konum. Normal yer çalışma
    /// alanı koordinatlarındadır (ekran koordinatlarından menü çubuğu kadar kayık olabilir): konum farkla kaydırılır,
    /// ekran dışı konumdaki 100 px pay bu kaymayı karşılar. Büyütülmüş pencere ekran dışında normal boyutta durur.
    /// </summary>
    public static MovedWindow? UnminimizeOffscreen(nint h, Func<CoreRect, (int X, int Y)?> spot)
    {
        var wp = NewPlacement();
        if (!GetWindowPlacement(h, ref wp)) return null;
        var n = wp.rcNormalPosition;
        if (spot(new CoreRect(n.Left, n.Top, n.Right, n.Bottom)) is not { } s) return null;
        int dx = s.X - n.Left, dy = s.Y - n.Top;
        bool maximized = (wp.flags & WPF_RESTORETOMAXIMIZED) != 0;
        var off = wp;
        off.flags = 0;
        off.showCmd = SW_SHOWNOACTIVATE;
        off.rcNormalPosition = new RECT { Left = n.Left + dx, Top = n.Top + dy, Right = n.Right + dx, Bottom = n.Bottom + dy };
        if (!SetWindowPlacement(h, ref off) || !GetWindowRect(h, out var r)) return null;
        return new MovedWindow(h, r.Left - dx, r.Top - dy, r.Left, r.Top,
            Minimized: true, Maximized: maximized, n.Left, n.Top, n.Right, n.Bottom);
    }

    public static bool Exists(nint h) => IsWindow(h);
}
