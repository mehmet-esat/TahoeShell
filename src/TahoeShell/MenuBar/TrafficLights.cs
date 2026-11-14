using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.MenuBar;
using TahoeShell.Hosting;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace TahoeShell.MenuBar;

/// <summary>
/// Öndeki pencerenin küçült/büyüt/kapat düğmelerinin üstüne macOS'taki kırmızı-sarı-yeşil daireleri koyar (kullanıcı
/// seçimi, 2026-11-14: Windows düğmelerinin yerinde, sağda). Pencere taşınırken/boyutlanırken gizlenir, durunca yeniden
/// yerleşir. Tam ekranda, simge durumunda ve düğme alanı bilinmeyen pencerelerde gösterilmez.
/// </summary>
internal sealed unsafe partial class TrafficLightController : IDisposable
{
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private static TrafficLightController? _instance;

    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly Windows.System.DispatcherQueueTimer _settle;
    private HWINEVENTHOOK _hook, _minHook;
    private HWND _sampledTarget;
    private Rect? _sampledArea;
    private long _animatingUntil;

    /// <summary>Küçültme/geri açılma animasyonu (~250 ms) bitmeden renk okunursa duvar kağıdı okunuyordu.</summary>
    private const int RestoreAnimMs = 400;
    private uint _hookPid;

