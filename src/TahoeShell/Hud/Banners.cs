using System.Diagnostics;
using System.Numerics;
using Microsoft.Win32;
using TahoeShell.Core.Notifications;
using TahoeShell.Core.Phone;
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
/// Telefonda çalan arama, çaldığı sürece en üstte durur.
/// </summary>
internal sealed class BannerController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly NotificationService _service;
    private readonly BannerSuppressor _suppressor;
    private readonly Windows.System.DispatcherQueueTimer _poll;
    private readonly HashSet<uint> _seen = [];
    private readonly PhoneBanners _phone;
    private BannerWindow? _window;

    public BannerController(ShellHost host, MenuBarManager bars, NotificationService service, PhoneService phone, string dataDir)
    {
        _host = host;
        _bars = bars;
        _service = service;
        _phone = new PhoneBanners(host, phone, () => _window, Window);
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
        _window?.FillIcons(_service.Items);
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

    private void Show(NotificationItem n) => Window()?.Show(n, () => Open(n));

    /// <summary>Etkin monitörün balonları; tam ekranda null.</summary>
    private BannerWindow? Window()
    {
        var bar = _bars.Bars.FirstOrDefault(b => b.IsActive) ?? _bars.Bars.FirstOrDefault();
        if (bar is null || bar.IsFullscreenHidden) return null;
        if (_window is { } open && open.Monitor == bar.Monitor) return open;
        _window?.CloseAll();
        var w = new BannerWindow(_host, bar.Monitor, bar.Bounds.bottom);
        _window = w;
        w.Closed += () => { if (_window == w) _window = null; };
        return w;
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
        _phone.Dispose();
        _window?.Dispose();
        _suppressor.RestoreAll();
    }
}

/// <summary>
/// Telefonda çalan aramaları gösterir, telefonda kapatılan bildirimlerin balonlarını kaldırır.
/// </summary>
/// <param name="current">Açık pencere, yoksa null.</param>
/// <param name="window">Açık pencere ya da yenisi; şu an balon gösterilmiyorsa null.</param>
internal sealed class PhoneBanners : IDisposable
{
    /// <summary>Telefon, çalan aramanın bildirimini kapatıp hemen yeniden gösterebiliyor; kart o arada yanıp sönmesin.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private readonly ShellHost _host;
    private readonly PhoneService _phone;
    private readonly Func<BannerWindow?> _current, _window;
    private readonly Dictionary<string, PhoneCall> _calls = []; // gösterilen hâlleri
    private bool _disposed;

    public PhoneBanners(ShellHost host, PhoneService phone, Func<BannerWindow?> current, Func<BannerWindow?> window)
    {
        (_host, _phone, _current, _window) = (host, phone, current, window);
        phone.Changed += Update;
    }

    private void Update()
    {
        if (_disposed) return;
        _current()?.CloseMissing(_phone.Feed.Notifications.Select(n => n.Key));
        foreach (string key in _calls.Keys.Where(k => !Rings(k))) _host.After(Settle, () => End(key));
        foreach (var call in _phone.Feed.Calls)
        {
            // Telefon önce numarayı, sonra adı verebiliyor: değişen aramanın kartı yerinde yenilenir.
            if (_calls.GetValueOrDefault(call.Key) == call || _window() is not { } window) continue;
            _calls[call.Key] = call;
            window.Show(call, answer => _phone.HandleCall(call.Key, answer));
        }
    }

    private bool Rings(string key) => _phone.Feed.Calls.Any(c => c.Key == key);

    private void End(string key)
    {
        if (!_disposed && !Rings(key) && _calls.Remove(key)) _current()?.EndCall(key);
    }

    public void Dispose()
    {
        _disposed = true;
        _phone.Changed -= Update;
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
