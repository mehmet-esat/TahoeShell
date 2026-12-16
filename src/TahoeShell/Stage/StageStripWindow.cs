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
using Windows.Win32.UI.WindowsAndMessaging;
using Box = TahoeShell.Core.Expose.ExposeLayout.Box;
using CoreRect = TahoeShell.Core.MenuBar.Rect;

namespace TahoeShell.Stage;

/// <summary>Şeritteki bir uygulama: o monitördeki pencereleri, en üstteki önce.</summary>
internal sealed record StripApp(string Id, string ExePath, IReadOnlyList<nint> Windows);

/// <summary>
/// Sahne Yöneticisi şeridi (monitör başına): ekranın solunda, menü çubuğu ile dock arasında dikeyde ortalı yuvalar.
/// Her uygulama en üstteki penceresinin canlı DWM küçük resmi (arkasında 2. ve 3. penceresi soluk kart olarak), altında
/// gölge, sol alt köşesinde dock ikonu. Pencere en üstte değildir: masaüstünün hemen üstünde durur, öndeki pencere
/// üstüne gelince şeridi örter (Mac'te şerit kayıp gizlenir). Odak almaz; tıklanan yuva <c>clicked</c>'e gider.
/// </summary>
internal sealed unsafe class StageStripWindow : SurfaceWindow
{
    private const float Pad = 36, IconDip = 34, IconOut = 10, CardShift = 6, CardScale = 0.92f;
    private const byte CardOpacity = 179; // %70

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
    private bool _disposed;

    public StageStripWindow(ShellHost host, MonitorInfo monitor, DockIcons icons, Action<string> clicked)
        : base(host, new RECT { left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Left + 1, bottom = monitor.Bounds.Top + 1 },
            activatable: false, topmost: false)
    {
        _monitor = monitor;
        _icons = icons;
        _clicked = clicked;
        // Gölgeler DWM küçük resimlerinin altında kalsın diye ayrı (en üstte olmayan) hedefte (Mission Control gibi).
        _backTarget = ComInterop.CreateDesktopWindowTarget(host.Compositor, (nint)Handle.Value, isTopmost: false);
        _back = host.Compositor.CreateContainerVisual();
        _back.RelativeSizeAdjustment = Vector2.One;
        _backTarget.Root = _back;
    }

    public MonitorInfo Monitor => _monitor;

    /// <summary>Şeridi yeniden kurar. <paramref name="workArea"/>: monitörün çalışma alanı (ekran pikseli).</summary>
    public void SetApps(IReadOnlyList<StripApp> apps, CoreRect workArea)
    {
        if (_disposed) return;
        _apps = apps.Take(StageModel.MaxStrip).ToList();
        _work = workArea;
        Layout();
    }

