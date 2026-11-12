using System.Numerics;
using TahoeShell.Core.MenuBar;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Text;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace TahoeShell.MenuBar;

/// <summary>
/// Bir monitörün üstündeki şeffaf menü çubuğu (spec 7.3): sol tarafta logo, aktif uygulama adı ve genel
/// menüler; sağda Wi‑Fi, ses, denetim merkezi simgeleri ve saat. Yazı rengi duvar kağıdına göre;
/// ön plan penceresi başka monitördeyse soluk.
/// </summary>
internal sealed class MenuBarWindow : SurfaceWindow
{
    public const float HeightDip = 28;
    public const float TextSizeDip = 13;
    private const float HoverPadDip = 7, HoverHeightDip = 22, HoverRadiusDip = 6;
    private const float InactiveOpacity = 0.55f;
    private const uint AppBarCallback = PInvoke.WM_USER + 1;

    public static readonly string[] MenuTitles = ["Dosya", "Düzen", "Görünüm", "Git", "Pencere", "Yardım"];

    private sealed record Entry(string Id, Visual Visual, Func<Vector2> SizeDip, Action<float> SetScale, Action<Rgba> SetColor);

    private readonly ForegroundTracker _tracker;
    private readonly AppBar _appBar;
    private readonly List<Entry> _left = [], _right = [];
    private readonly List<IDisposable> _owned = [];
    private readonly TextVisual _appName, _clock;
    private readonly ShapeVisual _hover;
    private readonly CompositionRoundedRectangleGeometry _hoverGeometry;
    private readonly CompositionColorBrush _hoverBrush;
    private readonly Windows.System.DispatcherQueueTimer _clockTimer;
    private readonly Dictionary<string, (float X, float W)> _hitDip = [];
    private string? _hovered;
    private bool _trackingLeave;
    private TextTone _tone = TextTone.Light;

    public MonitorInfo Monitor { get; }

    /// <summary>Bir öğeye tıklandı: kimlik ve öğenin ekran koordinatlarındaki alt-sol köşesi (açılır menü çapası).</summary>
    public event Action<MenuBarWindow, string, System.Drawing.Point>? ItemClicked;

    public MenuBarWindow(ShellHost host, MonitorInfo monitor, ForegroundTracker tracker)
        : base(host, new RECT
        {
            left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Right,
            bottom = monitor.Bounds.Top + (int)MathF.Round(HeightDip * monitor.Scale),
        })
    {
        Monitor = monitor;
        _tracker = tracker;
        var c = host.Compositor;

        _hoverGeometry = c.CreateRoundedRectangleGeometry();
        _hoverBrush = c.CreateColorBrush();
        var hoverShape = c.CreateSpriteShape(_hoverGeometry);
        hoverShape.FillBrush = _hoverBrush;
        _hover = c.CreateShapeVisual();
        _hover.Shapes.Add(hoverShape);
        _hover.IsVisible = false;
        Root.Children.InsertAtTop(_hover);

        // Sol
        string? logoPath = host.Config.LogoImagePath;
        if (!string.IsNullOrEmpty(logoPath) && File.Exists(logoPath))
            AddIcon(_left, "logo", new IconVisual(host, logoPath, new Vector2(15)), recolor: false);
        else
            AddIcon(_left, "logo", new IconVisual(host, Glyphs.Logo, default), recolor: true);
        _appName = AddText(_left, "app", tracker.AppDisplayName, FontWeight.Bold);
        foreach (var title in MenuTitles) AddText(_left, title, title, FontWeight.Regular);

        // Sağ
        AddIcon(_right, "wifi", new IconVisual(host, Glyphs.WiFi, default), recolor: true);
        AddIcon(_right, "volume", new IconVisual(host, Glyphs.Volume, default), recolor: true);
        AddIcon(_right, "cc", new IconVisual(host, Glyphs.ControlCenter, default), recolor: true);
        _clock = AddText(_right, "clock", ClockFormat.Format(DateTime.Now), FontWeight.Regular);

        _appBar = new AppBar(Handle, AppBarCallback);
        _appBar.PositionChanged += r => { SetBounds(r); Layout(); };
        _appBar.FullscreenChanged += _ => UpdateFullscreen();
        SetBounds(_appBar.Reserve(monitor.Bounds, HeightPx));

        _clockTimer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _clockTimer.Tick += OnClockTick;
        ScheduleClock();

        tracker.Changed += OnForegroundChanged;
        host.WallpaperChanged += RefreshTone;

        RefreshTone();
        ApplyActive(animate: false);
        Show();
        UpdateFullscreen();
    }

    private int HeightPx => (int)MathF.Round(HeightDip * Scale);