    /// <summary>
    /// Konum kancası yalnızca öndeki pencerenin sürecinde: sistem geneli kanca imleç dahil her hareketle uyanır
    /// (oyunda gereksiz yük).
    /// </summary>
    private void HookProcess(HWND h)
    {
        uint pid = 0;
        if (!h.IsNull) PInvoke.GetWindowThreadProcessId(h, &pid);
        if (pid == _hookPid) return;
        if (!_hook.IsNull) { PInvoke.UnhookWinEvent(_hook); _hook = default; }
        _hookPid = pid;
        if (pid != 0)
            _hook = PInvoke.SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, HMODULE.Null, &OnLocation, pid, 0,
                PInvoke.WINEVENT_OUTOFCONTEXT);
    }
    private TrafficLightWindow? _window;
    private HWND _target;

    public TrafficLightController(ShellHost host, MenuBarManager bars)
    {
        _host = host;
        _bars = bars;
        _instance = this;
        _settle = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(120);
        _settle.IsRepeating = false;
        _settle.Tick += (_, _) => Guard(Refresh);
        _minHook = PInvoke.SetWinEventHook(0x0016 /*MINIMIZESTART*/, 0x0017 /*MINIMIZEEND*/, HMODULE.Null, &OnMinimize, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        bars.Foreground.Changed += OnForeground;
        bars.BarsRebuilt += OnForeground;
        Guard(Refresh);
    }

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { _host.LogError(e); }
    }

    private void OnForeground() => Guard(Refresh);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnLocation(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        var self = _instance;
        if (self is null || idObject != 0 || hwnd != self._target) return;
        // Taşınırken pencereyi izle (gizlemek "kayboluyor" diye hata gibi görünüyordu); renk durunca yeniden okunur.
        self.Guard(self.Follow);
        self._settle.Stop();
        self._settle.Start();
    }

    /// <summary>Yalnızca konum: sürükleme sırasında her hareket olayında (renk örneklemesi yok, ucuz).</summary>
    private void Follow()
    {
        if (_window is null || Environment.TickCount64 < _animatingUntil) return;
        var area = AreaFor(_target, out _);
        if (area is not { } a) { _window.Hide(); return; }
        if (area == _sampledArea && _target == _sampledTarget) return; // olay geldi ama pencere yerinde (Electron sık gönderiyor)
        _window.Move(new RECT { left = a.Left, top = a.Top, right = a.Right, bottom = a.Bottom });
        _window.Show();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnMinimize(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        var self = _instance;
        if (self is null || idObject != 0) return;
        if (evt == 0x0016 && hwnd != self._target) return; // başka pencere küçülüyor: bizi ilgilendirmez
        // Animasyon sürerken gizli kal; bitince yerleştir ve rengi oku.
        self._animatingUntil = Environment.TickCount64 + RestoreAnimMs;
        self._sampledArea = null; // animasyondan sonra rengi yeniden oku
        self._window?.Hide();
        self._settle.Stop();
        self._settle.Interval = TimeSpan.FromMilliseconds(RestoreAnimMs + 20);
        self._settle.Start();
    }

    private void Refresh()
    {
        _settle.Interval = TimeSpan.FromMilliseconds(150);
        if (Environment.TickCount64 < _animatingUntil)
        {
            _window?.Hide();
            _settle.Stop();
            _settle.Interval = TimeSpan.FromMilliseconds(_animatingUntil - Environment.TickCount64 + 20);
            _settle.Start();
            return;
        }
        HWND fg = _bars.Foreground.Foreground;
        _target = fg;
        HookProcess(fg);
        var area = AreaFor(fg, out uint style);
        if (area is not { } a) { _window?.Hide(); _sampledArea = null; return; }
        // Aynı pencere, aynı yer: rengi yeniden okuma (okumak için örtü bir kare gizleniyor = yanıp sönme).
        if (fg == _sampledTarget && area == _sampledArea && _window != null)
        {
            _window.Show();
            return;
        }
        _sampledTarget = fg;
        _sampledArea = area;
        // Örtü bu alanın üstündeyse önce gizle ve ekranın güncellenmesini bekle: yoksa kendi rengimizi okuruz.
        // (Ekran yakalamasından hariç tutmak işe yarıyordu ama o zaman ekran görüntülerinde de görünmüyordu.)
        if (_window is { } w && Overlaps(w.Bounds, a)) { w.Hide(); DwmFlush(); DwmFlush(); }
        uint bg = SampleBackground(a);
        var rect = new RECT { left = a.Left, top = a.Top, right = a.Right, bottom = a.Bottom };
        _window ??= new TrafficLightWindow(_host, rect, OnPressed);
        _window.Configure(rect, bg, canMinimize: (style & 0x20000) != 0, canMaximize: (style & 0x10000) != 0, active: true);
        _window.Show();
    }

    private Rect? AreaFor(HWND h, out uint style)
    {
        style = 0;
        if (h.IsNull || !PInvoke.IsWindowVisible(h) || PInvoke.IsIconic(h)) return null;
        nint mon = (nint)PInvoke.MonitorFromWindow(h, Windows.Win32.Graphics.Gdi.MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        var bar = _bars.Bars.FirstOrDefault(b => b.Monitor.Handle == mon);
        if (bar is null || bar.IsFullscreenHidden) return null;
        style = (uint)GetWindowLongPtrW((nint)h.Value, -16 /*GWL_STYLE*/);
        bool hasCaption = (style & 0xC00000) == 0xC00000;
        if (!PInvoke.GetWindowRect(h, out RECT w)) return null;
        RECT vis, btn = default;
        if (DwmGetWindowAttribute((nint)h.Value, 9 /*EXTENDED_FRAME_BOUNDS*/, &vis, sizeof(RECT)) != 0) vis = w;
        DwmGetWindowAttribute((nint)h.Value, 5 /*CAPTION_BUTTON_BOUNDS*/, &btn, sizeof(RECT));
        return TrafficLightRules.Area(new Rect(w.left, w.top, w.right, w.bottom), new Rect(vis.left, vis.top, vis.right, vis.bottom),
            new Rect(btn.left, btn.top, btn.right, btn.bottom), bar.Monitor.Scale, ExeName(h), hasCaption);
    }

    private HWND _exeFor;
    private string _exeName = "";

    private string ExeName(HWND h)
    {
        if (h == _exeFor) return _exeName;
        _exeFor = h;
        return _exeName = ReadExeName(h);
    }

    private static string ReadExeName(HWND h)
    {
        uint pid;
        PInvoke.GetWindowThreadProcessId(h, &pid);
        nint proc = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
        if (proc == 0) return "";
        try
        {
            char* buf = stackalloc char[1024];
            uint size = 1024;
            return QueryFullProcessImageNameW(proc, 0, buf, ref size) ? Path.GetFileName(new string(buf, 0, (int)size)) : "";
        }
        finally { CloseHandle(proc); }
    }

    /// <summary>
    /// Başlık çubuğunun rengi: Windows düğmelerinin kendi alanının köşelerinden (düğmenin boş zemini = başlık rengi).
    /// Örtü örneklemeden önce gizlenir. Köşelerden
    /// en çok tekrar eden renk alınır (biri simgeye denk gelirse).
    /// </summary>
    private static uint SampleBackground(Rect a)
    {
        nint screen = GetDC(0);
        nint mem = CreateCompatibleDC(screen);
        nint bmp = CreateCompatibleBitmap(screen, 1, 1);
        nint old = SelectObject(mem, bmp);
        try
        {
            int inset = Math.Max(2, a.Height / 8);
            (int X, int Y)[] pts = [(a.Left + inset, a.Top + inset), (a.Right - inset, a.Top + inset), (a.Left + inset, a.Bottom - inset),
                (a.Right - inset, a.Bottom - inset), ((a.Left + a.Right) / 2, a.Top + inset)];
            var colors = new List<uint>();
            foreach (var (x, y) in pts)
                if (BitBlt(mem, 0, 0, 1, 1, screen, x, y, 0x00CC0020 /*SRCCOPY*/)) colors.Add(GetPixel(mem, 0, 0) & 0xFFFFFF);
            if (colors.Count == 0) return 0x00202020;
            return colors.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key;
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(bmp);
            DeleteDC(mem);
            ReleaseDC(0, screen);
        }
    }

    private static bool Overlaps(RECT r, Rect a) => r.left < a.Right && a.Left < r.right && r.top < a.Bottom && a.Top < r.bottom;

    private void OnPressed(int index)
    {
        HWND h = _target;
        if (h.IsNull) return;
        uint cmd = index switch
        {
            0 => 0xF060, // SC_CLOSE
            1 => 0xF020, // SC_MINIMIZE
            _ => PInvoke.IsZoomed(h) ? 0xF120u : 0xF030u, // SC_RESTORE / SC_MAXIMIZE
        };
        PostMessageW((nint)h.Value, 0x0112 /*WM_SYSCOMMAND*/, cmd, 0);
    }

    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(nint h, int index);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint h, int attr, void* value, int size);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageNameW(nint proc, uint flags, char* buf, ref uint size);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
    [LibraryImport("user32.dll")] private static partial nint GetDC(nint h);
    [LibraryImport("user32.dll")] private static partial int ReleaseDC(nint h, nint dc);
    [LibraryImport("gdi32.dll")] private static partial uint GetPixel(nint dc, int x, int y);
    [LibraryImport("dwmapi.dll")] private static partial int DwmFlush();
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleBitmap(nint dc, int w, int h);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteObject(nint obj);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteDC(nint dc);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PostMessageW(nint h, uint msg, nuint w, nint l);

    public void Dispose()
    {
        _settle.Stop();
        if (!_hook.IsNull) PInvoke.UnhookWinEvent(_hook);
        if (!_minHook.IsNull) PInvoke.UnhookWinEvent(_minHook);
        _bars.Foreground.Changed -= OnForeground;
        _bars.BarsRebuilt -= OnForeground;
        _window?.Dispose();
        _instance = null;
    }
}

