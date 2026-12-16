using System.Runtime.InteropServices;
using TahoeShell.Core.Expose;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;

namespace TahoeShell.Stage;

/// <summary>
/// Sahne ↔ şerit geçişi: monitörü kaplayan kısa ömürlü katmanda pencerelerin canlı DWM küçük resimleri eski
/// yerlerinden yenisine kayar (~280 ms, ease-out). Gerçek pencereler bu sırada ekran dışındadır; bitince
/// <c>done</c> çağrılır (gelen pencereler yerine konur), katman kapanır.
/// </summary>
internal sealed unsafe class StageTransition : SurfaceWindow
{
    private const float DurationMs = 280;

    private sealed record Move(nint Thumb, Box From, Box To);

    private readonly List<Move> _moves = [];
    private readonly Action _done;
    private readonly Windows.System.DispatcherQueueTimer _timer;
    private readonly long _start;
    private bool _closed;

    public StageTransition(ShellHost host, MonitorInfo monitor, IReadOnlyList<(nint Source, RECT From, RECT To)> moves, Action done)
        : base(host, new RECT { left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Right, bottom = monitor.Bounds.Bottom })
    {
        _done = done;
        int ox = monitor.Bounds.Left, oy = monitor.Bounds.Top;
        static Box ToBox(RECT r, int ox, int oy) => new(r.left - ox, r.top - oy, r.right - r.left, r.bottom - r.top);
        foreach (var (source, from, to) in moves)
        {
            if (DwmRegisterThumbnail(Handle, source, out nint th) != 0) continue;
            var m = new Move(th, ToBox(from, ox, oy), ToBox(to, ox, oy));
            _moves.Add(m);
            Apply(m.Thumb, m.From);
        }
        _timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(8);
        _timer.Tick += (_, _) => Tick();
        _start = Environment.TickCount64;
        Show();
        _timer.Start();
    }

    private void Tick()
    {
        if (_closed) return;
        float t = Math.Min(1, (Environment.TickCount64 - _start) / DurationMs);
        float e = 1 - MathF.Pow(1 - t, 3); // ease-out cubic
        foreach (var m in _moves) Apply(m.Thumb, ExposeLayout.Lerp(m.From, m.To, e));
        if (t < 1) return;
        _timer.Stop();
        try { _done(); }
        catch (Exception ex) { Host.LogError(ex); }
        Dispose();
    }

    private static void Apply(nint thumb, Box b)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8,
            rcDestination = new RECT { left = (int)b.X, top = (int)b.Y, right = (int)(b.X + b.W), bottom = (int)(b.Y + b.H) },
            opacity = 255,
            fVisible = 1,
        };
        DwmUpdateThumbnailProperties(thumb, &p);
    }

    /// <summary>Animasyonu hemen bitirir (kapanış, monitör değişimi); <c>done</c> yine çağrılır.</summary>
    public void Finish()
    {
        if (_closed) return;
        _timer.Stop();
        try { _done(); }
        catch (Exception ex) { Host.LogError(ex); }
        Dispose();
    }

    public override void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
        foreach (var m in _moves) DwmUnregisterThumbnail(m.Thumb);
        _moves.Clear();
        base.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags;
        public RECT rcDestination, rcSource;
        public byte opacity;
        public int fVisible, fSourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(HWND dest, nint src, out nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(nint thumb, DWM_THUMBNAIL_PROPERTIES* props);
}
