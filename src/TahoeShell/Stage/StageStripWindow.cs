using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Stage;
using TahoeShell.Dock;
using TahoeShell.Hosting;
using TahoeShell.Interop;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;
using CoreRect = TahoeShell.Core.MenuBar.Rect;

namespace TahoeShell.Stage;

/// <summary>Şeritteki bir uygulama: o monitördeki pencereleri, en üstteki önce.</summary>
internal sealed record StripApp(string Id, string ExePath, IReadOnlyList<nint> Windows);

/// <summary>
/// Sahne Yöneticisi şeridi (monitör başına): ekranın solunda menü çubuğu ile dock arasında, dikeyde ortalı yuvalar.
/// Her uygulama en üstteki penceresinin canlı DWM küçük resmi (arkasında 2. ve 3. penceresi soluk kart olarak), altında
/// gölge, sol alt köşesinde dock ikonu. macOS'taki gibi yer ayırmaz (ekran daralmaz; kullanıcı 2026-12-16): en üstte
/// durur, bir pencere üstüne gelince sola kayıp gizlenir, sol kenarda açılır (bunlara denetleyici karar verir,
/// <see cref="SetVisible"/>). Odak almaz; tıklanan yuva <c>clicked</c>'e gider.
/// </summary>
internal sealed unsafe class StageStripWindow : SurfaceWindow
{
    private const float IconDip = 34, IconOut = 10, CardShift = 6, CardScale = 0.92f, ShadowInset = 2;
    private const byte CardOpacity = 179; // %70
    private const double SlideMs = 220;

    /// <summary>Şerit genişliği (DIP): sol boşluk, yuva, arka kartların kayması, sağ boşluk.</summary>
    public const float WidthDip = StageGeometry.Left * 2 + StageGeometry.SlotW + CardShift * 2;

    private sealed class Slot
    {
        public required StripApp App;
        public Box Area, Front; // pencereye göre piksel
        public readonly List<nint> Thumbs = [];
        public IconVisual? Icon;
        public SpriteVisual? Shadow;
    }

    private readonly MonitorInfo _monitor;
    private readonly DockIcons _icons;
    private readonly Action<string> _clicked;
    private readonly Windows.UI.Composition.Desktop.DesktopWindowTarget _backTarget;
    private readonly ContainerVisual _back;
    private readonly List<Slot> _slots = [];
    private IReadOnlyList<StripApp> _apps = [];
    private CoreRect _work;
    /// <summary>Yerindeki sınırlar (kayarken pencere solundadır).</summary>
    private RECT _rest;
    private bool _target, _shown, _disposed;
    /// <summary>0: dışarıda (solda), 1: yerinde.</summary>
    private double _pos, _from;
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private readonly Windows.System.DispatcherQueueTimer _slide;

    public StageStripWindow(ShellHost host, MonitorInfo monitor, DockIcons icons, Action<string> clicked)
        : base(host, new RECT { left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Left + 1, bottom = monitor.Bounds.Top + 1 },
            activatable: false, topmost: true)
    {
        _monitor = monitor;
        _icons = icons;
        _clicked = clicked;
        // Gölgeler DWM küçük resimlerinin altında kalsın diye ayrı (en üstte olmayan) hedefte (Mission Control gibi).
        _backTarget = ComInterop.CreateDesktopWindowTarget(host.Compositor, (nint)Handle.Value, isTopmost: false);
        _back = host.Compositor.CreateContainerVisual();
        _back.RelativeSizeAdjustment = Vector2.One;
        _backTarget.Root = _back;
        _slide = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _slide.Interval = TimeSpan.FromMilliseconds(4);
        _slide.Tick += (_, _) => SlideStep();
    }

    public MonitorInfo Monitor => _monitor;

    /// <summary>Sol kenarda açılma durumu (denetleyici günceller).</summary>
    public StripReveal Reveal { get; } = new();

    public bool HasApps => _slots.Count > 0;

    /// <summary>Şerit ekranda mı (açılıyor ya da açık).</summary>
    public bool IsVisible => _target;