/// <summary>Üç daire; fare kümenin üstündeyken içlerinde ×, −, + belirir (macOS).</summary>
internal sealed unsafe partial class TrafficLightWindow : SurfaceWindow
{
    private static readonly Windows.UI.Color Red = Windows.UI.Color.FromArgb(255, 0xFF, 0x5F, 0x57);
    private static readonly Windows.UI.Color Yellow = Windows.UI.Color.FromArgb(255, 0xFE, 0xBC, 0x2E);
    private static readonly Windows.UI.Color Green = Windows.UI.Color.FromArgb(255, 0x28, 0xC8, 0x40);
    private static readonly Windows.UI.Color Disabled = Windows.UI.Color.FromArgb(255, 0x8E, 0x8E, 0x93);

    private readonly Action<int> _pressed;
    private readonly SpriteVisual _background;
    private readonly ShapeVisual _shapes;
    private bool _canMin, _canMax, _hover, _tracking;
    private int _press = -1;

    public TrafficLightWindow(ShellHost host, RECT bounds, Action<int> pressed) : base(host, bounds)
    {
        _pressed = pressed;
        var c = host.Compositor;
        _background = c.CreateSpriteVisual();
        _background.RelativeSizeAdjustment = Vector2.One;
        Root.Children.InsertAtTop(_background);
        _shapes = c.CreateShapeVisual();
        _shapes.RelativeSizeAdjustment = Vector2.One;
        Root.Children.InsertAtTop(_shapes);
    }

    /// <summary>Sürüklerken: yalnızca konum; boyut değiştiyse daireler yeniden çizilir.</summary>
    public void Move(RECT bounds)
    {
        bool resized = bounds.right - bounds.left != Bounds.right - Bounds.left || bounds.bottom - bounds.top != Bounds.bottom - Bounds.top;
        SetBounds(bounds);
        if (resized) Draw();
    }

    private float WidthDip => (Bounds.right - Bounds.left) / Scale;
    private float HeightDip => (Bounds.bottom - Bounds.top) / Scale;

