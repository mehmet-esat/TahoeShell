using System.Diagnostics;
using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Panels.Elements;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Panels;

/// <summary>Panelin nerede açılacağı: çubuk öğesinin sağ kenarı, çubuğun altı ve açılmadan önceki ön plan penceresi.</summary>
internal sealed record PanelPlacement(MonitorInfo Monitor, int AnchorRightPx, int BarBottomPx, HWND PreviousForeground);

/// <summary>Panel içeriğinin pencereye erişimi: kapatma, bağlantı açma, yeniden yerleşim.</summary>
/// <param name="AfterRelease">
/// İçeriği yeniden kurmak isteyen kod bunu kullanır: fare düğmesi basılıyken yeniden kurulum bırakılana kadar
/// ertelenir, yoksa hemen çalışır. Basılı öğe atılırsa tıklama kaybolurdu (ilk tıklamanın kaybolması).
/// </param>
internal sealed record PanelContext(Action Close, Action<string> OpenUri, Action Relayout, Action<Action> AfterRelease);

/// <summary>
/// Menü çubuğu simgesinin altında açılan cam panel (ağ, ses) ve denetim merkezinin tabanı. Odak alır (Esc için);
/// kapanınca odağı önceki pencereye geri verir. Aynı anda tek panel açıktır.
/// Kapanma: dışarı tıklama / odak kaybı, Esc (<see cref="OnEscape"/> false dönerse), aynı simgeye tekrar tıklama.
/// </summary>
internal class PanelWindow : SurfaceWindow
{
    private const float ShadowMarginDip = 40;

    private static PanelWindow? _current;

    private readonly PanelPlacement _place;
    private readonly bool _glassBackground;
    private readonly float _widthDip;
    private readonly GlassSurface? _glass;
    private readonly ContainerVisual _frame;
    private PanelElement? _content;
    private Vector2 _frameOffsetPx, _frameSizeDip;
    private PanelElement? _hover, _pressed;
    private bool _closing, _trackingLeave, _shown;

    public event Action? Closed;

    public static PanelWindow? Current => _current;
    public static bool IsOpen => _current is not null;

    /// <summary>Açık paneli kapatır. Menüye geçerken odak geri verilmez (yeni menü alır).</summary>
    public static void CloseAll(bool restoreFocus = true) => _current?.Close(restoreFocus);

    /// <summary>Cam bir panel açar; içerik pencere kurulduktan sonra <paramref name="build"/> ile oluşturulur.</summary>
    public static PanelWindow Open(ShellHost host, PanelPlacement place, Func<PanelContext, PanelElement> build)
    {
        var w = new PanelWindow(host, place, glassBackground: true, PanelMetrics.PopoverWidth);
        w.SetContent(build(w.Context), animate: false);
        w.ShowAndActivate();
        return w;
    }

    protected PanelWindow(ShellHost host, PanelPlacement place, bool glassBackground, float widthDip)
        : base(host, new RECT { left = place.AnchorRightPx - 10, top = place.BarBottomPx, right = place.AnchorRightPx, bottom = place.BarBottomPx + 10 },
            activatable: true)
    {
        _current?.Close(restoreFocus: false);
        _current = this;
        _place = place;
        _glassBackground = glassBackground;
        _widthDip = widthDip;
        _frame = host.Compositor.CreateContainerVisual();
        Root.Children.InsertAtTop(_frame);
        if (glassBackground)
        {
            _glass = new GlassSurface(host, new GlassShape.RoundedRect(PanelMetrics.PopoverRadius));
            _frame.Children.InsertAtTop(_glass.Visual);
        }
        Context = new PanelContext(() => Close(restoreFocus: true), OpenUri, Relayout, AfterRelease);
        host.ThemeChanged += OnThemeChanged;
    }

    public PanelContext Context { get; }

    protected ContainerVisual Frame => _frame;
    protected PanelPlacement Placement => _place;

    /// <summary>İçeriği değiştirir (denetim merkezinde ana görünüm ↔ ayrıntı); eskisi atılır.</summary>
    protected void SetContent(PanelElement content, bool animate)
    {
        ContainerVisual parent = _glass != null ? _glass.Content : _frame;
        if (_content != null)
        {
            parent.Children.Remove(_content.Visual);
            _content.Dispose();
        }
        _hover = null;
        _pressed = null;
        _content = content;
        parent.Children.InsertAtTop(content.Visual);
        Relayout();
        if (animate) Animate();
    }

