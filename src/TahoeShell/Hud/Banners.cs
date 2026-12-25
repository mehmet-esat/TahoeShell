using System.Diagnostics;
using System.Numerics;
using Microsoft.Win32;
using TahoeShell.Core.Notifications;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using TahoeShell.Panels;
using TahoeShell.Services;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Hud;

/// <summary>
/// Bildirim balonları (macOS Tahoe): yeni bir Windows bildirimi gelince etkin monitörün sağ üstünde, menü çubuğunun
/// altında cam bir kart sağdan kayarak girer, 5 sn kalır (üzerindeyken bekler), sağa kayarak çıkar. Karta tıklama
/// uygulamayı açar; × yalnızca balonu kapatır (bildirim, bildirim merkezinde kalır). Yeni bildirimler 1,5 sn'de bir
/// yoklanır (paketsiz uygulamada bildirim olayı yok). Tam ekran (oyun) monitöründe balon gösterilmez.
/// </summary>
internal sealed class BannerController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly NotificationService _service;
    private readonly BannerSuppressor _suppressor;
    private readonly Windows.System.DispatcherQueueTimer _poll;
    private readonly HashSet<uint> _seen = [];
    private BannerWindow? _window;

    public BannerController(ShellHost host, MenuBarManager bars, NotificationService service, string dataDir)
    {
        _host = host;
        _bars = bars;
        _service = service;
        _suppressor = new BannerSuppressor(dataDir, host.LogError);
        _suppressor.SuppressAll();
        service.Changed += OnChanged;
        service.PhoneArrived += Show;
        _poll = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _poll.Interval = TimeSpan.FromMilliseconds(1500);
        _poll.Tick += (_, _) => service.Refresh();
        _poll.Start();
        service.Refresh();
        host.CommandReceived += code => { if (code == 13) ShowTest(); };
    }

    private bool _primed;

    private void OnChanged()
    {
        if (!_service.Loaded) return;
        var fresh = _service.Items.Where(i => i.PhoneKey is null && !_seen.Contains(i.Id)).ToList(); // telefonunkiler PhoneArrived ile gelir
        foreach (var i in fresh) _seen.Add(i.Id);
        if (!_primed) { _primed = true; return; } // açılışta var olanlar yeni sayılmaz
        foreach (var n in fresh)
            if (n.Aumid is { Length: > 0 } aumid) _suppressor.Suppress(aumid); // bu uygulamanın sonraki Windows balonları kapalı
        if (fresh.Count > 0) Show(fresh.OrderByDescending(n => n.Time).First());
    }

    private void ShowTest() => Show(new NotificationItem(0, "TahoeShell", null, "Deneme bildirimi",
        "Bildirim balonları artık Tahoe gibi sağ üstten geliyor.", DateTimeOffset.Now, null));

    private void Show(NotificationItem n)
    {
        var bar = _bars.Bars.FirstOrDefault(b => b.IsActive) ?? _bars.Bars.FirstOrDefault();
        if (bar is null || bar.IsFullscreenHidden) return;
        _window?.SlideOutAndClose();
        var w = new BannerWindow(_host, bar.Monitor, bar.Bounds.bottom, n, open: () => Open(n));
        _window = w;
        w.Closed += () => { if (_window == w) _window = null; };
    }

    private void Open(NotificationItem n)
    {
        if (n.Id != 0) _service.Remove(n); // telefon bildirimi burada açılamaz, bu yüzden silinmez de
        if (n.Aumid is { Length: > 0 } aumid)
        {
            try { Process.Start(new ProcessStartInfo(@"shell:AppsFolder\" + aumid) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) { _host.LogError(e); }
        }
    }

    public void Dispose()
    {
        _poll.Stop();
        _service.Changed -= OnChanged;
        _service.PhoneArrived -= Show;
        _window?.Dispose();
        _suppressor.RestoreAll();
    }
}

/// <summary>
/// Windows'un kendi bildirim balonlarını uygulama başına kapatır (Ayarlar'daki "Bildirim başlıklarını göster"
/// anahtarının kayıt defteri karşılığı: Notifications\Settings\&lt;AUMID&gt;\ShowBanner = 0). Bildirimler bildirim
/// merkezine düşmeye devam eder, balonu kabuk gösterir. Değiştirilen her anahtar işaret dosyasına yazılır; temiz
/// çıkışta ve kabuk çökerse bekçi süreci eski değerleri geri yükler.
/// </summary>
internal sealed class BannerSuppressor(string dataDir, Action<Exception> log)
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    private readonly BannerMarker _marker = new(dataDir);
    private readonly List<BannerChange> _changes = [];

    public void SuppressAll()
    {
        _changes.AddRange(_marker.Read()); // önceki çökmeden kalanlar (bekçi geri yüklemediyse)
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(Root);
            if (root is null) return;
            foreach (var name in root.GetSubKeyNames()) Suppress(name, save: false);
        }
        catch (Exception e) { log(e); }
        Save();
    }

    public void Suppress(string aumid) => Suppress(aumid, save: true);

    private void Suppress(string key, bool save)
    {
        if (_changes.Any(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Root + "\\" + key);
            int? original = k.GetValue("ShowBanner") is int v ? v : null;
            if (original == 0) return; // kullanıcı zaten kapatmış: dokunma
            k.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
            _changes.Add(new BannerChange(key, original));
            if (save) Save();
        }
        catch (Exception e) { log(e); }
    }

    private void Save()
    {
        try { if (_changes.Count > 0) _marker.Write(_changes); }
        catch (Exception e) { log(e); }
    }

    public void RestoreAll()
    {
        Restore(_changes, log);
        _changes.Clear();
        _marker.Clear();
    }

    /// <summary>Bekçi süreci de kullanır (kabuk çöktüyse).</summary>
    public static void RestoreFromMarker(string dataDir)
    {
        var marker = new BannerMarker(dataDir);
        var changes = marker.Read();
        if (changes.Count == 0) return;
        Restore(changes, _ => { });
        marker.Clear();
    }

    private static void Restore(IEnumerable<BannerChange> changes, Action<Exception> log)
    {
        foreach (var c in changes)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + c.Key, writable: true);
                if (k is null) continue;
                if (c.Original is { } v) k.SetValue("ShowBanner", v, RegistryValueKind.DWord);
                else k.DeleteValue("ShowBanner", throwOnMissingValue: false);
            }
            catch (Exception e) { log(e); }
        }
    }
}