    public void Configure(RECT bounds, uint colorRef, bool canMinimize, bool canMaximize, bool active)
    {
        SetBounds(bounds);
        _canMin = canMinimize;
        _canMax = canMaximize;
        // COLORREF = 0x00BBGGRR
        _background.Brush = Host.Compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255, (byte)colorRef, (byte)(colorRef >> 8), (byte)(colorRef >> 16)));
        Draw();
    }

    private void Draw()
    {
        var c = Host.Compositor;
        _shapes.Shapes.Clear();
        float s = Scale, w = WidthDip, cy = HeightDip / 2, r = TrafficLightRules.Diameter / 2;
        for (int i = 0; i < 3; i++)
        {
            bool enabled = i == 0 || (i == 1 ? _canMin : _canMax);
            var fill = !enabled ? Disabled : i == 0 ? Red : i == 1 ? Yellow : Green;
            float cx = TrafficLightRules.CenterX(i, w);
            var circle = c.CreateEllipseGeometry();
            circle.Center = new Vector2(cx * s, cy * s);
            circle.Radius = new Vector2(r * s);
            var shape = c.CreateSpriteShape(circle);
            shape.FillBrush = c.CreateColorBrush(fill);
            shape.StrokeBrush = c.CreateColorBrush(Windows.UI.Color.FromArgb(40, 0, 0, 0));
            shape.StrokeThickness = MathF.Max(1, 0.5f * s);
            _shapes.Shapes.Add(shape);
            if (_hover && enabled) AddGlyph(i, cx, cy);
        }
    }

    private void AddGlyph(int i, float cx, float cy)
    {
        var c = Host.Compositor;
        float s = Scale, k = 3.2f;
        var brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(150, 0x40, 0x10, 0x08));
        void Line(float x1, float y1, float x2, float y2)
        {
            var g = c.CreateLineGeometry();
            g.Start = new Vector2((cx + x1) * s, (cy + y1) * s);
            g.End = new Vector2((cx + x2) * s, (cy + y2) * s);
            var sh = c.CreateSpriteShape(g);
            sh.StrokeBrush = brush;
            sh.StrokeThickness = 1.3f * s;
            sh.StrokeStartCap = sh.StrokeEndCap = CompositionStrokeCap.Round;
            _shapes.Shapes.Add(sh);
        }
        switch (i)
        {
            case 0: Line(-k + 0.4f, -k + 0.4f, k - 0.4f, k - 0.4f); Line(-k + 0.4f, k - 0.4f, k - 0.4f, -k + 0.4f); break; // ×
            case 1: Line(-k, 0, k, 0); break; // −
            default: Line(-k, 0, k, 0); Line(0, -k, 0, k); break; // +
        }
    }

    private Vector2 Dip(LPARAM l) => new Vector2((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF)) / Scale;

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        switch (msg)
        {
            case PInvoke.WM_MOUSEMOVE:
            {
                if (!_tracking)
                {
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = 0x2 /*TME_LEAVE*/, hwndTrack = Handle };
                    TrackMouseEvent(&tme);
                    _tracking = true;
                }
                float x = Dip(l).X, first = TrafficLightRules.CenterX(0, WidthDip) - 10, last = TrafficLightRules.CenterX(2, WidthDip) + 10;
                bool hover = x >= first && x <= last;
                if (hover != _hover) { _hover = hover; Draw(); }
                return 0;
            }
            case 0x02A3: // WM_MOUSELEAVE
                _tracking = false;
                if (_hover) { _hover = false; Draw(); }
                return 0;
            case PInvoke.WM_LBUTTONDOWN:
                _press = TrafficLightRules.Hit(Dip(l).X, WidthDip);
                PInvoke.SetCapture(Handle);
                return 0;
            case PInvoke.WM_LBUTTONUP:
            {
                PInvoke.ReleaseCapture();
                int i = TrafficLightRules.Hit(Dip(l).X, WidthDip);
                bool enabled = i == 0 || (i == 1 ? _canMin : _canMax);
                if (i >= 0 && i == _press && enabled && Dip(l).Y >= 0 && Dip(l).Y <= HeightDip) _pressed(i);
                _press = -1;
                return 0;
            }
        }
        handled = false;
        return 0;
    }

    protected override void OnDpiChanged(float scale) => Draw();

    [StructLayout(LayoutKind.Sequential)] private struct TRACKMOUSEEVENT { public uint cbSize, dwFlags; public HWND hwndTrack; public uint dwHoverTime; }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool TrackMouseEvent(TRACKMOUSEEVENT* e);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowDisplayAffinity(nint h, uint affinity);
}
