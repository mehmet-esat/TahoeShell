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
using Windows.Win32.UI.WindowsAndMessaging;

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
    private const float HoverPadDip = 7, HoverHeightDip = 22, HoverRadiusDip = 11; // Tahoe: tam kapsül
    private const float InactiveOpacity = 0.55f;
    private const uint AppBarCallback = PInvoke.WM_USER + 1;

    public static readonly string[] MenuTitles = ["Dosya", "Düzen", "Görünüm", "Git", "Pencere", "Yardım"];

    private sealed record Entry(string Id, Visual Visual, Func<Vector2> SizeDip, Action<float> SetScale, Action<Rgba> SetColor);

    private readonly ForegroundTracker _tracker;
    private AppBar _appBar = null!;
    private readonly List<Entry> _left = [], _right = [];
    private readonly List<IDisposable> _owned = [];
    private TextVisual _appName = null!, _clock = null!;
    private ShapeVisual _hover = null!;
    private CompositionRoundedRectangleGeometry _hoverGeometry = null!;
    private CompositionColorBrush _hoverBrush = null!;
    private Windows.System.DispatcherQueueTimer? _clockTimer;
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
        try
        {
            Build(host, monitor, tracker);
        }
        catch
        {
            // Yarım kalmış çubuk sızmasın: pencere, AppBar kaydı ve görseller bırakılır.
            Dispose();
            throw;
        }
    }

    private void Build(ShellHost host, MonitorInfo monitor, ForegroundTracker tracker)
    {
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
        IconVisual? custom = null;
        if (!string.IsNullOrEmpty(logoPath) && File.Exists(logoPath))
        {
            custom = new IconVisual(host, logoPath, new Vector2(15));
            if (custom.ImageFailed) { custom.Dispose(); custom = null; } // bozuk görsel: görünmez logo yerine varsayılan
        }
        if (custom != null) AddIcon(_left, "logo", custom, recolor: false);
        else AddIcon(_left, "logo", new IconVisual(host, Glyphs.Logo, default), recolor: true);
        _appName = AddText(_left, "app", tracker.AppDisplayName, FontWeight.Bold);
        foreach (var title in MenuTitles) AddText(_left, title, title, FontWeight.Regular);

        // Sağ
        _network = new IconVisual(host, Glyphs.Ethernet, default);
        AddIcon(_right, "network", _network, recolor: true);
        AddIcon(_right, "volume", new IconVisual(host, Glyphs.Volume, default), recolor: true);
        // Tahoe'daki gibi denetim merkezinin solunda büyüteç (Spotlight).
        AddIcon(_right, "spotlight", new IconVisual(host, Glyphs.Search, default, new System.Numerics.Vector2(16)), recolor: true);
        AddIcon(_right, "cc", new IconVisual(host, Glyphs.ControlCenter, default), recolor: true);
        _clock = AddText(_right, "clock", ClockFormat.Format(DateTime.Now), FontWeight.Regular);

        _appBar = new AppBar(Handle, AppBarCallback);
        _appBar.PositionChanged += r => { SetBounds(r); Layout(); };
        // ABN_FULLSCREENAPP monitöre özgü değil ve yalnızca kayıtlı çubuklara gelir: tüm çubuklar yeniden denetler.
        _appBar.FullscreenChanged += _ => FullscreenHint?.Invoke();
        SetBounds(_appBar.Reserve(monitor.Bounds, HeightPx));

        _clockTimer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _clockTimer.Tick += OnClockTick;
        ScheduleClock();
        Host.ClockChanged += OnClockChanged;

        tracker.Changed += OnForegroundChanged;
        tracker.Moved += OnForegroundMoved;
        FullscreenHint += UpdateFullscreen;
        host.WallpaperChanged += RefreshTone;

        RefreshTone();
        ApplyActive(animate: false);
        Show();
        UpdateFullscreen();
        if (!_fullscreenHidden) ScheduleFit(); // kabuk yeniden başlayınca da yapıştırılmış pencereler çubuğun altında kalıyordu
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
        double? lum = WallpaperSampler.SampleTopStrip(Monitor, HeightPx, out Exception? error);
        if (error != null) Host.LogError(error);
        _tone = TextToneRule.ForOrDefault(lum);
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
    private Windows.System.DispatcherQueueTimer? _fullscreenRecheck;

    /// <summary>Bir çubuk tam ekran yüzünden gizlendi ya da geri geldi (dock da kendi durumunu yeniler).</summary>
    public static event Action? FullscreenStateChanged;

    /// <summary>Herhangi bir çubuğa ABN_FULLSCREENAPP geldi: hepsi kendi monitörünü yeniden denetler.</summary>
    private static event Action? FullscreenHint;

    private void OnForegroundMoved()
    {
        ApplyActive(animate: true);
        UpdateFullscreen();
    }

    /// <summary>
    /// Bu monitörü tam ekran bir pencere (oyun, video) kaplıyorsa çubuk gizlenir ve yer ayırmayı bırakır.
    /// Ön plan penceresine değil monitörün ortasındaki üst pencereye bakılır: tam ekran oyun açıkken odak
    /// diğer monitöre geçse de çubuk oyunun üstüne çıkmaz.
    /// </summary>
    private unsafe void UpdateFullscreen()
    {
        bool? covered = CenterWindowIsFullscreen();
        if (covered is not { } fullscreen || fullscreen == _fullscreenHidden) return;
        _fullscreenHidden = fullscreen;
        if (fullscreen)
        {
            Hide();
            _appBar.Release();
            // Gizliyken: tam ekran pencere öne gelmeden (ör. öbür monitördeki video) kapanınca hiçbir olay gelmiyordu,
            // çubuk ve dock F11'e basana kadar gizli kalıyordu. Saniyede bir yeniden bak (ucuz: WindowFromPoint).
            if (_fullscreenRecheck is null)
            {
                _fullscreenRecheck = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
                _fullscreenRecheck.Interval = TimeSpan.FromSeconds(1);
                _fullscreenRecheck.Tick += (_, _) => { try { UpdateFullscreen(); } catch (Exception e) { Host.LogError(e); } };
            }
            _fullscreenRecheck.Start();
        }
        else
        {
            _fullscreenRecheck?.Stop();
            SetBounds(_appBar.Reserve(Monitor.Bounds, HeightPx));
            Show();
            ScheduleFit();
        }
        FullscreenStateChanged?.Invoke();
    }

    /// <summary>Dock da yerini aldıktan sonra bu monitörde yapıştırılmış (snap) pencereleri çalışma alanına sığdırır.</summary>
    private void ScheduleFit()
    {
        var fit = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        fit.Interval = TimeSpan.FromMilliseconds(600);
        fit.IsRepeating = false;
        nint mon = Monitor.Handle;
        fit.Tick += (_, _) => { try { WorkArea.FitArrangedWindows(mon); } catch (Exception e) { Host.LogError(e); } };
        fit.Start();
    }

    /// <summary>true/false; null: karar verilemez (ortada kendi pencerelerimizden biri var), durum korunur.</summary>
    private unsafe bool? CenterWindowIsFullscreen()
    {
        var b = Monitor.Bounds;
        HWND hit = PInvoke.WindowFromPoint(new System.Drawing.Point((b.Left + b.Right) / 2, (b.Top + b.Bottom) / 2));
        if (hit.IsNull) return false;
        HWND root = PInvoke.GetAncestor(hit, GET_ANCESTOR_FLAGS.GA_ROOT);
        if (root.IsNull) return false;

        uint pid, shellPid;
        PInvoke.GetWindowThreadProcessId(root, &pid);
        if (pid == (uint)Environment.ProcessId) return null;
        // Masaüstü, Görev Görünümü, Başlat: Explorer'ın kendi yüzeyleri tam ekran sayılmaz.
        PInvoke.GetWindowThreadProcessId(PInvoke.GetShellWindow(), &shellPid);
        bool shell = pid == shellPid || IsDesktopClass(root);

        if (!PInvoke.IsWindowVisible(root) || PInvoke.IsIconic(root)) return false;
        if (!PInvoke.GetWindowRect(root, out RECT r)) return false;
        return FullscreenRule.IsFullscreen(new Rect(r.left, r.top, r.right, r.bottom), Monitor.Bounds, shell,
            isMaximized: PInvoke.IsZoomed(root));
        // Not: kenarlıklı pencereyi tam ekran saymama denemesi (isResizable) oyunlarda menü çubuğunu oyunun üstüne
        // çıkardı (LoL); geri alındı. Monitörü kaplayan büyütülmemiş pencere yine tam ekran sayılır.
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
        if (_clockTimer is null) return;
        var now = DateTime.Now;
        _clockTimer.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond)
                               + TimeSpan.FromMilliseconds(50);
        _clockTimer.IsRepeating = false;
        _clockTimer.Start();
    }

    private void OnClockTick(Windows.System.DispatcherQueueTimer sender, object args)
    {
        // Zamanlayıcı geri çağrısı WindowRouter'dan geçmez: hata burada günlüğe yazılır, saat çalışmaya devam eder.
        try { TickClock(); }
        catch (Exception e) { Host.LogError(e); }
        ScheduleClock();
    }

    /// <summary>Saat ayarlandı ya da uykudan dönüldü: dakika sınırını beklemeden yenile ve zamanlayıcıyı yeniden kur.</summary>
    private void OnClockChanged()
    {
        _clockTimer?.Stop();
        TickClock();
        ScheduleClock();
    }

    private void TickClock()
    {
        string text = ClockFormat.Format(DateTime.Now);
        if (_clock.Text != text)
        {
            _clock.Text = text;
            Layout();
        }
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

    private IconVisual _network = null!;

    /// <summary>Ağ simgesini o anki bağlantıya göre değiştirir (kablo / Wi‑Fi sinyal gücü / kapalı).</summary>
    public void SetNetworkGlyph(Glyphs.Glyph glyph)
    {
        if (_network.Glyph == glyph) return;
        _network.Glyph = glyph;
        Layout();
    }

    /// <summary>Öğenin vurgu hapının sağ kenarı (ekran pikseli); paneller buraya sağa yaslanır.</summary>
    public bool TryGetItemRight(string id, out int screenRightPx)
    {
        screenRightPx = 0;
        if (!_hitDip.TryGetValue(id, out var hit)) return false;
        screenRightPx = Monitor.Bounds.Left + (int)MathF.Round((hit.X + hit.W + HoverPadDip) * Scale);
        return true;
    }

    /// <summary>Fare tekerleği bir öğenin üstünde döndü (ses simgesi: ses düzeyi).</summary>
    public event Action<MenuBarWindow, string, int>? ItemWheel;

    /// <summary>Öğenin alt ortası (ekran pikseli; ipucu baloncuğu).</summary>
    public bool TryGetItemCenterBottom(string id, out System.Drawing.Point point)
    {
        point = default;
        if (!_hitDip.TryGetValue(id, out var hit)) return false;
        point = new System.Drawing.Point(Monitor.Bounds.Left + (int)MathF.Round((hit.X + hit.W / 2) * Scale), Bounds.bottom);
        return true;
    }

    public bool TryGetItemAnchor(string id, out System.Drawing.Point screenBottomLeft)
    {
        screenBottomLeft = default;
        if (!_hitDip.TryGetValue(id, out var hit)) return false;
        screenBottomLeft = new System.Drawing.Point
        {
            X = Monitor.Bounds.Left + (int)MathF.Round((hit.X - HoverPadDip) * Scale),
            Y = Bounds.bottom, // çubuğun gerçek altı (başka bir üst AppBar onu aşağı itmiş olabilir)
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
                    HoverChanged?.Invoke(this, hit);
                }
                return 0;

            case PInvoke.WM_MOUSELEAVE:
                _trackingLeave = false;
                _hovered = null;
                UpdateHover();
                HoverChanged?.Invoke(this, null);
                return 0;

            case PInvoke.WM_LBUTTONDOWN:
                if (RaiseTrayMouse(l, msg)) return 0;
                if (HitTest(l) is { } id && TryGetItemAnchor(id, out var anchor))
                    ItemClicked?.Invoke(this, id, anchor);
                return 0;

            case PInvoke.WM_LBUTTONUP:
            case PInvoke.WM_RBUTTONDOWN:
            case PInvoke.WM_RBUTTONUP:
                RaiseTrayMouse(l, msg);
                return 0;

            case PInvoke.WM_MOUSEWHEEL:
            {
                // Tekerlek konumu ekran koordinatı; isabet testi pencere içi x bekler.
                int clientX = (short)(l.Value & 0xFFFF) - Bounds.left;
                if (HitTest(new LPARAM((nint)(clientX & 0xFFFF))) is { } wid)
                    ItemWheel?.Invoke(this, wid, (short)((w.Value >> 16) & 0xFFFF));
                return 0;
            }
        }
        handled = false;
        return 0;
    }

    // ---- Tepsi simgeleri (1b-2) ----

    public const string TrayPrefix = "tray:", TrayMoreId = "tray-more";
    private const float TrayIconDip = 16;
    private readonly Dictionary<string, (IconVisual Icon, Entry Entry)> _tray = [];
    private (IconVisual Icon, Entry Entry)? _trayMore;
    private string? _lastTrayDown;
    private long _lastTrayDownTick;

    /// <summary>Tepsi simgesinde fare olayı: kimlik, WM_* mesajı, öğenin alt-sol köşesi (ekran).</summary>
    public event Action<MenuBarWindow, string, uint, System.Drawing.Point>? TrayMouse;

    /// <summary>Üzerine gelinen öğe değişti (null: hiçbiri); ipucu baloncuğu için.</summary>
    public event Action<MenuBarWindow, string?>? HoverChanged;

    /// <summary>Tepsi simgelerini soldan sağa verilen sırayla gösterir; <paramref name="hasMore"/> ise solda "»".</summary>
    public void SetTray(IReadOnlyList<(string Key, nint HIcon)> shown, bool hasMore, bool expanded)
    {
        var keep = new HashSet<string>(shown.Select(s => s.Key));
        foreach (var key in _tray.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            var (icon, entry) = _tray[key];
            _right.Remove(entry);
            Root.Children.Remove(icon.Visual);
            _owned.Remove(icon);
            icon.Dispose();
            _tray.Remove(key);
        }
        if (!hasMore && _trayMore is { } m)
        {
            _right.Remove(m.Entry);
            Root.Children.Remove(m.Icon.Visual);
            _owned.Remove(m.Icon);
            m.Icon.Dispose();
            _trayMore = null;
        }
        if (hasMore && _trayMore is null)
        {
            var more = new IconVisual(Host, Glyphs.Chevron, default, new Vector2(TrayIconDip));
            _trayMore = (more, AddTrayEntry(TrayMoreId, more, recolor: true));
        }
        if (_trayMore is { } mo) mo.Icon.Glyph = expanded ? Glyphs.Back : Glyphs.Chevron;
        foreach (var (key, hIcon) in shown)
        {
            if (_tray.TryGetValue(key, out var t)) { t.Icon.HIcon = hIcon; continue; }
            var icon = new IconVisual(Host, hIcon, new Vector2(TrayIconDip));
            _tray[key] = (icon, AddTrayEntry(TrayPrefix + key, icon, recolor: false));
        }
        // Sıra: "»", simgeler (verilen sırayla), sonra sabit sağ öğeler.
        var fixedRight = _right.Where(e => !e.Id.StartsWith(TrayPrefix) && e.Id != TrayMoreId).ToList();
        _right.Clear();
        if (_trayMore is { } mm) _right.Add(mm.Entry);
        foreach (var (key, _) in shown) _right.Add(_tray[key].Entry);
        _right.AddRange(fixedRight);
        Rgba color = _tone == TextTone.Light ? new Rgba(255, 255, 255, 255) : new Rgba(0x1d, 0x1d, 0x1f, 255);
        _trayMore?.Entry.SetColor(color);
        Layout();
    }

    private Entry AddTrayEntry(string id, IconVisual icon, bool recolor)
    {
        icon.Scale = Scale;
        _owned.Add(icon);
        var entry = new Entry(id, icon.Visual, () => icon.SizeDip, s => icon.Scale = s, recolor ? col => icon.Color = col : _ => { });
        Root.Children.InsertAtTop(icon.Visual);
        return entry;
    }

    private bool RaiseTrayMouse(LPARAM l, uint msg)
    {
        if (HitTest(l) is not { } id || !id.StartsWith(TrayPrefix) || !TryGetItemAnchor(id, out var anchor)) return false;
        if (msg == PInvoke.WM_LBUTTONDOWN)
        {
            long now = Environment.TickCount64;
            if (id == _lastTrayDown && now - _lastTrayDownTick <= PInvoke.GetDoubleClickTime())
            {
                msg = 0x0203; // WM_LBUTTONDBLCLK
                _lastTrayDown = null;
            }
            else
            {
                _lastTrayDown = id;
                _lastTrayDownTick = now;
            }
        }
        TrayMouse?.Invoke(this, id[TrayPrefix.Length..], msg, anchor);
        return true;
    }

    /// <summary>Fare bir öğenin üstüne geldi (menü açıkken başka başlığa geçiş için).</summary>
    public event Action<MenuBarWindow, string>? ItemHovered;

    protected override void OnDpiChanged(float scale)
    {
        foreach (var e in _left.Concat(_right)) e.SetScale(scale);
        if (_appBar.IsRegistered) SetBounds(_appBar.Reserve(Monitor.Bounds, HeightPx));
        Layout();
    }

    private bool _disposed;

    public override void Dispose()
    {
        // Yarım kurulumdan da çağrılabilir: alanlar boş olabilir.
        if (_disposed) return;
        _disposed = true;
        _clockTimer?.Stop();
        _tracker.Changed -= OnForegroundChanged;
        _tracker.Moved -= OnForegroundMoved;
        FullscreenHint -= UpdateFullscreen;
        _fullscreenRecheck?.Stop();
        Host.WallpaperChanged -= RefreshTone;
        Host.ClockChanged -= OnClockChanged;
        _appBar?.Dispose();
        foreach (var d in _owned) d.Dispose();
        base.Dispose();
    }
}