    private float Pad => _glassBackground ? PanelMetrics.PopoverPad : 0;

    private readonly List<Action> _deferred = [];

    private void AfterRelease(Action rebuild)
    {
        if (_pressed is null || _pressed.IsDisposed)
        {
            rebuild();
            return;
        }
        if (!_deferred.Contains(rebuild)) _deferred.Add(rebuild);
    }

    private void RunDeferred()
    {
        if (_deferred.Count == 0) return;
        var actions = _deferred.ToArray();
        _deferred.Clear();
        foreach (var a in actions)
        {
            if (_closing) return;
            a();
        }
    }

    /// <summary>İçeriğin yüksekliği değişince (satır eklendi, ikinci satır geldi) pencereyi yeniden boyutlandırır.</summary>
    public void Relayout()
    {
        if (_content is null || _closing) return;
        // İçerik yeniden kurulmuş olabilir: eski (atılmış) öğelere dokunmadan vurguyu bırak. Basılı öğe hâlâ
        // yaşıyorsa (yeniden kurulum bırakılana kadar ertelenir) basış sürer; atılmışsa bırakılır.
        _hover = null;
        if (_pressed is { IsDisposed: true }) { _pressed = null; PInvoke.ReleaseCapture(); }
        float s = Scale;
        var mon = _place.Monitor.Bounds;
        _content.OriginDip = Vector2.Zero;
        _content.Layout(_widthDip - 2 * Pad, s);
        _content.Visual.Offset = new Vector3(MathF.Round(Pad * s), MathF.Round(Pad * s), 0);
        _frameSizeDip = new Vector2(_widthDip, _content.HeightDip + 2 * Pad);

        int gw = (int)MathF.Ceiling(_frameSizeDip.X * s), gh = (int)MathF.Ceiling(_frameSizeDip.Y * s);
        int right = Math.Min(_place.AnchorRightPx, mon.Right - (int)(PanelMetrics.EdgeGap * s));
        int gx = Math.Max(right - gw, mon.Left + (int)(PanelMetrics.EdgeGap * s));
        int gy = _place.BarBottomPx + (int)MathF.Round(PanelMetrics.TopGap * s);
        int margin = (int)(ShadowMarginDip * s);
        // Pencere çubuğun üstüne taşmaz: çubuk simgeleri tıklanmaya devam etsin (aynı simge = kapat).
        int top = _place.BarBottomPx;
        SetBounds(new RECT { left = gx - margin, top = top, right = gx + gw + margin, bottom = gy + gh + margin });

        _frameOffsetPx = new Vector2(margin, gy - top);
        _frame.Offset = new Vector3(_frameOffsetPx, 0);
        _frame.Size = new Vector2(gw, gh);
        _frame.CenterPoint = new Vector3(gw, 0, 0); // açılış animasyonu sağ üst köşeden
        if (_glass != null)
        {
            _glass.SizeDip = _frameSizeDip;
            _glass.Scale = s;
        }
        OnRelayout(s);
    }

    /// <summary>Camsız alt sınıfın (denetim merkezi) kendi yüzeylerini yerleştirmesi için.</summary>
    protected virtual void OnRelayout(float scale) { }

