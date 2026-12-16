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
/// Sahne ↔ şerit geçişi: kısa ömürlü katmanda pencerelerin canlı DWM küçük resimleri (görünen çerçeveleri) eski
/// yerlerinden yenisine kayar (~280 ms, ease-out). Katman ekrana geldikten sonra (DwmFlush) gerçek pencereler ekran
/// dışına taşınabilir; bitince <c>done</c> çağrılır (gelen pencereler yerine konur), pencereler çizildikten sonra katman
/// kapanır. Katman monitörün tamamını kaplamaz (menü çubuğu ile dock arası): tam ekran pencere sayılıp çubuklara
/// ABN_FULLSCREENAPP gönderdiriyordu (2026-12-16 günlüğü).
/// </summary>
internal sealed unsafe class StageTransition : SurfaceWindow
{
    private const float DurationMs = 280;

    private sealed record Move(nint Thumb, Box From, Box To, RECT? Crop);

    private readonly List<Move> _moves = [];
    private readonly Action _done;
    private readonly Windows.System.DispatcherQueueTimer _timer;
    private readonly System.Diagnostics.Stopwatch _clock = new(); // TickCount64 15,6 ms adımlı: kayma kesik kesikti
    private bool _closed;

    /// <param name="layer">Katmanın ekrandaki yeri (piksel).</param>
    /// <param name="moves">Kaynak pencere ve görünen çerçevesinin başlangıç/bitiş yeri (ekran pikseli).</param>
    public StageTransition(ShellHost host, RECT layer, IReadOnlyList<(nint Source, RECT From, RECT To)> moves, Action done)
        : base(host, layer)
    {
        _done = done;
        int ox = layer.left, oy = layer.top;
        static Box ToBox(RECT r, int ox, int oy) => new(r.left - ox, r.top - oy, r.right - r.left, r.bottom - r.top);
        foreach (var (source, from, to) in moves)
        {
            if (DwmRegisterThumbnail(Handle, source, out nint th) != 0) continue;
            var m = new Move(th, ToBox(from, ox, oy), ToBox(to, ox, oy), WindowFrame.SourceCrop(source));
            _moves.Add(m);
            Apply(m, m.From);
        }
        _timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(4);
        _timer.Tick += (_, _) => Tick();
        Show();
        DwmFlush(); // katman çizilmeden gerçek pencere taşınırsa bir kare boşluk görünüyordu
        _clock.Start();
        _timer.Start();
    }

    /// <summary>Menü çubuğu ile dock arası, monitör genişliğinde; tam ekran sayılmasın diye monitörden en az 1 px kısa.</summary>
    public static RECT LayerRect(TahoeShell.Core.MenuBar.Rect monitor, TahoeShell.Core.MenuBar.Rect work)
    {
        var r = new RECT { left = monitor.Left, top = work.Top, right = monitor.Right, bottom = work.Bottom };
        if (r.top <= monitor.Top && r.bottom >= monitor.Bottom) r.bottom = monitor.Bottom - 1;
        return r;
    }

    private void Tick()
    {
        if (_closed) return;
        float t = Math.Min(1, (float)(_clock.Elapsed.TotalMilliseconds / DurationMs));
        float e = 1 - MathF.Pow(1 - t, 3); // ease-out cubic
        foreach (var m in _moves) Apply(m, ExposeLayout.Lerp(m.From, m.To, e));
        if (t < 1) return;
        Finish();
    }

    private static void Apply(Move m, Box b)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8 | (m.Crop is null ? 0u : 0x2),
            rcDestination = new RECT { left = (int)MathF.Round(b.X), top = (int)MathF.Round(b.Y), right = (int)MathF.Round(b.X + b.W), bottom = (int)MathF.Round(b.Y + b.H) },
            rcSource = m.Crop ?? default,
            opacity = 255,
            fVisible = 1,
        };
        DwmUpdateThumbnailProperties(m.Thumb, &p);
    }

    /// <summary>Animasyonu hemen bitirir (kapanış, monitör değişimi); <c>done</c> yine çağrılır.</summary>
    public void Finish()
    {
        if (_closed) return;
        _timer.Stop();
        try { _done(); }
        catch (Exception ex) { Host.LogError(ex); }
        DwmFlush(); // yerine konan pencereler çizilsin, sonra katman kalksın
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
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
