using System.Runtime.InteropServices;
using TahoeShell.Core.Devices;
using TahoeShell.Hosting;

namespace TahoeShell.Services;

/// <summary>
/// Harici monitör parlaklığı (DDC/CI, dxva2). <see cref="Refresh"/> arka planda monitörleri yeniden sayar ve
/// parlaklığı bir kez okur (yoklama yok; denetim merkezi açılınca ve kabuk açılırken). <see cref="Set"/> son değer
/// kazanır yazıcısıyla her destekleyen monitöre kendi aralığında yazar; bir monitörün hatası diğerini durdurmaz.
/// Monitör tutamaçları her yenilemede bırakılıp yeniden alınır, böylece monitör değişimi ayrıca izlenmez.
/// <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed unsafe partial class BrightnessService : IDisposable
{
    private readonly record struct Ddc(nint Handle, uint Min, uint Max);

    private readonly ShellHost _host;
    private readonly CoalescingWorker<float> _writer;
    private readonly object _lock = new(); // tutamaçlar: yenileme ve yazma aynı anda dokunmasın
    private List<Ddc> _monitors = [];
    private List<(uint Count, PhysicalMonitor[] Array)> _owned = [];
    private int _refreshing;
    private bool _disposed;

    public bool Supported { get; private set; }
    public float Level { get; private set; }
    public event Action? Changed;

    public BrightnessService(ShellHost host)
    {
        _host = host;
        _writer = new CoalescingWorker<float>(Write, host.LogError);
    }

    public void Refresh()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        _ = Task.Run(() =>
        {
            try
            {
                var (supported, level) = Read();
                _host.Post(() =>
                {
                    if (_disposed) return;
                    bool changed = supported != Supported || MathF.Abs(level - Level) > 0.001f;
                    Supported = supported;
                    Level = level;
                    if (changed) Changed?.Invoke();
                });
            }
            catch (Exception e) { _host.LogError(e); }
            finally { Volatile.Write(ref _refreshing, 0); }
        });
    }

    public void Set(float level)
    {
        Level = Math.Clamp(level, 0f, 1f);
        _writer.Push(Level);
    }

    private (bool Supported, float Level) Read()
    {
        lock (_lock)
        {
            if (_disposed) return (false, 0);
            ReleaseAll();
            var monitors = new List<Ddc>();
            var levels = new List<(uint, uint, uint)>();
            foreach (var hmon in EnumerateMonitors())
            {
                if (GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out uint count) == 0 || count == 0 || count > 16) continue;
                var arr = new PhysicalMonitor[count];
                fixed (PhysicalMonitor* p = arr)
                    if (GetPhysicalMonitorsFromHMONITOR(hmon, count, p) == 0) continue;
                _owned.Add((count, arr));
                foreach (var m in arr)
                {
                    // DDC/CI okuması ara sıra ilk denemede başarısız olur (1c spike).
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        if (GetMonitorBrightness(m.Handle, out uint min, out uint cur, out uint max) != 0 && max > min)
                        {
                            monitors.Add(new Ddc(m.Handle, min, max));
                            levels.Add((cur, min, max));
                            break;
                        }
                        Thread.Sleep(100);
                    }
                }
            }
            _monitors = monitors;
            return (monitors.Count > 0, DeviceRules.FromMonitors(levels));
        }
    }

    private void Write(float level)
    {
        bool lostAll = false;
        lock (_lock)
        {
            if (_monitors.Count == 0) return;
            List<Ddc>? failed = null;
            foreach (var m in _monitors)
            {
                uint value = DeviceRules.ToMonitor(level, m.Min, m.Max);
                // DDC/CI yazması da ara sıra ilk denemede düşer; ikinci de düşerse monitör artık yanıt vermiyor sayılır.
                if (SetMonitorBrightness(m.Handle, value) != 0) continue;
                Thread.Sleep(50);
                if (SetMonitorBrightness(m.Handle, value) != 0) continue;
                _host.LogError(new InvalidOperationException(
                    $"SetMonitorBrightness başarısız (hata {Marshal.GetLastPInvokeError()}); monitör sonraki yenilemeye kadar listeden çıkarıldı"));
                (failed ??= []).Add(m);
            }
            if (failed is null) return;
            _monitors = _monitors.Except(failed).ToList();
            lostAll = _monitors.Count == 0;
        }
        if (lostAll)
            _host.Post(() =>
            {
                if (_disposed || !Supported) return;
                Supported = false;
                Changed?.Invoke();
            });
    }

    private void ReleaseAll()
    {
        foreach (var (count, arr) in _owned)
            fixed (PhysicalMonitor* p = arr) DestroyPhysicalMonitors(count, p);
        _owned = [];
        _monitors = [];
    }

    public void Dispose()
    {
        _writer.Dispose();
        lock (_lock)
        {
            _disposed = true;
            ReleaseAll();
        }
    }

    // ---- dxva2 ----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public nint Handle;
        public fixed char Description[128];
    }

    [LibraryImport("dxva2.dll")] private static partial int GetNumberOfPhysicalMonitorsFromHMONITOR(nint hmon, out uint count);
    [LibraryImport("dxva2.dll")] private static partial int GetPhysicalMonitorsFromHMONITOR(nint hmon, uint count, PhysicalMonitor* arr);
    [LibraryImport("dxva2.dll")] private static partial int GetMonitorBrightness(nint h, out uint min, out uint cur, out uint max);
    [LibraryImport("dxva2.dll", SetLastError = true)] private static partial int SetMonitorBrightness(nint h, uint value);
    [LibraryImport("dxva2.dll")] private static partial int DestroyPhysicalMonitors(uint count, PhysicalMonitor* arr);
    [LibraryImport("user32.dll")] private static partial int EnumDisplayMonitors(nint hdc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> proc, nint data);

    [ThreadStatic] private static List<nint>? t_found;

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint hmon, nint hdc, nint rect, nint data)
    {
        t_found?.Add(hmon);
        return 1;
    }

    private static List<nint> EnumerateMonitors()
    {
        t_found = [];
        try
        {
            EnumDisplayMonitors(0, 0, &OnMonitor, 0);
            return t_found;
        }
        finally { t_found = null; }
    }
}
