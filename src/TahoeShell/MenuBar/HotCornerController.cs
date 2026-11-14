using System.Runtime.InteropServices;
using TahoeShell.Core.Config;
using TahoeShell.Hosting;
using Windows.Win32;

namespace TahoeShell.MenuBar;

/// <summary>
/// Etkin köşeler: imleç bir monitörün köşe pikseline gelip <see cref="DwellMs"/> kalınca köşenin eylemi bir kez
/// çalışır; imleç köşeden çıkınca yeniden kurulur. Fare tuşu basılıyken (pencere sürükleme) ve o monitörde tam ekran
/// uygulama varken çalışmaz. Yoklama 50 ms (GetCursorPos; boşta CPU'ya etkisi ölçülemeyecek kadar küçük).
/// </summary>
internal sealed unsafe partial class HotCornerController : IDisposable
{
    private const int DwellMs = 120;
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly Windows.System.DispatcherQueueTimer _timer;
    private HotCorner? _corner;
    private long _enteredAt;
    private bool _fired;

    public HotCornerController(ShellHost host, MenuBarManager bars)
    {
        _host = host;
        _bars = bars;
        _timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => { try { Poll(); } catch (Exception e) { _host.LogError(e); } };
        _timer.Start();
    }

    private void Poll()
    {
        if (_host.Config.HotCorners.Count == 0) { _corner = null; return; }
        POINT pt;
        if (!GetCursorPos(&pt)) return;
        nint mon = MonitorFromPoint(pt, 2 /*NEAREST*/);
        var bar = _bars.Bars.FirstOrDefault(b => b.Monitor.Handle == mon);
        if (bar is null) { _corner = null; return; }
        var hit = HotCorners.Hit(pt.X, pt.Y, bar.Monitor.Bounds);
        if (hit != _corner)
        {
            _corner = hit;
            _enteredAt = Environment.TickCount64;
            _fired = false;
            return;
        }
        if (hit is not { } corner || _fired || Environment.TickCount64 - _enteredAt < DwellMs) return;
        _fired = true;
        if (ButtonDown() || bar.IsFullscreenHidden || ForegroundCoversMonitor(bar.Monitor.Bounds)) return;
        Run(HotCorners.Get(_host.Config, corner));
    }

    private void Run(HotCornerAction action)
    {
        switch (action)
        {
            case HotCornerAction.MissionControl: _host.RaiseCommand(7); break;
            case HotCornerAction.Apps: _host.RaiseCommand(2); break;
            case HotCornerAction.Notifications: _host.RaiseCommand(3); break;
            case HotCornerAction.Spotlight: _host.RaiseCommand(1); break;
            case HotCornerAction.Lock: LockWorkStation(); break;
        }
    }

    /// <summary>
    /// Öndeki pencere monitörü kaplıyor mu (kenarlıklı ya da pencereli-tam ekran oyunlar dahil): oyunda imleç kamera
    /// kaydırmak için köşeye gider, eylem çalışmamalı.
    /// </summary>
    private static bool ForegroundCoversMonitor(TahoeShell.Core.MenuBar.Rect m)
    {
        nint fg = GetForegroundWindow();
        if (fg == 0 || !GetWindowRect(fg, out var r)) return false;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, out RECT r);

    private static bool ButtonDown() =>
        (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetCursorPos(POINT* p);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromPoint(POINT pt, uint flags);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int vk);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool LockWorkStation();

    public void Dispose() => _timer.Stop();
}
