using TahoeShell.Core.MenuBar;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace TahoeShell.MenuBar;

/// <summary>
/// Bir pencereyi monitörün üst kenarında yer ayıran AppBar olarak kaydeder
/// (büyütülen pencereler altından başlar). Bildirimler pencereye <c>callbackMessage</c> ile gelir;
/// pencere bunları <see cref="HandleCallback"/>'e iletir.
/// </summary>
internal sealed unsafe class AppBar : IDisposable
{
    private readonly HWND _window;
    private bool _registered;
    private Rect _monitor;
    private int _height;
    private bool _bottom;

    public uint CallbackMessage { get; }

    /// <summary>Kabuk tam ekran uygulama açıldı/kapandı dedi (monitöre özgü değildir; doğrulanmalı).</summary>
    public event Action<bool>? FullscreenChanged;

    /// <summary>Yer yeniden ayrıldı; pencere bu dikdörtgene taşınmalı.</summary>
    public event Action<RECT>? PositionChanged;

    public AppBar(HWND window, uint callbackMessage)
    {
        _window = window;
        CallbackMessage = callbackMessage;
    }

    /// <summary>Monitörün üstünde <paramref name="heightPx"/> yükseklik ayırır; ayrılan dikdörtgeni döner.</summary>
    public RECT Reserve(Rect monitor, int heightPx) => Reserve(monitor, heightPx, bottom: false);

    /// <param name="bottom">true: alt kenar (dock).</param>
    public RECT Reserve(Rect monitor, int heightPx, bool bottom)
    {
        _bottom = bottom;
        _monitor = monitor;
        _height = heightPx;
        var data = NewData();
        if (!_registered)
        {
            data.uCallbackMessage = CallbackMessage;
            if (PInvoke.SHAppBarMessage(PInvoke.ABM_NEW, ref data) == 0)
            {
                Hosting.FsTrace.Write($"{Name} ABM_NEW başarısız");
                // Kabuk hazır değil (Explorer yeniden başlıyor): yer ayırmadan çalış; TaskbarCreated
                // gelince çubuklar yeniden kurulup kaydolur.
                return new RECT { left = monitor.Left, top = monitor.Top, right = monitor.Right, bottom = monitor.Top + heightPx };
            }
            _registered = true;
        }

        data.rc = Query();
        data.uEdge = bottom ? PInvoke.ABE_BOTTOM : PInvoke.ABE_TOP;
        PInvoke.SHAppBarMessage(PInvoke.ABM_SETPOS, ref data);
        _placed = data.rc;
        Hosting.FsTrace.Write($"{Name} ayır {data.rc.left},{data.rc.top},{data.rc.right},{data.rc.bottom}" +
            (_nudge != 0 ? $" ({_nudge} px kaydırılmış)" : ""));
        return Shift(data.rc, -_nudge); // pencere kaydırılmamış yere
    }

    private RECT _placed;

    /// <summary>Onarımda istenen yerin ekrana doğru kaydırılması (px, <see cref="AppBarRules.Nudge"/>).</summary>
    private int _nudge;

    private RECT Shift(RECT r, int px)
    {
        var n = AppBarRules.Nudge(new Rect(r.left, r.top, r.right, r.bottom), _bottom, px);
        return new RECT { left = n.Left, top = n.Top, right = n.Right, bottom = n.Bottom };
    }

    /// <summary>Kabuğun bu çubuğa önerdiği yer (ABM_QUERYPOS); yükseklik korunur.</summary>
    private RECT Query()
    {
        var data = NewData();
        data.uEdge = _bottom ? PInvoke.ABE_BOTTOM : PInvoke.ABE_TOP;
        data.rc = _bottom
            ? new RECT { left = _monitor.Left, top = _monitor.Bottom - _height, right = _monitor.Right, bottom = _monitor.Bottom }
            : new RECT { left = _monitor.Left, top = _monitor.Top, right = _monitor.Right, bottom = _monitor.Top + _height };
        PInvoke.SHAppBarMessage(PInvoke.ABM_QUERYPOS, ref data);
        // Kabuk kenarı başka bir AppBar yüzünden kaydırabilir; yüksekliği koru.
        if (_bottom) data.rc.top = data.rc.bottom - _height;
        else data.rc.bottom = data.rc.top + _height;
        return Shift(data.rc, _nudge);
    }

    /// <summary>Ayrılan yeri bırakır (tam ekran, kapanış).</summary>
    public void Release()
    {
        if (!_registered) return;
        var data = NewData();
        PInvoke.SHAppBarMessage(PInvoke.ABM_REMOVE, ref data);
        _registered = false;
        _repair.Reset();
        _nudge = 0;
        Hosting.FsTrace.Write($"{Name} bırak");
    }