    protected void ShowAndActivate()
    {
        // Kullanıcı isteği (2026-11-14): paneller "küt" açılmasın — sağ üstten hafif büyüyerek ve solarak gelir.
        Animate();
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOW);
        _shown = true;
        // Odak alamayan panel takılı kalır (dışarı tıklama ve Esc ulaşmaz): hemen kapat.
        if (!Foreground.TryActivate(Handle))
        {
            Host.LogError(new InvalidOperationException("Panel odağı alamadı (ön plan kilidi); kapatıldı."));
            Close(restoreFocus: false);
        }
    }

    private static unsafe bool AnimationsEnabled()
    {
        BOOL on = true;
        return !PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &on, 0) || on;
    }

    /// <summary>Açılış ve görünüm değişimi: 220 ms, ölçek 0,92 → 1 ve opaklık 0 → 1, cubic-bezier(.2,1.3,.4,1), sağ üstten.</summary>
    private void Animate()
    {
        if (!AnimationsEnabled()) return;
        var c = Host.Compositor;
        var duration = TimeSpan.FromMilliseconds(PanelMetrics.AnimationMs);
        CompositionEasingFunction ease;
        try { ease = c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 1.3f), new Vector2(0.4f, 1f)); }
        catch (ArgumentException) { ease = c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 1f), new Vector2(0.4f, 1f)); }
        var scale = c.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0, new Vector3(0.92f, 0.92f, 1));
        scale.InsertKeyFrame(1, Vector3.One, ease);
        scale.Duration = duration;
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(0, 0);
        opacity.InsertKeyFrame(1, 1, c.CreateLinearEasingFunction());
        opacity.Duration = TimeSpan.FromMilliseconds(PanelMetrics.AnimationMs * 0.7);
        _frame.StartAnimation("Scale", scale);
        _frame.StartAnimation("Opacity", opacity);
    }

    private void OpenUri(string uri)
    {
        Close(restoreFocus: false);
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception e) { Host.LogError(e); }
    }

    private void OnThemeChanged() => _content?.Recolor();

    /// <summary>Esc: true dönerse işlendi (denetim merkezi ayrıntıdan geri döner), false ise panel kapanır.</summary>
    protected virtual bool OnEscape() => false;

    /// <summary>
    /// Kısa süre (ör. karanlık mod yayını boyunca) kullanıcı kaynaklı olmayan odak kaybında paneli kapatma.
    /// Fare düğmesi ya da Alt/Win basılıyken gelen odak kaybı yine kapatır.
    /// </summary>
    public void HoldOpenBriefly(int ms = 2500) => _holdOpenUntil = Environment.TickCount64 + ms;

    private long _holdOpenUntil;

    private static bool UserSwitchingAway()
    {
        static bool Down(VIRTUAL_KEY k) => (PInvoke.GetAsyncKeyState((int)k) & 0x8000) != 0;
        return Down(VIRTUAL_KEY.VK_LBUTTON) || Down(VIRTUAL_KEY.VK_RBUTTON) || Down(VIRTUAL_KEY.VK_MBUTTON)
            || Down(VIRTUAL_KEY.VK_MENU) || Down(VIRTUAL_KEY.VK_LWIN) || Down(VIRTUAL_KEY.VK_RWIN);
    }

    protected void Close(bool restoreFocus)
    {
        if (_closing) return;
        _closing = true;
        if (_current == this) _current = null;
        if (restoreFocus && !_place.PreviousForeground.IsNull) PInvoke.SetForegroundWindow(_place.PreviousForeground);
        Closed?.Invoke();
        // Kapanış: 130 ms solarak ve hafif küçülerek; bu sürede pencere girdi almaz, sonra bırakılır.
        if (!_shown || !AnimationsEnabled())
        {
            Dispose();
            return;
        }
        PInvoke.EnableWindow(Handle, false);
        var c = Host.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0f), new Vector2(1f, 1f));
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1, 0, ease);
        opacity.Duration = TimeSpan.FromMilliseconds(130);
        var scale = c.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(1, new Vector3(0.96f, 0.96f, 1), ease);
        scale.Duration = TimeSpan.FromMilliseconds(130);
        _frame.StartAnimation("Opacity", opacity);
        _frame.StartAnimation("Scale", scale);
        var timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(140);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            try { Dispose(); }
            catch (Exception e) { Host.LogError(e); }
        };
        timer.Start();
    }

    public bool IsClosed => _closing;

    // ---- Fare ----

    private Vector2 ToContent(int xPx, int yPx) =>
        new Vector2((xPx - _frameOffsetPx.X) / Scale - Pad, (yPx - _frameOffsetPx.Y) / Scale - Pad);

    private bool InsideFrame(int xPx, int yPx)
    {
        float x = (xPx - _frameOffsetPx.X) / Scale, y = (yPx - _frameOffsetPx.Y) / Scale;
        return x >= 0 && y >= 0 && x < _frameSizeDip.X && y < _frameSizeDip.Y && IsInsideContent(new Vector2(x, y));
    }

    /// <summary>Çerçeve içindeki bir noktanın "panelin içi" sayılıp sayılmadığı (camsız panelde kutular arası boşluk).</summary>
    protected virtual bool IsInsideContent(Vector2 frameDip) => true;

    private PanelElement? HitAt(int xPx, int yPx) => _content?.HitTest(ToContent(xPx, yPx));

    private Vector2 Local(PanelElement e, int xPx, int yPx) => ToContent(xPx, yPx) - e.OriginDip;

    private void SetHover(PanelElement? e)
    {
        if (e == _hover) return;
        _hover?.OnHover(false);
        _hover = e;
        _hover?.OnHover(true);
    }

    private unsafe void TrackLeave()
    {
        if (_trackingLeave) return;
        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
        PInvoke.TrackMouseEvent(ref tme);
        _trackingLeave = true;
    }

    protected override unsafe nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        if (_closing) { handled = false; return 0; }
        int x = (short)(l.Value & 0xFFFF), y = (short)((l.Value >> 16) & 0xFFFF);
        switch (msg)
        {
            case PInvoke.WM_ACTIVATE when (w.Value & 0xFFFF) == 0 && _shown: // WA_INACTIVE: başka yere tıklandı / Alt+Tab
                if (Environment.TickCount64 < _holdOpenUntil && !UserSwitchingAway())
                {
                    // Kabuğun kendi tetiklediği sistem değişikliği (karanlık mod yayını) odağı aldı: kapanma,
                    // odağı geri al (macOS'ta denetim merkezi açık kalır).
                    Host.Post(() => { if (!_closing && !Foreground.TryActivate(Handle)) Close(restoreFocus: false); });
                    return 0;
                }
                Close(restoreFocus: false);
                return 0;

            case PInvoke.WM_MOUSEMOVE:
                TrackLeave();
                if (_pressed != null) _pressed.OnDrag(Local(_pressed, x, y));
                else SetHover(HitAt(x, y));
                return 0;

            case PInvoke.WM_MOUSELEAVE:
                _trackingLeave = false;
                if (_pressed == null) SetHover(null);
                return 0;

            // Dışarı tıklama basmada algılanır (menülerle aynı).
            case PInvoke.WM_LBUTTONDOWN:
                if (!InsideFrame(x, y))
                {
                    Close(restoreFocus: true);
                    return 0;
                }
                if (HitAt(x, y) is { } hit)
                {
                    _pressed = hit;
                    PInvoke.SetCapture(Handle);
                    hit.OnPress(Local(hit, x, y));
                }
                return 0;

            case PInvoke.WM_LBUTTONUP:
                if (_pressed is { } p)
                {
                    _pressed = null;
                    PInvoke.ReleaseCapture();
                    p.OnRelease(Local(p, x, y), HitAt(x, y) == p);
                    RunDeferred();
                    if (!_closing) SetHover(HitAt(x, y));
                }
                return 0;

            case PInvoke.WM_CAPTURECHANGED:
                if (_pressed is { } lost && (nint)l.Value != (nint)Handle.Value)
                {
                    _pressed = null;
                    lost.OnRelease(new Vector2(-1, -1), inside: false);
                    RunDeferred();
                }
                return 0;

            case PInvoke.WM_MOUSEWHEEL:
            {
                int delta = (short)((w.Value >> 16) & 0xFFFF);
                // Tekerlek konumu ekran koordinatı
                var e = HitAt(x - Bounds.left, y - Bounds.top);
                e?.OnWheel(delta);
                return 0;
            }

            case PInvoke.WM_KEYDOWN when (VIRTUAL_KEY)(ushort)w.Value == VIRTUAL_KEY.VK_ESCAPE:
                if (!OnEscape()) Close(restoreFocus: true);
                return 0;
        }
        handled = false;
        return 0;
    }

    protected override void OnDpiChanged(float scale) => Relayout();

    public override void Dispose()
    {
        Host.ThemeChanged -= OnThemeChanged;
        _content?.Dispose();
        _glass?.Dispose();
        base.Dispose();
    }
}
