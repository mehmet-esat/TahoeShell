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
    private int _height; // kenara dik ölçü (sol şeritte genişlik)
    private AppBarEdge _edge;
    private bool _bottom => _edge == AppBarEdge.Bottom;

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
    public RECT Reserve(Rect monitor, int heightPx, bool bottom) =>
        Reserve(monitor, heightPx, bottom ? AppBarEdge.Bottom : AppBarEdge.Top);

    /// <param name="sizePx">Kenara dik ölçü: üst/alt çubukta yükseklik, sol şeritte genişlik.</param>
    public RECT Reserve(Rect monitor, int sizePx, AppBarEdge edge)
    {
        int heightPx = sizePx;
        _edge = edge;
        _monitor = monitor;
        _height = heightPx;
        var data = NewData();
        if (!_registered)
        {
            data.uCallbackMessage = CallbackMessage;
            if (Send(PInvoke.ABM_NEW, ref data) == 0)
            {
                Hosting.FsTrace.Write($"{Name} ABM_NEW başarısız");
                // Kabuk hazır değil (Explorer yeniden başlıyor): yer ayırmadan çalış; TaskbarCreated
                // gelince çubuklar yeniden kurulup kaydolur.
                return new RECT { left = monitor.Left, top = monitor.Top, right = monitor.Right, bottom = monitor.Top + heightPx };
            }
            _registered = true;
        }

        data.rc = Query();
        data.uEdge = EdgeCode;
        nuint setResult;
        _inSetPos = true;
        try { setResult = Send(PInvoke.ABM_SETPOS, ref data); }
        finally { _inSetPos = false; }
        _placed = data.rc;
        Hosting.FsTrace.Write($"{Name} ayır {data.rc.left},{data.rc.top},{data.rc.right},{data.rc.bottom} [yanıt {setResult}]");
        return data.rc;
    }

    private RECT _placed;

    /// <summary>
    /// ABM_SETPOS sürerken Explorer gönderene de hemen ABN_POSCHANGED yolluyor; yer henüz kaydedilmediği için yeni yer
    /// "değişmiş" görünüp iç içe yeniden ayırma başlıyordu (2026-12-16: sahne şeridi tam ekrandan çıkınca 15 tur,
    /// görev çubuğu her turda yanıp söndü).
    /// </summary>
    private bool _inSetPos;

    /// <summary>
    /// SHAppBarMessage doğrudan Explorer'a: ilk bulduğu Shell_TrayWnd'ye gönderiyor, o da çoğu zaman bizim tepsi
    /// penceremiz (<see cref="Services.TrayService.StepAside"/>).
    /// </summary>
    private static nuint Send(uint message, ref APPBARDATA data)
    {
        Services.TrayService.StepAside();
        try { return PInvoke.SHAppBarMessage(message, ref data); }
        finally { Services.TrayService.StepBack(); }
    }


    /// <summary>Kabuğun bu çubuğa önerdiği yer (ABM_QUERYPOS); yükseklik korunur.</summary>
    private RECT Query()
    {
        var data = NewData();
        data.uEdge = EdgeCode;
        data.rc = _edge switch
        {
            AppBarEdge.Bottom => new RECT { left = _monitor.Left, top = _monitor.Bottom - _height, right = _monitor.Right, bottom = _monitor.Bottom },
            AppBarEdge.Left => new RECT { left = _monitor.Left, top = _monitor.Top, right = _monitor.Left + _height, bottom = _monitor.Bottom },
            _ => new RECT { left = _monitor.Left, top = _monitor.Top, right = _monitor.Right, bottom = _monitor.Top + _height },
        };
        Send(PInvoke.ABM_QUERYPOS, ref data);
        // Kabuk kenarı başka bir AppBar yüzünden kaydırabilir; ölçüyü koru.
        switch (_edge)
        {
            case AppBarEdge.Bottom: data.rc.top = data.rc.bottom - _height; break;
            case AppBarEdge.Left: data.rc.right = data.rc.left + _height; break;
            default: data.rc.bottom = data.rc.top + _height; break;
        }
        return data.rc;
    }

    /// <summary>Ayrılan yeri bırakır (tam ekran, kapanış).</summary>
    public void Release()
    {
        if (!_registered) return;
        var data = NewData();
        Send(PInvoke.ABM_REMOVE, ref data);
        _registered = false;
        _repair.Reset();
        Hosting.FsTrace.Write($"{Name} bırak");
    }

    public bool IsRegistered => _registered;

    private string Name => $"{_edge switch { AppBarEdge.Bottom => "dock", AppBarEdge.Left => "şerit", _ => "çubuk" }}@{_monitor.Left},{_monitor.Top}";

    private uint EdgeCode => _edge switch { AppBarEdge.Bottom => PInvoke.ABE_BOTTOM, AppBarEdge.Left => 0u /*ABE_LEFT*/, _ => PInvoke.ABE_TOP };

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
        switch (_repair.Observe(AppBarRules.IsApplied(monitor, work, _height, _edge), Environment.TickCount64))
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
                Send(PInvoke.ABM_REMOVE, ref data); // Release() sayacı sıfırlardı
                _registered = false;
                PositionChanged?.Invoke(Reserve(_monitor, _height, _edge));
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
            case PInvoke.ABN_POSCHANGED when _registered && _inSetPos:
                Hosting.FsTrace.Write($"{Name} ABN_POSCHANGED (kendi isteği sürerken, atlandı)");
                break;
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
                PositionChanged?.Invoke(Reserve(_monitor, _height, _edge));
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
