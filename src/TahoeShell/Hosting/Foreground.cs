using Windows.Win32;
using Windows.Win32.Foundation;

namespace TahoeShell.Hosting;

/// <summary>
/// Açılır menü ve panellerin odak alması. Windows'un ön plan kilidi bazen (ör. kabuğun kendi açılır paneli
/// kapandıktan sonra) <c>SetForegroundWindow</c>'u reddeder; o zaman ön plandaki pencerenin iş parçacığının
/// girdisine geçici olarak bağlanıp yeniden denenir.
/// </summary>
internal static unsafe class Foreground
{
    public static bool TryActivate(HWND hwnd)
    {
        if (PInvoke.SetForegroundWindow(hwnd)) return true;
        HWND fg = PInvoke.GetForegroundWindow();
        uint fgThread = fg.IsNull ? 0 : PInvoke.GetWindowThreadProcessId(fg, null);
        uint me = PInvoke.GetCurrentThreadId();
        if (fgThread == 0 || fgThread == me) return false;
        if (!PInvoke.AttachThreadInput(me, fgThread, true)) return false;
        try
        {
            PInvoke.BringWindowToTop(hwnd);
            return PInvoke.SetForegroundWindow(hwnd);
        }
        finally { PInvoke.AttachThreadInput(me, fgThread, false); }
    }
}
