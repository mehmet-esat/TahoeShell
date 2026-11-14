using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TahoeShell.MenuBar;

/// <summary>
/// Çubuk/dock tam ekrandan sonra yerini geri alınca Windows büyütülmüş pencereleri yeniden yerleştirir ama ekranın
/// yarısına/çeyreğine yapıştırılmış (snap) pencereleri yerleştirmez: onlar çubuğun ve dock'un altında kalıyordu.
/// Bu yardımcı o monitördeki yapıştırılmış pencereleri yeni çalışma alanına sığdırır.
/// </summary>
internal static unsafe partial class WorkArea
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint cbSize; public RECT Monitor, Work; public uint Flags; }

    private static nint _monitor;
    private static RECT _work;
    private static readonly List<nint> _found = [];

    public static void FitArrangedWindows(nint monitor)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfoW(monitor, &mi)) return;
        _monitor = monitor;
        _work = mi.Work;
        _found.Clear();
        EnumWindows(&Collect, 0);
        foreach (nint h in _found)
        {
            if (!GetWindowRect(h, out var r)) continue;
            RECT v;
            if (DwmGetWindowAttribute(h, 9 /*EXTENDED_FRAME_BOUNDS*/, &v, sizeof(RECT)) != 0) v = r;
            // Görünen çerçeve çalışma alanının dışına taşıyorsa (çubuğun ya da dock'un altına) içeri çek; görünmez kenarlık korunur.
            const int slack = 2;
            if (v.Top >= _work.Top - slack && v.Bottom <= _work.Bottom + slack) continue;
            int top = v.Top < _work.Top ? r.Top + (_work.Top - v.Top) : r.Top;
            int bottom = v.Bottom > _work.Bottom ? r.Bottom - (v.Bottom - _work.Bottom) : r.Bottom;
            if (bottom - top < 100) continue;
            SetWindowPos(h, 0, r.Left, top, r.Right - r.Left, bottom - top, 0x0004 /*NOZORDER*/ | 0x0010 /*NOACTIVATE*/);
        }
        _found.Clear();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Collect(nint h, nint l)
    {
        if (IsWindowVisible(h) && !IsIconic(h) && !IsZoomed(h) && IsWindowArranged(h) && MonitorFromWindow(h, 0) == _monitor)
            _found.Add(h);
        return 1;
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetMonitorInfoW(nint m, MONITORINFO* mi);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> f, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowArranged(nint h);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromWindow(nint h, uint flags);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint h, int attr, void* value, int size);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, out RECT r);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);
}