    /// <summary>Yerindeyken kapladığı alan (ekran pikseli).</summary>
    public RECT RestBounds => _rest;

    /// <summary>Küçük resimlerin bulunduğu bant (ekran pikseli): bir pencere buna değerse şerit örtülmüş sayılır.</summary>
    public RECT? ContentScreenRect
    {
        get
        {
            if (_slots.Count == 0) return null;
            float pad = (CardShift * 2 + IconOut) * Scale;
            float top = _slots.Min(x => x.Area.Y) - pad, bottom = _slots.Max(x => x.Area.Y + x.Area.H) + pad;
            return new RECT { left = _rest.left, right = _rest.right, top = _rest.top + (int)MathF.Floor(top), bottom = _rest.top + (int)MathF.Ceiling(bottom) };
        }
    }

    /// <summary>
    /// Şeridi kurar: değişmeyen yuvalar olduğu gibi kalır (küçük resmi yeniden kaydetmek bir an boş gösteriyordu).
    /// Uygulama yoksa hemen gizlenir. Görünürlüğe <see cref="SetVisible"/> karar verir.
    /// </summary>
    /// <param name="workArea">Monitörün çalışma alanı (ekran pikseli); yalnızca üst ve alt kenarı kullanılır.</param>
    public void SetApps(IReadOnlyList<StripApp> apps, CoreRect workArea)
    {
        if (_disposed) return;
        _apps = apps.Take(StageModel.MaxStrip).ToList();
        _work = workArea;
        if (_apps.Count == 0)
        {
            Clear();
            _slide.Stop();
            _target = _shown = false;
            _pos = 0;
            Hide();
            Reveal.Reset();
            return;
        }
        int width = (int)MathF.Round(WidthDip * Scale);
        var m = _monitor.Bounds;
        var rest = new RECT { left = m.Left, top = workArea.Top, right = m.Left + width, bottom = workArea.Bottom };
        bool moved = rest.left != _rest.left || rest.top != _rest.top || rest.right != _rest.right || rest.bottom != _rest.bottom;
        _rest = rest;
        if (moved) Place();
        Layout();
    }

    /// <summary>Şeridi kaydırarak açar ya da kapatır (solunda başka monitör varsa kaymadan).</summary>
    public void SetVisible(bool visible)
    {
        if (_disposed || visible == _target || (visible && _slots.Count == 0)) return;
        _target = visible;
        _from = _pos;
        if (!CanSlide()) { _pos = visible ? 1 : 0; Finish(); return; }
        if (visible && !_shown) { Place(); Show(); _shown = true; }
        _clock.Restart();
        _slide.Start();
    }

    private void SlideStep()
    {
        if (_disposed) { _slide.Stop(); return; }
        double to = _target ? 1 : 0;
        double dur = SlideMs * Math.Max(0.3, Math.Abs(to - _from));
        double t = Math.Min(1, _clock.Elapsed.TotalMilliseconds / dur);
        double e = 1 - Math.Pow(1 - t, 3); // yavaşlayarak durur
        _pos = _from + (to - _from) * e;
        if (t < 1) { Place(); return; }
        _pos = to;
        Finish();
    }

    private void Finish()
    {
        _slide.Stop();
        Place();
        if (_target && !_shown) { Show(); _shown = true; }
        if (!_target && _shown) { Hide(); _shown = false; }
    }

    /// <summary>Pencereyi kaymanın şimdiki yerine koyar.</summary>
    private void Place()
    {
        int width = _rest.right - _rest.left, dx = -(int)Math.Round((1 - _pos) * width);
        var b = new RECT { left = _rest.left + dx, top = _rest.top, right = _rest.right + dx, bottom = _rest.bottom };
        var cur = Bounds;
        if (b.left != cur.left || b.top != cur.top || b.right != cur.right || b.bottom != cur.bottom) SetBounds(b);
    }

