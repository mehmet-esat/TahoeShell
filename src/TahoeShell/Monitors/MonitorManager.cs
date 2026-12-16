using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.MenuBar;
using TahoeShell.Hosting;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace TahoeShell.Monitors;

/// <summary>Bir monitör: tutamaç, aygıt adı, piksel sınırları, DPI ölçeği.</summary>
internal sealed record MonitorInfo(nint Handle, string DeviceName, Rect Bounds, float Scale, bool IsPrimary);

/// <summary>
/// Monitör listesini tutar; ekran düzeni ya da ölçek değişince (500 ms gecikmeyle, art arda gelen
/// bildirimler tek seferde) yeniden sayar ve <see cref="Changed"/> olayını verir.
/// </summary>
internal sealed unsafe class MonitorManager : IDisposable
{
    private readonly ShellHost _host;
    private readonly Windows.System.DispatcherQueueTimer _debounce;

    public IReadOnlyList<MonitorInfo> Monitors { get; private set; }

    public event Action? Changed;

    public MonitorManager(ShellHost host)
    {
        _host = host;
        Monitors = Enumerate();
        _debounce = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(500);
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) =>
        {
            // Zamanlayıcı geri çağrısı WindowRouter'dan geçmez: hata burada günlüğe yazılır.
            try { Refresh(); }
            catch (Exception e) { host.LogError(e); }
        };
        host.DisplayChanged += ScheduleRefresh;
    }

    /// <summary>Monitör düzeninin değişmiş olabileceği her bildirimde çağrılır.</summary>
    public void ScheduleRefresh()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    public MonitorInfo? FromWindow(HWND hwnd)
    {
        nint h = (nint)PInvoke.MonitorFromWindow(hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        foreach (var m in Monitors) if (m.Handle == h) return m;
        return null;
    }

    private void Refresh()
    {
        var fresh = Enumerate();
        if (fresh.SequenceEqual(Monitors)) return;
        Monitors = fresh;
        Hosting.FsTrace.Write("monitörler değişti: " + string.Join("; ", fresh.Select(m => $"{m.DeviceName} {m.Bounds.Left},{m.Bounds.Top},{m.Bounds.Right},{m.Bounds.Bottom} x{m.Scale}")));
        Changed?.Invoke();
    }

    private static List<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        var handle = GCHandle.Alloc(list);
        try { PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &EnumProc, (LPARAM)GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        // Ana monitör önce, sonra soldan sağa: çubuklar tutarlı sırayla kurulsun.
        return [.. list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top)];
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumProc(HMONITOR monitor, HDC hdc, RECT* rect, LPARAM data)
    {
        try
        {
            var info = new MONITORINFOEXW();
            info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info)) return true;
            var r = info.monitorInfo.rcMonitor;
            float scale = 1;
            if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
                scale = dpi / 96f;
            string device = info.szDevice.ToString();
            bool primary = (info.monitorInfo.dwFlags & 1) != 0; // MONITORINFOF_PRIMARY
            ((List<MonitorInfo>)GCHandle.FromIntPtr((nint)data.Value).Target!)
                .Add(new MonitorInfo((nint)monitor.Value, device, new Rect(r.left, r.top, r.right, r.bottom), scale, primary));
        }
        catch (Exception) { } // geri çağrıdan istisna kaçmamalı
        return true;
    }

    public void Dispose()
    {
        _host.DisplayChanged -= ScheduleRefresh;
        _debounce.Stop();
    }
}
