using TahoeShell.Core.MenuBar;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.MenuBar;

/// <summary>
/// Tam ekran algılamanın tek yeri: menü çubuğu, dock, klavye kancası ve etkin köşeler aynı kuralı kullanır
/// (<see cref="FullscreenRule.Decide"/>). Herhangi bir iş parçacığından çağrılabilir.
/// </summary>
internal static unsafe class FullscreenProbe
{
    /// <summary>
    /// Monitörün ortasındaki üst pencere monitörü tam ekran kaplıyor mu; null: karar verilemez (durum korunur).
    /// Ön plan penceresine değil ortadaki pencereye bakılır: tam ekran oyun açıkken odak diğer monitöre geçse de
    /// çubuk oyunun üstüne çıkmaz.
    /// </summary>
    public static bool? AtCenter(Rect monitor)
    {
        HWND hit = PInvoke.WindowFromPoint(new System.Drawing.Point((monitor.Left + monitor.Right) / 2, (monitor.Top + monitor.Bottom) / 2));
        if (hit.IsNull) return false;
        HWND root = PInvoke.GetAncestor(hit, GET_ANCESTOR_FLAGS.GA_ROOT);
        return root.IsNull ? false : Classify(root, monitor);
    }

    /// <summary>Tanı günlüğü için monitörün ortasındaki üst pencere.</summary>
    public static string DescribeCenter(Rect monitor)
    {
        HWND hit = PInvoke.WindowFromPoint(new System.Drawing.Point((monitor.Left + monitor.Right) / 2, (monitor.Top + monitor.Bottom) / 2));
        return Hosting.FsTrace.Describe(hit.IsNull ? 0 : (nint)PInvoke.GetAncestor(hit, GET_ANCESTOR_FLAGS.GA_ROOT).Value);
    }

    /// <summary>
    /// Ön plandaki pencere <paramref name="monitor"/>'ü (verilmezse kendi monitörünü) tam ekran kaplıyor mu
    /// (oyun, video). Masaüstü (WorkerW dahil) sayılmaz; belirsiz durum "hayır" sayılır.
    /// </summary>
    public static bool ForegroundIsFullscreen(Rect? monitor = null)
    {
        HWND fg = PInvoke.GetForegroundWindow();
        if (fg.IsNull) return false;
        if (monitor is { } given) return Classify(fg, given) == true;
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(fg, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), ref mi)) return false;
        var m = mi.rcMonitor;
        return Classify(fg, new Rect(m.left, m.top, m.right, m.bottom)) == true;
    }

    private static bool? Classify(HWND root, Rect monitor)
    {
        uint pid, shellPid;
        PInvoke.GetWindowThreadProcessId(root, &pid);
        PInvoke.GetWindowThreadProcessId(PInvoke.GetShellWindow(), &shellPid);
        WindowKind kind = pid == (uint)Environment.ProcessId ? WindowKind.Own
            : IsDesktopClass(root) ? WindowKind.Desktop
            : pid == shellPid ? WindowKind.Shell
            : WindowKind.App;
        if (!PInvoke.GetWindowRect(root, out RECT r)) return false;
        return FullscreenRule.Decide(kind, new Rect(r.left, r.top, r.right, r.bottom), monitor,
            isMaximized: PInvoke.IsZoomed(root), visible: PInvoke.IsWindowVisible(root), minimized: PInvoke.IsIconic(root));
        // Not: kenarlıklı pencereyi tam ekran saymama denemesi (isResizable) oyunlarda menü çubuğunu oyunun üstüne
        // çıkardı (LoL); geri alındı. Monitörü kaplayan büyütülmemiş pencere yine tam ekran sayılır.
    }

    private static bool IsDesktopClass(HWND hwnd)
    {
        Span<char> buf = stackalloc char[32];
        int n = PInvoke.GetClassName(hwnd, buf);
        var name = buf[..Math.Max(n, 0)];
        return name.SequenceEqual("Progman") || name.SequenceEqual("WorkerW");
    }
}