    private void Layout()
    {
        Clear();
        if (_apps.Count == 0) { Hide(); return; }
        float s = Scale;
        var m = _monitor.Bounds;
        var area = new Box(_work.Left - m.Left, _work.Top - m.Top, _work.Right - _work.Left, _work.Bottom - _work.Top);
        var boxes = StageGeometry.Slots(area, _apps.Count, s);
        float pad = Pad * s;
        float top = boxes[0].Y - pad, bottom = boxes[^1].Y + boxes[^1].H + pad;
        float right = boxes[0].X + boxes[0].W + (CardShift * 2 + 4) * s + pad;
        var bounds = new RECT
        {
            left = m.Left, top = m.Top + (int)MathF.Floor(top),
            right = m.Left + (int)MathF.Ceiling(right), bottom = m.Top + (int)MathF.Ceiling(bottom),
        };
        SetBounds(bounds);
        float ox = 0, oy = MathF.Floor(top); // monitör → pencere
        var c = Host.Compositor;
        for (int i = 0; i < _apps.Count; i++)
        {
            var app = _apps[i];
            var b = boxes[i];
            var slot = new Slot { App = app, Area = new Box(b.X - ox, b.Y - oy, b.W, b.H) };
            // Arka kartlar önce kaydedilir: DWM sonra kaydedileni üstte çizer.
            var front = Register(app.Windows[0], out var src);
            slot.Front = StageGeometry.Fit(slot.Area, src.X, src.Y);
            for (int k = Math.Min(app.Windows.Count, 3) - 1; k >= 1; k--)
            {
                nint card = Register(app.Windows[k], out _);
                if (card == 0) continue;
                float f = MathF.Pow(CardScale, k);
                var fb = slot.Front;
                var cb = new Box(fb.X + fb.W - fb.W * f + CardShift * k * s, fb.Y - CardShift * k * s, fb.W * f, fb.H * f);
                Apply(card, cb, CardOpacity);
                slot.Thumbs.Add(card);
            }
            if (front != 0)
            {
                // Arka kartlardan sonra yeniden kaydet: önde çizilsin.
                DwmUnregisterThumbnail(front);
                front = Register(app.Windows[0], out _);
                Apply(front, slot.Front, 255);
                slot.Thumbs.Add(front);
            }

            var shadow = c.CreateSpriteVisual();
            shadow.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 24, 24, 28));
            shadow.Offset = new Vector3(slot.Front.X, slot.Front.Y, 0);
            shadow.Size = new Vector2(slot.Front.W, slot.Front.H);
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
            icon.Visual.Offset = new Vector3(MathF.Round(slot.Front.X - IconOut * s),
                MathF.Round(slot.Front.Y + slot.Front.H + IconOut * s - icon.SizeDip.Y * s), 0);
            Root.Children.InsertAtTop(icon.Visual);
            slot.Icon = icon;
            _slots.Add(slot);
        }
        Show();
        PlaceAboveDesktop();
    }

    private nint Register(nint source, out Vector2 sourceSize)
    {
        sourceSize = new Vector2(16, 10);
        if (DwmRegisterThumbnail(Handle, source, out nint th) != 0) return 0;
        if (DwmQueryThumbnailSourceSize(th, out var size) == 0 && size.cx > 0 && size.cy > 0)
            sourceSize = new Vector2(size.cx, size.cy);
        return th;
    }

    private static void Apply(nint thumb, Box b, byte opacity)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8, // hedef dikdörtgen, opaklık, görünür
            rcDestination = new RECT { left = (int)MathF.Round(b.X), top = (int)MathF.Round(b.Y), right = (int)MathF.Round(b.X + b.W), bottom = (int)MathF.Round(b.Y + b.H) },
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
        int l = Bounds.left + (int)MathF.Round(b.X), t = Bounds.top + (int)MathF.Round(b.Y);
        return new RECT { left = l, top = t, right = l + (int)MathF.Round(b.W), bottom = t + (int)MathF.Round(b.H) };
    }

    public bool ContainsScreenPoint(int x, int y) =>
        _slots.Count > 0 && x >= Bounds.left && x < Bounds.right && y >= Bounds.top && y < Bounds.bottom;

    /// <summary>
    /// Z sırasında masaüstü pencerelerinin (Progman, WorkerW: Wallpaper Engine) en üsttekinin hemen üstüne koyar:
    /// sıradan pencereler şeridi örter.
    /// </summary>
    public void PlaceAboveDesktop()
    {
        if (_slots.Count == 0) return;
        var z = WindowTracker.TopLevelZOrder();
        char* cls = stackalloc char[32];
        for (int i = 0; i < z.Count; i++)
        {
            int n = PInvoke.GetClassName((HWND)z[i], cls, 32);
            var name = new string(cls, 0, Math.Max(n, 0));
            if (name is not ("Progman" or "WorkerW")) continue;
            if (i == 0) return;
            nint above = z[i - 1];
            if (above == (nint)Handle.Value) return; // zaten yerinde
            PInvoke.SetWindowPos(Handle, (HWND)above, 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
            return;
        }
    }

    /// <summary>Fare sol kenarda: şerit sıradan pencerelerin üstüne çıkar (odak almadan).</summary>
    public void Raise()
    {
        if (_slots.Count == 0) return;
        PInvoke.SetWindowPos(Handle, HWND.Null /*HWND_TOP*/, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = false;
        if (msg != PInvoke.WM_LBUTTONUP || _disposed) return 0;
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

    protected override void OnDpiChanged(float scale) => Layout();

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
}