    /// <summary>AppBar (tam ekran yönetimi için).</summary>
    public AppBar AppBar => _appBar;

    private TextVisual AddText(List<Entry> side, string id, string text, FontWeight weight)
    {
        var t = new TextVisual(Host, text, TextSizeDip, weight, default) { Scale = Scale, Shadow = true };
        _owned.Add(t);
        side.Add(new Entry(id, t.Visual, () => t.SizeDip, s => t.Scale = s, col => t.Color = col));
        Root.Children.InsertAtTop(t.Visual);
        return t;
    }

    private void AddIcon(List<Entry> side, string id, IconVisual icon, bool recolor)
    {
        icon.Scale = Scale;
        icon.EnableShadow();
        _owned.Add(icon);
        side.Add(new Entry(id, icon.Visual, () => icon.SizeDip, s => icon.Scale = s, recolor ? col => icon.Color = col : _ => { }));
        Root.Children.InsertAtTop(icon.Visual);
    }

    private void Layout()
    {
        float s = Scale;
        var left = _left.Select(e => new BarItem(e.Id, e.SizeDip().X)).ToList();
        var right = _right.Select(e => new BarItem(e.Id, e.SizeDip().X)).ToList();
        var result = MenuBarLayout.Arrange(left, right, Monitor.Bounds.Width / s);

        _hitDip.Clear();
        foreach (var e in _left.Concat(_right))
        {
            bool visible = !result.Hidden.Contains(e.Id);
            e.Visual.IsVisible = visible;
            if (!visible) continue;
            float x = result.X[e.Id];
            Vector2 size = e.SizeDip();
            e.Visual.Offset = new Vector3(MathF.Round(x * s), MathF.Round((HeightDip - size.Y) / 2 * s), 0);
            _hitDip[e.Id] = (x, size.X);
        }
        UpdateHover();
    }

    // ---- Renk, aktiflik, saat ----

    private void RefreshTone()
    {
        _tone = TextToneRule.ForOrDefault(WallpaperSampler.SampleTopStrip(Monitor, HeightPx));
        Rgba color = _tone == TextTone.Light ? new Rgba(255, 255, 255, 255) : new Rgba(0x1d, 0x1d, 0x1f, 255);
        foreach (var e in _left.Concat(_right)) e.SetColor(color);
        _hoverBrush.Color = _tone == TextTone.Light
            ? Windows.UI.Color.FromArgb(82, 255, 255, 255)   // taslak .ccbtn.on rgba(255,255,255,.32)
            : Windows.UI.Color.FromArgb(26, 0, 0, 0);
        Layout();
    }

    private void OnForegroundChanged()
    {
        _appName.Text = _tracker.AppDisplayName;
        Layout();
        ApplyActive(animate: true);
        UpdateFullscreen();
    }

    // ---- Tam ekran (spec 7.3) ----

    private bool _fullscreenHidden;

    /// <summary>
    /// Bu monitörde tam ekran bir pencere (oyun, video) öndeyse çubuk gizlenir ve yer ayırmayı bırakır.
    /// ABN_FULLSCREENAPP monitöre özgü olmadığı ve bazı oyunlar göndermediği için ön plan penceresi
    /// her değişimde ayrıca <see cref="FullscreenRule"/> ile denetlenir.
    /// </summary>
    private unsafe void UpdateFullscreen()
    {
        bool fullscreen = false;
        HWND fg = _tracker.Foreground;
        if (!fg.IsNull && _tracker.MonitorHandle == Monitor.Handle && PInvoke.GetWindowRect(fg, out RECT r))
        {
            bool shell = fg == PInvoke.GetShellWindow() || IsDesktopClass(fg);
            fullscreen = FullscreenRule.IsFullscreen(new Rect(r.left, r.top, r.right, r.bottom), Monitor.Bounds, shell);
        }
        if (fullscreen == _fullscreenHidden) return;
        _fullscreenHidden = fullscreen;
        if (fullscreen)
        {
            Hide();
            _appBar.Release();
        }
        else
        {
            SetBounds(_appBar.Reserve(Monitor.Bounds, HeightPx));
            Show();
        }
    }

    private static unsafe bool IsDesktopClass(HWND hwnd)
    {
        Span<char> buf = stackalloc char[32];
        int n = PInvoke.GetClassName(hwnd, buf);
        var name = buf[..Math.Max(n, 0)];
        return name.SequenceEqual("Progman") || name.SequenceEqual("WorkerW");
    }

    /// <summary>Tam ekran nedeniyle gizli mi.</summary>
    public bool IsFullscreenHidden => _fullscreenHidden;

