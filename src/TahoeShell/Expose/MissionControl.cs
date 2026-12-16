using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Expose;
using TahoeShell.Core.Theming;
using TahoeShell.Dock;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Interop;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using TahoeShell.Text;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;

namespace TahoeShell.Expose;

/// <summary>
/// Mission Control: Ctrl+Alt+↑ (ya da <c>TahoeShell.exe --mission</c>) fare hangi monitördeyse oradaki açık
/// pencereleri bulanık, karartılmış masaüstünün üstünde ızgaraya dizer. Pencereler canlı DWM küçük resimleridir;
/// açılışta eski yerlerinden ızgaraya, kapanışta geri kayar (ease-out, 260/200 ms). Üzerine gelinen pencere mavi
/// çerçeve ve başlık hapı alır; tıklanan öne gelir. Esc ya da boş yere tıklama kapatır.
/// </summary>
internal sealed class MissionControlController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly DockController _dock;
    private MissionControlWindow? _window;

    public MissionControlController(ShellHost host, MenuBarManager bars, DockController dock)
    {
        _host = host;
        _bars = bars;
        _dock = dock;
        host.RegisterHotKey(HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT, 0x26 /*VK_UP*/, Toggle);
        host.CommandReceived += code => { if (code == 7) Toggle(); };
    }

    public void Toggle()
    {
        if (_window is { IsClosed: false }) { _window.BeginClose(null); return; }
        Menus.MenuWindow.CloseAll();
        Panels.PanelWindow.CloseAll(restoreFocus: false);
        var monitor = MonitorUnderCursor();
        if (monitor is null) return;
        var wins = new List<nint>();
        foreach (var g in _dock.Tracker.Groups)
            foreach (var h in g.Windows)
                if (!WindowTracker.IsIconic(h) && !Stage.StageManagerController.IsHidden(h) && MonitorFromWindow(h, 2) == monitor.Handle) wins.Add(h);
        _window = new MissionControlWindow(_host, monitor, wins, _bars.Foreground.Foreground);
    }

    private unsafe MonitorInfo? MonitorUnderCursor()
    {
        POINT pt;
        GetCursorPos(&pt);
        nint h = MonitorFromPoint(pt, 2);
        return _bars.Monitors.Monitors.FirstOrDefault(m => m.Handle == h) ?? _bars.Monitors.Monitors.FirstOrDefault(m => m.IsPrimary);
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern unsafe bool GetCursorPos(POINT* p);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint h, uint flags);

    public void Dispose() => _window?.Dispose();
}

internal sealed unsafe class MissionControlWindow : SurfaceWindow
{
    private const float Gap = 36, TopPad = 70, SidePad = 60, BottomPad = 110;
    private const int OpenMs = 260, CloseMs = 200;

    private sealed class Thumb
    {
        public nint Source, Handle;
        public Box From, To, Current; // monitörün sol üstüne göre piksel
        public string Title = "";
    }

    private readonly MonitorInfo _monitor;
    private readonly HWND _previous;
    private readonly List<Thumb> _thumbs = [];
    private readonly Windows.UI.Composition.Desktop.DesktopWindowTarget _backTarget;
    private readonly SpriteVisual _blur, _dim;
    private readonly ShapeVisual _ring;
    private readonly CompositionRoundedRectangleGeometry _ringGeo;
    private readonly GlassSurface _label;
    private readonly TextVisual _labelText;
    private readonly Windows.System.DispatcherQueueTimer _timer;
    private long _animStart;
    private bool _closingAnim, _closed;
    private nint _activateOnClose;
    private int _hover = -1;

    public bool IsClosed => _closed;