    /// <summary>Kayarken şeridin solu başka bir monitöre taşmasın.</summary>
    private bool CanSlide()
    {
        var off = new RECT { left = _rest.left - (_rest.right - _rest.left), top = _rest.top, right = _rest.left, bottom = _rest.bottom };
        return MonitorFromRect(&off, 0 /*MONITOR_DEFAULTTONULL*/) == 0;
    }

    private void Layout()
    {
        float s = Scale;
        var area = new Box(0, 0, _rest.right - _rest.left, _rest.bottom - _rest.top);
        var boxes = StageGeometry.Slots(area, _apps.Count, s);
        var next = new List<Slot>(_apps.Count);
        for (int i = 0; i < _apps.Count; i++)
        {
            var app = _apps[i];
            var same = _slots.FirstOrDefault(x => x.App.Id == app.Id && x.Area == boxes[i] && x.App.Windows.SequenceEqual(app.Windows));
            if (same != null) { _slots.Remove(same); next.Add(same); }
            else next.Add(Build(app, boxes[i], s));
        }
        Clear(); // kalanlar: artık şeritte olmayan ya da değişen yuvalar
        _slots.AddRange(next);
        SetHidden(null);
    }

    private Slot Build(StripApp app, Box area, float s)
    {
        var slot = new Slot { App = app, Area = area };
        // Arka kartlar önce kaydedilir: DWM sonra kaydedileni üstte çizer.
        var front = Register(app.Windows[0], out var size, out var crop);
        slot.Front = StageGeometry.Fit(slot.Area, size.X, size.Y);
        for (int k = Math.Min(app.Windows.Count, 3) - 1; k >= 1; k--)
        {
            nint card = Register(app.Windows[k], out _, out var cardCrop);
            if (card == 0) continue;
            float f = MathF.Pow(CardScale, k);
            var fb = slot.Front;
            var cb = new Box(fb.X + fb.W - fb.W * f + CardShift * k * s, fb.Y - CardShift * k * s, fb.W * f, fb.H * f);
            Apply(card, cb, CardOpacity, cardCrop);
            slot.Thumbs.Add(card);
        }
        if (front != 0)
        {
            // Arka kartlardan sonra yeniden kaydet: önde çizilsin.
            DwmUnregisterThumbnail(front);
            front = Register(app.Windows[0], out _, out crop);
            Apply(front, slot.Front, 255, crop);
            slot.Thumbs.Add(front);
        }

        var c = Host.Compositor;
        var shadow = c.CreateSpriteVisual();
        shadow.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 24, 24, 28));
        // Gövde resmin biraz içinde: yuvarlatılmış köşelerde ve yuvarlama farkında koyu kenar görünmesin.
        float inset = ShadowInset * s;
        shadow.Offset = new Vector3(slot.Front.X + inset, slot.Front.Y + inset, 0);
        shadow.Size = new Vector2(Math.Max(1, slot.Front.W - 2 * inset), Math.Max(1, slot.Front.H - 2 * inset));
        var ds = c.CreateDropShadow();
        ds.BlurRadius = 24 * s;
        ds.Offset = new Vector3(0, 4 * s, 0);
        ds.Color = Windows.UI.Color.FromArgb(89, 0, 0, 0); // %35
        shadow.Shadow = ds;
        _back.Children.InsertAtTop(shadow);
        slot.Shadow = shadow;

        var iconSrc = _icons.Resolve(app.Id, app.ExePath);
        var icon = iconSrc.File != null ? new IconVisual(Host, iconSrc.File, new Vector2(IconDip))
            : new IconVisual(Host, iconSrc.HIcon, new Vector2(IconDip * 0.9f));
        icon.Scale = s;
        icon.Visual.Offset = new Vector3(MathF.Round(Math.Max(0, slot.Front.X - IconOut * s)),
            MathF.Round(slot.Front.Y + slot.Front.H + IconOut * s - icon.SizeDip.Y * s), 0);
        Root.Children.InsertAtTop(icon.Visual);
        slot.Icon = icon;
        return slot;
    }

    /// <param name="size">Görünen çerçevenin boyutu (kırpma yoksa pencerenin).</param>
    private nint Register(nint source, out Vector2 size, out RECT? crop)
    {
        size = new Vector2(16, 10);
        crop = null;
        if (DwmRegisterThumbnail(Handle, source, out nint th) != 0) return 0;
        crop = WindowFrame.SourceCrop(source);
        if (crop is { } c && c.right > c.left && c.bottom > c.top) size = new Vector2(c.right - c.left, c.bottom - c.top);
        else if (DwmQueryThumbnailSourceSize(th, out var sz) == 0 && sz.cx > 0 && sz.cy > 0) size = new Vector2(sz.cx, sz.cy);
        return th;
    }

    private static void Apply(nint thumb, Box b, byte opacity, RECT? crop)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8 | (crop is null ? 0u : 0x2), // hedef, opaklık, görünür, kaynak
            rcDestination = new RECT { left = (int)MathF.Round(b.X), top = (int)MathF.Round(b.Y), right = (int)MathF.Round(b.X + b.W), bottom = (int)MathF.Round(b.Y + b.H) },
            rcSource = crop ?? default,
            opacity = opacity,
            fVisible = 1,
        };
        DwmUpdateThumbnailProperties(thumb, &p);
    }

    /// <summary>
    /// Bir yuvayı gizler (null: hepsini gösterir): geçişte şeride uçan uygulamanın yuvası, katmandaki resim oraya
    /// varana kadar boş durur.
    /// </summary>
    public void SetHidden(string? appId)
    {
        foreach (var sl in _slots)
        {
            bool visible = sl.App.Id != appId;
            var p = new DWM_THUMBNAIL_PROPERTIES { dwFlags = 0x8, fVisible = visible ? 1 : 0 };
            foreach (var t in sl.Thumbs) DwmUpdateThumbnailProperties(t, &p);
            if (sl.Icon != null) sl.Icon.Visual.IsVisible = visible;
            if (sl.Shadow != null) sl.Shadow.IsVisible = visible;
        }
    }

    /// <summary>Uygulamanın öndeki küçük resminin ekrandaki yeri (geçiş animasyonunun ucu).</summary>
    public RECT? SlotScreenRect(string appId)
    {
        var slot = _slots.FirstOrDefault(x => x.App.Id == appId);
        if (slot is null) return null;
        var b = slot.Front;
        int l = _rest.left + (int)MathF.Round(b.X), t = _rest.top + (int)MathF.Round(b.Y);
        return new RECT { left = l, top = t, right = l + (int)MathF.Round(b.W), bottom = t + (int)MathF.Round(b.H) };
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = false;
        if (_disposed || msg != PInvoke.WM_LBUTTONUP) return 0;
        handled = true;
        int x = (short)(l.Value & 0xFFFF), y = (short)((l.Value >> 16) & 0xFFFF);
        var hit = _slots.FirstOrDefault(sl => x >= sl.Area.X && x < sl.Area.X + sl.Area.W && y >= sl.Area.Y && y < sl.Area.Y + sl.Area.H);
        if (hit != null)
        {
            string id = hit.App.Id;
            Host.Post(() => _clicked(id)); // tıklama içinde şerit yeniden kurulmasın
        }
        return 0;
    }

    protected override void OnDpiChanged(float scale)
    {
        Clear();
        SetApps(_apps, _work);
    }

    private void Clear()
    {
        foreach (var sl in _slots)
        {
            foreach (var t in sl.Thumbs) DwmUnregisterThumbnail(t);
            if (sl.Icon != null) { Root.Children.Remove(sl.Icon.Visual); sl.Icon.Dispose(); }
            if (sl.Shadow != null) { _back.Children.Remove(sl.Shadow); sl.Shadow.Dispose(); }
        }
        _slots.Clear();
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _slide.Stop();
        Clear();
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

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(HWND dest, nint src, out nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(nint thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(nint thumb, DWM_THUMBNAIL_PROPERTIES* props);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(nint thumb, out SIZE size);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(RECT* rect, uint flags);
}
