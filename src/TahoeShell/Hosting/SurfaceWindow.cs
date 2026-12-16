using System.Numerics;
using TahoeShell.Interop;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Hosting;

/// <summary>
/// Tüm kabuk yüzeylerinin tabanı: odak çalmayan, Alt+Tab'da görünmeyen, en üstte duran,
/// içeriği Composition görsel ağacı olan Win32 penceresi.
/// </summary>
internal abstract unsafe class SurfaceWindow : IWindowTarget, IDisposable
{
    private readonly DesktopWindowTarget _target;

    protected ShellHost Host { get; }
    public HWND Handle { get; }
    public ContainerVisual Root { get; }

    /// <summary>DPI ölçeği (1 = %100), <see cref="Zoom"/> ile çarpılmış.</summary>
    public float Scale { get; private set; }

    /// <summary>Bu pencerenin içeriğini DPI'dan bağımsız büyütür (ör. denetim merkezi ×1,2). Sabit dönmeli.</summary>
    protected virtual float Zoom => 1f;

    private readonly bool _activatable, _topmost;

    /// <param name="activatable">
    /// true: pencere odak alabilir (klavyeyle gezilen açılır menüler). Varsayılan: odak çalmaz.
    /// </param>
    /// <param name="topmost">false: sıradan pencerelerin arasında durur (Sahne Yöneticisi şeridi masaüstünün üstünde).</param>
    protected SurfaceWindow(ShellHost host, RECT boundsPx, bool activatable = false, bool topmost = true)
    {
        Host = host;
        _activatable = activatable;
        _topmost = topmost;
        var ex = WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
        if (topmost) ex |= WINDOW_EX_STYLE.WS_EX_TOPMOST;
        if (!activatable) ex |= WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        Bounds = boundsPx;
        Handle = WindowRouter.Create("TahoeShell.Surface", ex,
            WINDOW_STYLE.WS_POPUP,
            boundsPx.left, boundsPx.top, boundsPx.right - boundsPx.left, boundsPx.bottom - boundsPx.top);
        WindowRouter.Register(Handle, this);

        int on = 1;
        PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_HOSTBACKDROPBRUSH, &on, sizeof(int));

        Scale = PInvoke.GetDpiForWindow(Handle) / 96f * Zoom;
        _target = ComInterop.CreateDesktopWindowTarget(host.Compositor, (nint)Handle.Value, isTopmost: true);
        Root = host.Compositor.CreateContainerVisual();
        Root.RelativeSizeAdjustment = Vector2.One;
        _target.Root = Root;
    }

    public void Show() => PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

    public void Hide() => PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_HIDE);

    public void SetBounds(RECT px)
    {
        Bounds = px;
        PInvoke.SetWindowPos(Handle, HWND.HWND_TOPMOST, px.left, px.top, px.right - px.left, px.bottom - px.top,
            _topmost ? SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE : SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
    }

    /// <summary>Pencerenin ekran koordinatlarında son ayarlanan sınırları (piksel).</summary>
    public RECT Bounds { get; private set; }

    nint IWindowTarget.WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        switch (msg)
        {
            case PInvoke.WM_MOUSEACTIVATE when !_activatable:
                handled = true;
                return (nint)PInvoke.MA_NOACTIVATE;

            case PInvoke.WM_DPICHANGED:
                handled = true;
                Scale = (ushort)(w.Value & 0xFFFF) / 96f * Zoom;
                SetBounds(*(RECT*)l.Value);
                OnDpiChanged(Scale);
                return 0;
        }
        return WndProc(msg, w, l, out handled);
    }

    /// <summary>Alt sınıfın mesaj işleyicisi; işlemezse <paramref name="handled"/> false kalır.</summary>
    protected virtual nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = false;
        return 0;
    }

    protected virtual void OnDpiChanged(float scale) { }

    public virtual void Dispose()
    {
        WindowRouter.Unregister(Handle);
        _target.Dispose();
        PInvoke.DestroyWindow(Handle);
    }
}