    public MissionControlWindow(ShellHost host, MonitorInfo monitor, List<nint> windows, HWND previous)
        : base(host, new RECT { left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Right, bottom = monitor.Bounds.Bottom }, activatable: true)
    {
        _monitor = monitor;
        _previous = previous;
        var c = host.Compositor;

        // Arka plan, DWM küçük resimlerinin altında kalsın diye ayrı (en üstte olmayan) hedefte.
        _backTarget = ComInterop.CreateDesktopWindowTarget(c, (nint)Handle.Value, isTopmost: false);
        var back = c.CreateContainerVisual();
        back.RelativeSizeAdjustment = Vector2.One;
        _backTarget.Root = back;
        _blur = c.CreateSpriteVisual();
        _blur.RelativeSizeAdjustment = Vector2.One;
        _blur.Brush = host.TransparencyEnabled ? c.CreateHostBackdropBrush() : c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 30, 30, 34));
        back.Children.InsertAtTop(_blur);
        _dim = c.CreateSpriteVisual();
        _dim.RelativeSizeAdjustment = Vector2.One;
        _dim.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(90, 0, 0, 0));
        back.Children.InsertAtTop(_dim);

        // Üzerine gelinen pencere: mavi çerçeve + başlık hapı (küçük resimlerin üstünde).
        _ringGeo = c.CreateRoundedRectangleGeometry();
        var ringShape = c.CreateSpriteShape(_ringGeo);
        ringShape.StrokeBrush = c.CreateColorBrush(Themes.Light.Accent.ToColor());
        ringShape.StrokeThickness = 3 * Scale;
        _ring = c.CreateShapeVisual();
        _ring.Shapes.Add(ringShape);
        _ring.IsVisible = false;
        Root.Children.InsertAtTop(_ring);
        _label = new GlassSurface(host, new GlassShape.Pill());
        _labelText = new TextVisual(host, "", 13, FontWeight.Regular, Themes.For(host.Theme).Text) { Scale = Scale, MaxWidthDip = 420 };
        _label.Content.Children.InsertAtTop(_labelText.Visual);
        _label.Visual.IsVisible = false;
        Root.Children.InsertAtTop(_label.Visual);

        foreach (var w in windows)
        {
            if (!TryFrame(w, out var frame)) continue;
            if (DwmRegisterThumbnail(Handle, w, out nint th) != 0) continue;
            _thumbs.Add(new Thumb { Source = w, Handle = th, From = frame, Current = frame, Title = WindowTracker.Title(w) });
        }
        float s = Scale;
        var area = new Box(SidePad * s, TopPad * s, monitor.Bounds.Width - 2 * SidePad * s, monitor.Bounds.Height - (TopPad + BottomPad) * s);
        var targets = ExposeLayout.Arrange(_thumbs.Select(t => t.From).ToList(), area, Gap * s);
        for (int i = 0; i < _thumbs.Count; i++) _thumbs[i].To = targets[i];

        foreach (var t in _thumbs) Apply(t);
        _timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(8);
        _timer.Tick += (_, _) => Tick();
        _animStart = Environment.TickCount64;
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOW);
        Foreground.TryActivate(Handle);
        _timer.Start();
    }

    private bool TryFrame(nint h, out Box box)
    {
        RECT r;
        box = default;
        if (DwmGetWindowAttribute(h, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, &r, (uint)sizeof(RECT)) != 0) return false;
        if (r.right - r.left < 40 || r.bottom - r.top < 40) return false;
        box = new Box(r.left - _monitor.Bounds.Left, r.top - _monitor.Bounds.Top, r.right - r.left, r.bottom - r.top);
        return true;
    }

    private void Tick()
    {
        if (_closed) return;
        float dur = _closingAnim ? CloseMs : OpenMs;
        float t = Math.Min(1, (Environment.TickCount64 - _animStart) / dur);
        foreach (var th in _thumbs)
        {
            th.Current = _closingAnim ? ExposeLayout.Lerp(th.To, th.From, t) : ExposeLayout.Lerp(th.From, th.To, t);
            Apply(th);
        }
        // Arka plan da solarak gelir/gider.
        _dim.Opacity = _closingAnim ? 1 - t : t;
        _blur.Opacity = _closingAnim ? 1 - t : Math.Min(1, t * 1.5f);
        if (t >= 1)
        {
            _timer.Stop();
            if (_closingAnim) FinishClose();
        }
    }

    private void Apply(Thumb t)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8, // hedef dikdörtgen, opaklık, görünür
            rcDestination = new RECT { left = (int)t.Current.X, top = (int)t.Current.Y, right = (int)(t.Current.X + t.Current.W), bottom = (int)(t.Current.Y + t.Current.H) },
            opacity = 255,
            fVisible = 1,
        };
        DwmUpdateThumbnailProperties(t.Handle, &p);
    }

    private int HitTest(int x, int y)
    {
        for (int i = _thumbs.Count - 1; i >= 0; i--)
        {
            var b = _thumbs[i].To;
            if (x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) return i;
        }
        return -1;
    }

    private void SetHover(int i)
    {
        if (i == _hover || _closingAnim) return;
        _hover = i;
        _ring.IsVisible = i >= 0;
        _label.Visual.IsVisible = i >= 0 && _thumbs[i].Title.Length > 0;
        if (i < 0) return;
        float s = Scale;
        var b = _thumbs[i].To;
        float pad = 4 * s;
        _ring.Offset = new Vector3(b.X - pad, b.Y - pad, 0);
        _ring.Size = new Vector2(b.W + 2 * pad, b.H + 2 * pad);
        _ringGeo.Offset = new Vector2(1.5f * s);
        _ringGeo.Size = _ring.Size - new Vector2(3 * s);
        _ringGeo.CornerRadius = new Vector2(10 * s);
        _labelText.Text = _thumbs[i].Title;
        var size = new Vector2(_labelText.SizeDip.X + 24, 28);
        _label.Scale = s;
        _label.SizeDip = size;
        _labelText.Visual.Offset = new Vector3(MathF.Round(12 * s), MathF.Round((28 - _labelText.SizeDip.Y) / 2 * s), 0);
        float lx = Math.Clamp(b.X + b.W / 2 - size.X * s / 2, 8 * s, _monitor.Bounds.Width - size.X * s - 8 * s);
        _label.Visual.Offset = new Vector3(MathF.Round(lx), MathF.Round(b.Y + b.H + 10 * s), 0);
    }

    /// <summary>Kapanış animasyonunu başlatır; <paramref name="activate"/> verilirse sonunda öne getirilir.</summary>
    public void BeginClose(nint? activate)
    {
        if (_closingAnim || _closed) return;
        _closingAnim = true;
        _activateOnClose = activate ?? 0;
        _ring.IsVisible = false;
        _label.Visual.IsVisible = false;
        _animStart = Environment.TickCount64;
        _timer.Start();
    }

    private void FinishClose()
    {
        if (_activateOnClose != 0)
        {
            if (WindowTracker.IsIconic(_activateOnClose)) PInvoke.ShowWindow((HWND)_activateOnClose, SHOW_WINDOW_CMD.SW_RESTORE);
            Foreground.TryActivate((HWND)_activateOnClose);
        }
        else if (!_previous.IsNull) PInvoke.SetForegroundWindow(_previous);
        Dispose();
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        if (_closed) { handled = false; return 0; }
        try
        {
            int x = (short)(l.Value & 0xFFFF), y = (short)((l.Value >> 16) & 0xFFFF);
            switch (msg)
            {
                case PInvoke.WM_ACTIVATE when (w.Value & 0xFFFF) == 0:
                    if (!_closingAnim) BeginClose(null);
                    return 0;
                case PInvoke.WM_MOUSEMOVE:
                    SetHover(HitTest(x, y));
                    return 0;
                case PInvoke.WM_LBUTTONUP:
                {
                    int i = HitTest(x, y);
                    BeginClose(i >= 0 ? _thumbs[i].Source : null);
                    return 0;
                }
                case PInvoke.WM_KEYDOWN when (VIRTUAL_KEY)(ushort)w.Value == VIRTUAL_KEY.VK_ESCAPE:
                    BeginClose(null);
                    return 0;
                case PInvoke.WM_KEYDOWN when (VIRTUAL_KEY)(ushort)w.Value == VIRTUAL_KEY.VK_RETURN && _hover >= 0:
                    BeginClose(_thumbs[_hover].Source);
                    return 0;
            }
        }
        catch (Exception e)
        {
            Host.LogError(e);
            Dispose();
            return 0;
        }
        handled = false;
        return 0;
    }

    public override void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
        foreach (var t in _thumbs) DwmUnregisterThumbnail(t.Handle);
        _thumbs.Clear();
        _labelText.Dispose();
        _label.Dispose();
        _backTarget.Dispose();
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
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, uint attr, void* value, uint size);
}
