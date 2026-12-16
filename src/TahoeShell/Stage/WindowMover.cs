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

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindow(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, out RECT r);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);

    public static bool TryGetRect(nint h, out CoreRect r)
    {
        bool ok = GetWindowRect(h, out var w);
        r = new CoreRect(w.Left, w.Top, w.Right, w.Bottom);
        return ok;
    }

    /// <summary>Sol üst köşeyi taşır. Yönetici olarak çalışan pencerelerde Windows izin vermez: false.</summary>
    public static bool MoveTo(nint h, int x, int y) =>
        SetWindowPos(h, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    /// <summary>Kayıttaki pencereleri eski yerine koyar: yalnızca hâlâ var olan ve bizim koyduğumuz yerde duranları.</summary>
    public static void RestoreAll(IEnumerable<MovedWindow> moved)
    {
        foreach (var m in moved)
        {
            nint h = (nint)m.Hwnd;
            if (!IsWindow(h) || !TryGetRect(h, out var r) || !m.IsRestorable(r.Left, r.Top)) continue;
            MoveTo(h, m.Left, m.Top);
        }
    }

    public static bool Exists(nint h) => IsWindow(h);
}