    private void ApplyActive(bool animate)
    {
        float target = _tracker.MonitorHandle == Monitor.Handle ? 1f : InactiveOpacity;
        if (!animate)
        {
            Root.Opacity = target;
            return;
        }
        var anim = Host.Compositor.CreateScalarKeyFrameAnimation();
        anim.InsertKeyFrame(1, target);
        anim.Duration = TimeSpan.FromMilliseconds(150);
        Root.StartAnimation("Opacity", anim);
    }

    /// <summary>Etkin monitörde mi (tepsi simgeleri vb. yalnızca etkin çubukta).</summary>
    public bool IsActive => _tracker.MonitorHandle == Monitor.Handle;

    private void ScheduleClock()
    {
        var now = DateTime.Now;
        _clockTimer.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond)
                               + TimeSpan.FromMilliseconds(50);
        _clockTimer.IsRepeating = false;
        _clockTimer.Start();
    }

    private void OnClockTick(Windows.System.DispatcherQueueTimer sender, object args)
    {
        string text = ClockFormat.Format(DateTime.Now);
        if (_clock.Text != text)
        {
            _clock.Text = text;
            Layout();
        }
        ScheduleClock(); // her seferinde dakika başına yeniden hizala (uyku/saat değişikliği kaymasın)
    }

    // ---- Fare ----

    private unsafe void TrackLeave()
    {
        if (_trackingLeave) return;
        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
        PInvoke.TrackMouseEvent(ref tme);
        _trackingLeave = true;
    }

    private string? HitTest(LPARAM l)
    {
        float xDip = (short)(l.Value & 0xFFFF) / Scale;
        foreach (var (id, (x, w)) in _hitDip)
            if (xDip >= x - HoverPadDip && xDip < x + w + HoverPadDip) return id;
        return null;
    }

    private string? _pinned;

    private void UpdateHover()
    {
        // Açık menünün başlığı fare menüye geçse de vurgulu kalır.
        string? shown = _pinned ?? _hovered;
        if (shown is null || !_hitDip.TryGetValue(shown, out var hit))
        {
            _hover.IsVisible = false;
            return;
        }
        float s = Scale;
        var size = new Vector2((hit.W + 2 * HoverPadDip) * s, HoverHeightDip * s);
        _hover.Size = size;
        _hover.Offset = new Vector3(MathF.Round((hit.X - HoverPadDip) * s), MathF.Round((HeightDip - HoverHeightDip) / 2 * s), 0);
        _hoverGeometry.Size = size;
        _hoverGeometry.CornerRadius = new Vector2(HoverRadiusDip * s);
        _hover.IsVisible = true;
    }

    /// <summary>Açık menünün başlığını vurgulu tutmak için (Task 6).</summary>
    public void SetHighlighted(string? id)
    {
        _pinned = id;
        UpdateHover();
    }

    public bool TryGetItemAnchor(string id, out System.Drawing.Point screenBottomLeft)
    {
        screenBottomLeft = default;
        if (!_hitDip.TryGetValue(id, out var hit)) return false;
        screenBottomLeft = new System.Drawing.Point
        {
            X = Monitor.Bounds.Left + (int)MathF.Round((hit.X - HoverPadDip) * Scale),
            Y = Monitor.Bounds.Top + HeightPx,
        };
        return true;
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        switch (msg)
        {
            case AppBarCallback:
                _appBar.HandleCallback(w, l);
                return 0;

            case PInvoke.WM_MOUSEMOVE:
                TrackLeave();
                string? hit = HitTest(l);
                if (hit != _hovered)
                {
                    _hovered = hit;
                    UpdateHover();
                    if (hit != null) ItemHovered?.Invoke(this, hit);
                }
                return 0;

            case PInvoke.WM_MOUSELEAVE:
                _trackingLeave = false;
                _hovered = null;
                UpdateHover();
                return 0;

            case PInvoke.WM_LBUTTONDOWN:
                if (HitTest(l) is { } id && TryGetItemAnchor(id, out var anchor))
                    ItemClicked?.Invoke(this, id, anchor);
                return 0;
        }
        handled = false;
        return 0;
    }

    /// <summary>Fare bir öğenin üstüne geldi (menü açıkken başka başlığa geçiş için).</summary>
    public event Action<MenuBarWindow, string>? ItemHovered;

    protected override void OnDpiChanged(float scale)
    {
        foreach (var e in _left.Concat(_right)) e.SetScale(scale);
        if (_appBar.IsRegistered) SetBounds(_appBar.Reserve(Monitor.Bounds, HeightPx));
        Layout();
    }

    public override void Dispose()
    {
        _clockTimer.Stop();
        _tracker.Changed -= OnForegroundChanged;
        Host.WallpaperChanged -= RefreshTone;
        _appBar.Dispose();
        foreach (var d in _owned) d.Dispose();
        base.Dispose();
    }
}
