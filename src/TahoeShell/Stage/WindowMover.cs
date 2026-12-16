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
    /// şeritte görünsün): etkinleştirmeden eski yerinde açılır, hemen <paramref name="spot"/>'a (açıldığı yere göre
    /// ekran dışı konum) taşınır. Ekran dışı yer doğrudan SetWindowPlacement'a verilemiyor: Windows onu ekrana çekiyor
    /// (2026-12-16: 1540'a istenen pencere 768'de açıldı, kayıt da yanlış monitörü gösterdi). Açıp aynı anda taşıyınca
    /// pencere hiç görünmüyor (ölçüldü: yerinde bırakılan pencere 71 ms'de ekranda, taşınan 500 ms boyunca hiç).
    /// Büyütülmüş pencere ekran dışında normal boyutta durur. Yer bulunamazsa pencere yeniden küçültülür.
    /// </summary>
    public static MovedWindow? UnminimizeOffscreen(nint h, Func<CoreRect, (int X, int Y)?> spot)
    {
        var wp = NewPlacement();
        if (!GetWindowPlacement(h, ref wp)) return null;
        var n = wp.rcNormalPosition;
        bool maximized = (wp.flags & WPF_RESTORETOMAXIMIZED) != 0;
        var open = wp;
        open.flags = 0;
        open.showCmd = SW_SHOWNOACTIVATE;
        if (!SetWindowPlacement(h, ref open)) return null;
        if (!GetWindowRect(h, out var r) || spot(new CoreRect(r.Left, r.Top, r.Right, r.Bottom)) is not { } s
            || !MoveTo(h, s.X, s.Y))
        {
            wp.showCmd = SW_SHOWMINNOACTIVE;
            SetWindowPlacement(h, ref wp);
            return null;
        }
        return new MovedWindow(h, r.Left, r.Top, s.X, s.Y,
            Minimized: true, Maximized: maximized, n.Left, n.Top, n.Right, n.Bottom);
    }

    public static bool Exists(nint h) => IsWindow(h);

    public static bool IsMaximized(nint h) => IsZoomed(h);

    /// <summary>Yeri ve boyutu birlikte (Z sırası ve odak değişmez).</summary>
    public static bool SetRect(nint h, int x, int y, int w, int hgt) =>
        SetWindowPos(h, 0, x, y, w, hgt, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(nint h);
}
