using TahoeShell.Core.MenuBar;
using Windows.Win32;
using Windows.Win32.Foundation;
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
                // Kabuk hazır değil (Explorer yeniden başlıyor): yer ayırmadan çalış; TaskbarCreated
                // gelince çubuklar yeniden kurulup kaydolur.
                return new RECT { left = monitor.Left, top = monitor.Top, right = monitor.Right, bottom = monitor.Top + heightPx };
            }
            _registered = true;
        }

        data.uEdge = bottom ? PInvoke.ABE_BOTTOM : PInvoke.ABE_TOP;
        data.rc = bottom
            ? new RECT { left = monitor.Left, top = monitor.Bottom - heightPx, right = monitor.Right, bottom = monitor.Bottom }
            : new RECT { left = monitor.Left, top = monitor.Top, right = monitor.Right, bottom = monitor.Top + heightPx };
        PInvoke.SHAppBarMessage(PInvoke.ABM_QUERYPOS, ref data);
        // Kabuk kenarı başka bir AppBar yüzünden kaydırabilir; yüksekliği koru.
        if (bottom) data.rc.top = data.rc.bottom - heightPx;
        else data.rc.bottom = data.rc.top + heightPx;
        PInvoke.SHAppBarMessage(PInvoke.ABM_SETPOS, ref data);
        return data.rc;
    }

    /// <summary>Ayrılan yeri bırakır (tam ekran, kapanış).</summary>
    public void Release()
    {
        if (!_registered) return;
        var data = NewData();
        PInvoke.SHAppBarMessage(PInvoke.ABM_REMOVE, ref data);
        _registered = false;
    }

    public bool IsRegistered => _registered;

    public void HandleCallback(WPARAM w, LPARAM l)
    {
        switch ((uint)w.Value)
        {
            case PInvoke.ABN_POSCHANGED when _registered:
                PositionChanged?.Invoke(Reserve(_monitor, _height, _bottom));
                break;
            case PInvoke.ABN_FULLSCREENAPP:
                FullscreenChanged?.Invoke(l.Value != 0);
                break;
        }
    }

    private APPBARDATA NewData() => new() { cbSize = (uint)sizeof(APPBARDATA), hWnd = _window };

    public void Dispose() => Release();
}