internal sealed class BannerWindow : SurfaceWindow
{
    private const float Width = NotificationCenterWindow.Width, Margin = 30, EdgeGap = 12, TopGap = 8;
    private const int StayMs = 5000;

    private readonly NotificationCard _card;
    private readonly Windows.System.DispatcherQueueTimer _stay;
    private bool _hover, _closing, _disposed, _trackingLeave, _pressed;

    public event Action? Closed;

    public BannerWindow(ShellHost host, MonitorInfo monitor, int barBottomPx, NotificationItem n, Action open)
        : base(host, Place(monitor, barBottomPx), activatable: false)
    {
        _card = new NotificationCard(host, n, open: () => { open(); SlideOutAndClose(); }, dismiss: SlideOutAndClose);
        float s = Scale;
        _card.Layout(Width, s);
        _card.Visual.Offset = new Vector3(MathF.Round(Margin * s), MathF.Round(Margin * s), 0);
        Root.Children.InsertAtTop(_card.Visual);
        // Yükseklik karta göre.
        var b = Bounds;
        SetBounds(new RECT { left = b.left, top = b.top, right = b.right, bottom = b.top + (int)MathF.Ceiling((_card.HeightDip + 2 * Margin) * s) });

        // Giriş: sağdan kayarak (yaylı yavaşlama) ve solarak.
        var c = host.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
        var slide = c.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(0, (Width + Margin) * s);
        slide.InsertKeyFrame(1, 0, ease);
        slide.Duration = TimeSpan.FromMilliseconds(420);
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = TimeSpan.FromMilliseconds(200);
        Root.StartAnimation("Offset.X", slide);
        Root.StartAnimation("Opacity", fade);
        Show();

        _stay = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _stay.Interval = TimeSpan.FromMilliseconds(StayMs);
        _stay.IsRepeating = false;
        _stay.Tick += (_, _) => { if (!_hover) SlideOutAndClose(); };
        _stay.Start();
    }

    private static RECT Place(MonitorInfo m, int barBottomPx)
    {
        float s = m.Scale;
        int w = (int)MathF.Ceiling((Width + 2 * Margin) * s);
        int right = m.Bounds.Right - (int)(EdgeGap * s) + (int)(Margin * s);
        int top = barBottomPx + (int)(TopGap * s) - (int)(Margin * s);
        return new RECT { left = right - w, top = top, right = right, bottom = top + (int)(120 * s) };
    }

    public void SlideOutAndClose()
    {
        if (_closing || _disposed) return;
        _closing = true;
        _stay.Stop();
        Closed?.Invoke();
        var c = Host.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0f), new Vector2(0.9f, 0.6f));
        var slide = c.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(1, (Width + Margin) * Scale, ease);
        slide.Duration = TimeSpan.FromMilliseconds(260);
        Root.StartAnimation("Offset.X", slide);
        Host.After(TimeSpan.FromMilliseconds(280), Dispose);
    }

    private Vector2 Local(LPARAM l) =>
        new Vector2((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF)) / Scale - new Vector2(Margin);

    private bool OnCard(Vector2 p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < _card.HeightDip;

    protected override unsafe nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        if (_closing || _disposed) { handled = false; return 0; }
        try
        {
            switch (msg)
            {
                case PInvoke.WM_NCHITTEST:
                {
                    // Kartın dışı (gölge payı) tıklamayı alttaki pencereye geçirir.
                    var pt = new System.Drawing.Point((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF));
                    var p = new Vector2(pt.X - Bounds.left, pt.Y - Bounds.top) / Scale - new Vector2(Margin);
                    return OnCard(p) ? 1 /*HTCLIENT*/ : -1 /*HTTRANSPARENT*/;
                }
                case PInvoke.WM_MOUSEMOVE:
                    if (!_trackingLeave)
                    {
                        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
                        PInvoke.TrackMouseEvent(ref tme);
                        _trackingLeave = true;
                    }
                    if (!_hover) { _hover = true; _card.OnHover(true); }
                    return 0;
                case PInvoke.WM_MOUSELEAVE:
                    _trackingLeave = false;
                    _hover = false;
                    _card.OnHover(false);
                    _stay.Stop();
                    _stay.Interval = TimeSpan.FromMilliseconds(2500); // macOS: fare ayrılınca kısa süre sonra gider
                    _stay.Start();
                    return 0;
                case PInvoke.WM_LBUTTONDOWN:
                    _pressed = true;
                    _card.OnPress(Local(l));
                    return 0;
                case PInvoke.WM_LBUTTONUP:
                    if (_pressed) { _pressed = false; var p = Local(l); _card.OnRelease(p, OnCard(p)); }
                    return 0;
            }
        }
        catch (Exception e) { Host.LogError(e); }
        handled = false;
        return 0;
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stay.Stop();
        _card.Dispose();
        base.Dispose();
    }
}