    public bool IsRegistered => _registered;

    private string Name => $"{(_bottom ? "dock" : "çubuk")}@{_monitor.Left},{_monitor.Top}";

    private readonly ReservationRepair _repair = new();

    /// <summary>
    /// Sürekli denetim (saniyede bir): ayrılan yer çalışma alanına yansımıyorsa kaydı silip yeniden yapar, seyrekleşerek
    /// en çok üç kez (<see cref="ReservationRepair"/>). Explorer kimi zaman ayrılan yeri kabul edip uygulamıyor:
    /// ekran kopup gelirken yapılan kayıtlar (2026-12-16: 4K monitör bir an kopunca üç çubuk da yansımadı, pencereler
    /// menü çubuğunun altına uzandı; dakikalar sonra tam ekrana girip çıkınca yapılan yeni kayıt hemen yansıdı),
    /// açılışta dock'un yeri, gerçek oyunda tam ekran kipindeyken yapılan kayıtlar. Son durumda yeniden kayıt da işe
    /// yaramıyor (2026-11-19/20 denemeleri: yinelenen ABM_SETPOS, ABM_ACTIVATE/ABM_WINDOWPOSCHANGED, görev çubuğunu bir
    /// an göstermek, SPI_SETWORKAREA, sahte tam ekran pencere); bu yüzden denemeler sınırlı, yoksa ABN_POSCHANGED
    /// fırtınası ve görev çubuğu yanıp sönmesi başlıyordu.
    /// </summary>
    public void EnsureApplied()
    {
        if (!_registered || !TryWorkArea(_window, out var monitor, out var work)) return;
        switch (_repair.Observe(AppBarRules.IsApplied(monitor, work, _height, _bottom), Environment.TickCount64))
        {
            case RepairStep.FirstMiss:
                Hosting.FsTrace.Write($"{Name} yansımadı (iş {work.Left},{work.Top},{work.Right},{work.Bottom})");
                break;
            case RepairStep.Recovered:
                Hosting.FsTrace.Write($"{Name} yansıdı");
                break;
            case RepairStep.Repair:
                Hosting.FsTrace.Write($"{Name} yeniden kaydoluyor");
                var data = NewData();
                PInvoke.SHAppBarMessage(PInvoke.ABM_REMOVE, ref data); // Release() sayacı sıfırlardı
                _registered = false;
                // Aynı yer yeniden istenince takılı durumda kaydedilmiyordu (2026-12-16: dock'un 1368..1440 isteği
                // defalarca yansımadı; aynı anda başka bir yer ve başka bir sürecin aynı isteği kaydedildi). Her
                // denemede 1 px farklı yer: pencereler dock'tan en çok 3 px yukarıda biter.
                _nudge = Math.Min(_nudge + 1, 3);
                PositionChanged?.Invoke(Reserve(_monitor, _height, _bottom));
                break;
        }
    }

    private static bool TryWorkArea(HWND window, out Rect monitor, out Rect work)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        bool ok = PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), ref mi);
        RECT m = mi.rcMonitor, w = mi.rcWork;
        monitor = new Rect(m.left, m.top, m.right, m.bottom);
        work = new Rect(w.left, w.top, w.right, w.bottom);
        return ok;
    }

    public void HandleCallback(WPARAM w, LPARAM l)
    {
        switch ((uint)w.Value)
        {
            case PInvoke.ABN_POSCHANGED when _registered:
                // Her ABM_SETPOS kabuğun tüm çubuklara (gönderen dahil) yeniden ABN_POSCHANGED göndermesine ve kendi
                // görev çubuğunu bir an göstermesine yol açıyor: yer değişmediyse yeniden ayırmak menü çubukları ve dock
                // arasında 15-40 turluk bir döngü başlatıyordu (tam ekrana girip çıkarken; tanı günlüğünde görüldü
                // 2026-11-19). Yalnızca önerilen yer gerçekten değiştiyse yeniden ayır.
                var proposed = Query();
                bool same = proposed.left == _placed.left && proposed.top == _placed.top &&
                            proposed.right == _placed.right && proposed.bottom == _placed.bottom;
                Hosting.FsTrace.Write($"{Name} ABN_POSCHANGED{(same ? " (yer aynı, atlandı)" : "")}");
                if (same) break;
                PositionChanged?.Invoke(Reserve(_monitor, _height, _bottom));
                break;
            case PInvoke.ABN_FULLSCREENAPP:
                Hosting.FsTrace.Write($"{Name} ABN_FULLSCREENAPP {l.Value}");
                FullscreenChanged?.Invoke(l.Value != 0);
                break;
        }
    }

    private APPBARDATA NewData() => new() { cbSize = (uint)sizeof(APPBARDATA), hWnd = _window };

    public void Dispose() => Release();
}
