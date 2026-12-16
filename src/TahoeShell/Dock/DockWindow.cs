using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace TahoeShell.Dock;

/// <summary>Stack: klasör yığını (İndirilenler); tıklama da içerik menüsünü açar.</summary>
internal enum DockKind { App, Separator, Trash, Stack }

/// <param name="Squircle">Windows ikonu: beyaz squircle kutuda.</param>
internal sealed record DockEntry(DockKind Kind, string Id, DockIcons.Source Icon, bool Squircle, bool Running, bool Pinned, string Label);

/// <summary>
/// Dock penceresi (1d taslağı): monitörün altında ortada cam hap, ikonlar alta hizalı, büyüme kosinüs eğrili. Fare
/// girince pencere yukarı büyür (büyümüş ikonlar sığsın), çıkınca küçülür. Tıklama, sağ tık ve sürükleme olay olarak
/// <see cref="DockController"/>'a gider.
/// </summary>
internal sealed unsafe partial class DockWindow : SurfaceWindow
{
    private const float ExtraWidth = 150, DragThreshold = 6, RemoveDistance = 60, BounceDip = 22;
    private const uint AppBarCallback = PInvoke.WM_USER + 7;
    private static readonly float MaxIcon = DockMetrics.Icon * DockMetrics.MaxScale;

    [LibraryImport("user32.dll")] private static partial nint SetCapture(nint hwnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ReleaseCapture();

    private sealed class Item : IDisposable
    {
        public required DockEntry Entry;
        public required ContainerVisual Wrapper, Holder;
        public IconVisual? Icon;
        public ShapeVisual? Squircle;
        public CompositionRoundedRectangleGeometry? SquircleGeo;
        public SpriteVisual? Dot, Line;
        public DockSlot Slot;

        public void Dispose()
        {
            Icon?.Dispose();
            Squircle?.Dispose();
            Dot?.Dispose();
            Line?.Dispose();
            Holder.Dispose();
            Wrapper.Dispose();
        }
    }

    private readonly MonitorInfo _monitor;
    private readonly GlassSurface _glass;
    private readonly List<Item> _items = [];
    private readonly AppBar _appBar;
    private bool _magnify, _autoHide, _hover, _trackingLeave, _fullscreenHidden, _autoHidden;
    private float? _mouseRest;
    /// <summary>
    /// İkonların çizildiği boyut (DIP): durağanken ikon boyutu (keskin, compositor ölçeklemez), fare girince en büyük
    /// boyut. Hep en büyükte çizip küçültmek pikselleştiriyordu.
    /// </summary>
    private float _render = DockMetrics.Icon;
    private float _pillLeft, _winW;
    private int _pressIndex = -1, _hoverIndex = -1;
    private Vector2 _pressPt;
    private bool _dragging, _dragRemove;
    private TrayTooltip? _label;
    private readonly Windows.System.DispatcherQueueTimer _hideTimer;

    public MonitorInfo Monitor => _monitor;

    public event Action<DockEntry>? Clicked;
    /// <summary>Sağ tık: öğe (boş alanda null) ve menü çapası (ekran, öğenin sol üstü).</summary>
    public event Action<DockEntry?, System.Drawing.Point>? ContextRequested;
    /// <summary>Sabitlenmiş öğe sürüklenip sabitlenmişler arasında yeni sıraya bırakıldı.</summary>
    public event Action<string, int>? Reordered;
    /// <summary>Öğe dock'un dışına sürüklenip bırakıldı (sabitlemeyi kaldır).</summary>
    public event Action<string>? DraggedOut;

    public DockWindow(ShellHost host, MonitorInfo monitor, bool magnify, bool autoHide)
        : base(host, InitialRect(monitor))
    {
        _monitor = monitor;
        _magnify = magnify;
        _autoHide = autoHide;
        // Tüm içerik pencerenin ALT kenarına sabitli bir kapta: pencere yukarı büyüyüp küçülürken (büyütme),
        // yeni boyut ile yeni konumlar aynı karede uygulanmasa bile dock yerinde kalır, zıplamaz.
        _content = host.Compositor.CreateContainerVisual();
        _content.RelativeOffsetAdjustment = new Vector3(0, 1, 0);
        Root.Children.InsertAtTop(_content);
        _glass = new GlassSurface(host, new GlassShape.RoundedRect(DockMetrics.Radius));
        _content.Children.InsertAtTop(_glass.Visual);
        _appBar = new AppBar(Handle, AppBarCallback);
        _appBar.PositionChanged += _ => Place();
        _hideTimer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(500);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) =>
        {
            if (!_autoHide || _hover || _pressIndex >= 0) return;
            // İmleç hâlâ alt kenarda (dock'un yanında) duruyorsa inme: yoksa yoklama hemen geri çıkarır, dock yanıp söner.
            if (CursorAtBottomEdge()) { _hideTimer.Start(); return; }
            SetAutoHidden(true);
        };
        host.ThemeChanged += Recolor;
        _autoHidden = autoHide;
        Place();
        if (!autoHide) Show();
        Reserve();
    }

    private static RECT InitialRect(MonitorInfo m) => new()
    {
        left = m.Bounds.Left, top = m.Bounds.Bottom - 1, right = m.Bounds.Left + 1, bottom = m.Bounds.Bottom,
    };

    private float RestHeight => DockMetrics.Height + DockMetrics.BottomGap;
    private float HoverHeight => MaxIcon + 2 * DockMetrics.PadY + DockMetrics.BottomGap + 4;
    /// <summary>
    /// Pencerenin şu anki yüksekliği (DIP). Fare çıkınca büyütme yumuşakça sönerken pencere hâlâ uzundur; yerleşim
    /// bayrağa değil pencerenin gerçek durumuna bakar (yoksa dock o sürede yukarı kayıyordu).
    /// </summary>
    private float WinH => _tall ? HoverHeight : RestHeight;
    private bool _tall;
    private readonly Windows.UI.Composition.ContainerVisual _content;

    private void Reserve()
    {
        if (_autoHide || _fullscreenHidden) _appBar.Release();
        else _appBar.Reserve(_monitor.Bounds, (int)MathF.Round(RestHeight * Scale), bottom: true);
    }

    /// <summary>Tanı: yeri bırakıp yeniden ister.</summary>
    public void ResetReservation()
    {
        _appBar.Release();
        Reserve();
    }

    public bool Magnify { get => _magnify; set { _magnify = value; Layout(); } }

    public bool AutoHide
    {
        get => _autoHide;
        set
        {
            _autoHide = value;
            Reserve();
            SetAutoHidden(value && !_hover);
        }
    }

    // ---- Öğeler ----

    public void SetItems(IReadOnlyList<DockEntry> entries)
    {
        var old = _items.ToDictionary(i => (i.Entry.Kind, i.Entry.Id));
        var next = new List<Item>();
        foreach (var e in entries)
        {
            if (old.Remove((e.Kind, e.Id), out var it) && it.Entry.Icon == e.Icon && it.Entry.Squircle == e.Squircle)
            {
                it.Entry = e;
                next.Add(it);
                continue;
            }
            if (it != null) { _content.Children.Remove(it.Wrapper); it.Dispose(); }
            var created = Create(e);
            // Yeni ikon (uygulama açıldı) bir anda belirmesin: 220 ms'de solarak ve hafif büyüyerek gelir.
            // İlk kurulumda (dock boşken) animasyon yok.
            if (_items.Count > 0) FadeIn(created.Wrapper);
            next.Add(created);
        }
        foreach (var it in old.Values) { _content.Children.Remove(it.Wrapper); it.Dispose(); }
        _items.Clear();
        _items.AddRange(next);
        foreach (var it in _items) if (it.Wrapper.Parent is null) _content.Children.InsertAtTop(it.Wrapper);
        Recolor();
        Place();
    }

    private void FadeIn(Windows.UI.Composition.Visual v)
    {
        var c = Host.Compositor;
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(0, 0);
        opacity.InsertKeyFrame(1, 1, c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0f), new Vector2(0.2f, 1f)));
        opacity.Duration = TimeSpan.FromMilliseconds(220);
        v.StartAnimation("Opacity", opacity);
    }

    private Item Create(DockEntry e)
    {
        var c = Host.Compositor;
        var it = new Item { Entry = e, Wrapper = c.CreateContainerVisual(), Holder = c.CreateContainerVisual() };
        it.Wrapper.Children.InsertAtTop(it.Holder);
        if (e.Kind == DockKind.Separator)
        {
            it.Line = c.CreateSpriteVisual();
            it.Wrapper.Children.InsertAtTop(it.Line);
            return it;
        }
        float s = Scale;
        if (e.Squircle)
        {
            it.SquircleGeo = c.CreateRoundedRectangleGeometry();
            var shape = c.CreateSpriteShape(it.SquircleGeo);
            shape.FillBrush = c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255));
            it.Squircle = c.CreateShapeVisual();
            it.Squircle.Shapes.Add(shape);
            it.Holder.Children.InsertAtTop(it.Squircle);
        }
        float iconDip = IconDip(e, _render);
        if (e.Icon.File is { } f) it.Icon = new IconVisual(Host, f, new Vector2(iconDip));
        else if (e.Icon.HIcon != 0) it.Icon = new IconVisual(Host, e.Icon.HIcon, new Vector2(iconDip));
        if (it.Icon != null)
        {
            it.Icon.Scale = s;
            it.Holder.Children.InsertAtTop(it.Icon.Visual);
        }
        SizeItem(it);
        it.Dot = c.CreateSpriteVisual();
        it.Wrapper.Children.InsertAtTop(it.Dot);
        return it;
    }

    private static float IconDip(DockEntry e, float tile) =>
        e.Squircle ? tile * DockMetrics.SquircleIconRatio
        : e.Icon.File is null ? tile * DockMetrics.BareIconRatio // Windows ikonu: kendi kenar boşluğu az
        : tile * DockMetrics.FileIconRatio; // Tahoe resmi: saydam kenarı yuvanın dışına taşar, kutu büyür

    /// <summary>Öğeyi geçerli çizim boyutuna göre kurar (ikon o boyutta yeniden çizilir).</summary>
    private void SizeItem(Item it)
    {
        if (it.Entry.Kind == DockKind.Separator) return;
        float s = Scale, tile = _render * s;
        it.Holder.Size = new Vector2(tile);
        if (it.SquircleGeo != null && it.Squircle != null)
        {
            it.SquircleGeo.Size = new Vector2(tile);
            it.SquircleGeo.CornerRadius = new Vector2(tile * DockMetrics.SquircleRadiusRatio);
            it.Squircle.Size = new Vector2(tile);
        }
        if (it.Icon != null)
        {
            float iconDip = IconDip(it.Entry, _render);
            it.Icon.Size = new Vector2(iconDip);
            float inset = MathF.Round((_render - iconDip) / 2 * s);
            it.Icon.Visual.Offset = new Vector3(inset, inset, 0);
        }
    }

    private void SetRender(float tile)
    {
        if (_render == tile) return;
        _render = tile;
        foreach (var it in _items) SizeItem(it);
    }

    private void Recolor()
    {
        var style = Themes.For(Host.Theme);
        var c = Host.Compositor;
        bool dark = Host.Theme == ThemeMode.Dark;
        foreach (var it in _items)
        {
            if (it.Line != null) it.Line.Brush = c.CreateColorBrush(dark ? Windows.UI.Color.FromArgb(71, 255, 255, 255) : Windows.UI.Color.FromArgb(38, 0, 0, 0));
            if (it.Dot != null)
            {
                it.Dot.Brush = c.CreateColorBrush(style.Text.ToColor());
                it.Dot.IsVisible = it.Entry.Running;
                it.Dot.Clip ??= c.CreateGeometricClip(Ellipse(c));
            }
        }
    }

    private CompositionEllipseGeometry Ellipse(Compositor c)
    {
        var g = c.CreateEllipseGeometry();
        float r = DockMetrics.Dot / 2 * Scale;
        g.Center = new Vector2(r);
        g.Radius = new Vector2(r);
        return g;
    }

    // ---- Yerleşim ----

    private DockLayoutResult Arrange(float? mouseRest) =>
        DockLayout.Arrange(_items.Select(i => i.Entry.Kind == DockKind.Separator).ToList(), mouseRest, _magnify, _amount);

    // ---- Büyütmenin yumuşak girişi/çıkışı (macOS: büyüme bir anda değil ~0,15 sn'de gelir ve gider) ----

    private const float GrowMs = 140, ShrinkMs = 200;
    private float _amount, _amountFrom, _amountTarget;
    private long _amountStart;
    private Windows.System.DispatcherQueueTimer? _amountTimer;

    private void AnimateAmount(float target)
    {
        if (!_magnify) { _amount = target; return; }
        _amountFrom = _amount;
        _amountTarget = target;
        _amountStart = Environment.TickCount64;
        if (_amountTimer is null)
        {
            _amountTimer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
            _amountTimer.Interval = TimeSpan.FromMilliseconds(8);
            _amountTimer.Tick += (_, _) =>
            {
                try { StepAmount(); }
                catch (Exception e) { Host.LogError(e); _amountTimer?.Stop(); }
            };
        }
        _amountTimer.Start();
    }

    private void StepAmount()
    {
        float dur = _amountTarget > _amountFrom ? GrowMs : ShrinkMs;
        float t = Math.Min(1, (Environment.TickCount64 - _amountStart) / dur);
        float e = 1 - MathF.Pow(1 - t, 3); // ease-out
        _amount = _amountFrom + (_amountTarget - _amountFrom) * e;
        if (t >= 1)
        {
            _amount = _amountTarget;
            _amountTimer?.Stop();
            if (_amountTarget == 0 && !_hover) FinishLeave();
            else Layout();
            return;
        }
        Layout();
    }

    /// <summary>Pencereyi monitörün altına, geçerli yüksekliğe göre yerleştirir.</summary>
    private void Place()
    {
        if (_fullscreenHidden) return;
        float s = Scale;
        _tall = _hover || _dragging || _amount > 0.001f;
        _winW = Arrange(null).Width + ExtraWidth;
        int w = (int)MathF.Ceiling(_winW * s), h = (int)MathF.Ceiling(WinH * s);
        var b = _monitor.Bounds;
        int left = b.Left + (b.Width - w) / 2;
        SetBounds(new RECT { left = left, top = b.Bottom - h, right = left + w, bottom = b.Bottom });
        Layout();
    }

    private void Layout()
    {
        float s = Scale, winH = WinH;
        _content.Offset = new Vector3(0, -MathF.Ceiling(winH * s), 0); // alt kenara göre
        var rest = Arrange(null);
        var cur = Arrange(_mouseRest);
        _pillLeft = (_winW - cur.Width) / 2;
        float pillTop = winH - DockMetrics.BottomGap - DockMetrics.Height;
        float iconsBottom = winH - DockMetrics.BottomGap - DockMetrics.PadY;
        _glass.SizeDip = new Vector2(cur.Width, DockMetrics.Height);
        _glass.Scale = s;
        _glass.Visual.Offset = new Vector3(MathF.Round(_pillLeft * s), MathF.Round(pillTop * s), 0);
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            var slot = it.Slot = cur.Slots[i];
            float x = _pillLeft + slot.X;
            if (it.Line != null)
            {
                it.Line.Size = new Vector2(MathF.Max(1, s), DockMetrics.SeparatorHeight * s);
                it.Line.Offset = new Vector3(MathF.Round(x * s), MathF.Round((pillTop + (DockMetrics.Height - DockMetrics.SeparatorHeight) / 2) * s), 0);
                continue;
            }
            if (_dragging && i == _pressIndex) continue; // sürüklenen öğe fareyi izler
            it.Holder.Scale = new Vector3(slot.Size / _render, slot.Size / _render, 1);
            it.Holder.Offset = new Vector3(MathF.Round(x * s), MathF.Round((iconsBottom - slot.Size) * s), 0);
            it.Holder.Opacity = 1;
            if (it.Dot != null)
            {
                it.Dot.Size = new Vector2(DockMetrics.Dot * s);
                // Tahoe videosu: nokta merkezi alt iç boşluğun üçte ikisinde (ikon altından 8,5 DIP).
                it.Dot.Offset = new Vector3(MathF.Round((x + slot.Size / 2 - DockMetrics.Dot / 2) * s),
                    MathF.Round((iconsBottom + DockMetrics.PadY * 0.66f - DockMetrics.Dot / 2) * s), 0);
            }
        }
        _ = rest;
    }

    private int HitIndex(Vector2 dip)
    {
        float iconsBottom = WinH - DockMetrics.BottomGap - DockMetrics.PadY;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.Entry.Kind == DockKind.Separator) continue;
            float x = _pillLeft + it.Slot.X;
            if (dip.X >= x - DockMetrics.Gap / 2 && dip.X < x + it.Slot.Size + DockMetrics.Gap / 2
                && dip.Y >= iconsBottom - it.Slot.Size && dip.Y <= iconsBottom + DockMetrics.PadY) return i;
        }
        return -1;
    }

    private bool InsidePill(Vector2 dip)
    {
        var cur = Arrange(_mouseRest);
        float maxSize = cur.Slots.Count == 0 ? DockMetrics.Icon : cur.Slots.Max(s => s.Size);
        float iconsBottom = WinH - DockMetrics.BottomGap - DockMetrics.PadY;
        float top = MathF.Min(WinH - DockMetrics.BottomGap - DockMetrics.Height, iconsBottom - maxSize);
        return dip.X >= _pillLeft && dip.X <= _pillLeft + cur.Width && dip.Y >= top;
    }

    // ---- Fare ----

    private Vector2 Dip(LPARAM l) => new((short)(l.Value & 0xFFFF) / Scale, (short)((l.Value >> 16) & 0xFFFF) / Scale);

    private float MouseRest(float xDip) => xDip - (_winW - Arrange(null).Width) / 2;

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        switch (msg)
        {
            case AppBarCallback:
                _appBar.HandleCallback(w, l);
                return 0;

            case PInvoke.WM_MOUSEMOVE:
            {
                TrackLeave();
                var p = Dip(l);
                if (_pressIndex >= 0) { OnDrag(p); return 0; }
                if (!InsidePill(p) && _hover) { Leave(); return 0; }
                if (!_hover)
                {
                    if (!InsidePill(p)) return 0;
                    _hover = true;
                    _hideTimer.Stop();
                    if (_magnify) SetRender(MaxIcon); // büyüyen ikonlar en büyük boyutta çizilir
                    float oldH = RestHeight;
                    Place();
                    p.Y += WinH - oldH; // pencere yukarı büyüdü: istemci y kaydı
                    AnimateAmount(1);
                }
                _mouseRest = MouseRest(p.X);
                Layout();
                SetHoverIndex(HitIndex(p));
                return 0;
            }

            case PInvoke.WM_MOUSELEAVE:
                _trackingLeave = false;
                if (_pressIndex < 0) Leave();
                return 0;

            case PInvoke.WM_LBUTTONDOWN:
            {
                var p = Dip(l);
                _pressIndex = HitIndex(p);
                _pressPt = p;
                if (_pressIndex >= 0) SetCapture((nint)Handle.Value);
                return 0;
            }

            case PInvoke.WM_LBUTTONUP:
                OnRelease(Dip(l));
                return 0;

            case PInvoke.WM_RBUTTONUP:
            {
                var p = Dip(l);
                int i = HitIndex(p);
                HideLabel();
                var entry = i >= 0 ? _items[i].Entry : null;
                ContextRequested?.Invoke(entry, AnchorFor(i, p));
                return 0;
            }
        }
        handled = false;
        return 0;
    }

    private System.Drawing.Point AnchorFor(int index, Vector2 p)
    {
        float s = Scale;
        float iconsBottom = WinH - DockMetrics.BottomGap - DockMetrics.PadY;
        if (index < 0)
            return new System.Drawing.Point(Bounds.left + (int)(p.X * s), Bounds.top + (int)((WinH - DockMetrics.BottomGap - DockMetrics.Height) * s));
        var slot = _items[index].Slot;
        return new System.Drawing.Point(Bounds.left + (int)((_pillLeft + slot.X) * s), Bounds.top + (int)((iconsBottom - slot.Size) * s));
    }

    private void TrackLeave()
    {
        if (_trackingLeave) return;
        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
        PInvoke.TrackMouseEvent(ref tme);
        _trackingLeave = true;
    }

    private void Leave()
    {
        HideLabel();
        if (!_hover) return;
        _hover = false;
        // İkonlar son fare konumunda yumuşakça küçülür; bitince durağan düzene geçilir.
        if (_magnify && _amount > 0) { AnimateAmount(0); return; }
        FinishLeave();
    }

    private void FinishLeave()
    {
        _amount = 0;
        _mouseRest = null;
        SetRender(DockMetrics.Icon); // durağan: tam boyutta, keskin
        Place();
        if (_autoHide) _hideTimer.Start();
    }

    private void SetHoverIndex(int i)
    {
        if (i == _hoverIndex && _label != null) return;
        HideLabel();
        _hoverIndex = i;
        if (i < 0 || Menus.MenuWindow.IsOpen) return; // sağ tık menüsü açıkken etiket menünün üstüne binmesin
        var it = _items[i];
        float s = Scale;
        float iconsBottom = WinH - DockMetrics.BottomGap - DockMetrics.PadY;
        var anchor = new System.Drawing.Point(Bounds.left + (int)((_pillLeft + it.Slot.X + it.Slot.Size / 2) * s),
            Bounds.top + (int)((iconsBottom - it.Slot.Size - DockMetrics.LabelGap) * s));
        var b = _monitor.Bounds;
        _label = new TrayTooltip(Host, it.Entry.Label, anchor, new RECT { left = b.Left, top = b.Top, right = b.Right, bottom = b.Bottom }, above: true);
    }

    private void HideLabel()
    {
        _hoverIndex = -1;
        _label?.Dispose();
        _label = null;
    }

    private void OnDrag(Vector2 p)
    {
        var it = _items[_pressIndex];
        if (!_dragging)
        {
            if (Vector2.Distance(p, _pressPt) < DragThreshold || it.Entry.Kind != DockKind.App || it.Entry.Id == DockIconNames.AppsId) return;
            _dragging = true;
            HideLabel();
        }
        // Büyütme sürüklerken de imleci izlesin: yoksa basılan yerde kalır, genişleyen dock diğer ikonları kaydırır ve
        // bırakılan sıra (PinnedInsertIndex, büyümüş konumlara bakar) ekranda görünenden bir kayar.
        _mouseRest = MouseRest(p.X);
        Layout();
        float s = Scale, size = DockMetrics.Icon;
        float pillTop = WinH - DockMetrics.BottomGap - DockMetrics.Height;
        _dragRemove = it.Entry.Pinned && p.Y < pillTop - RemoveDistance;
        it.Holder.Scale = new Vector3(size / _render, size / _render, 1);
        it.Holder.Offset = new Vector3(MathF.Round((p.X - size / 2) * s), MathF.Round((p.Y - size / 2) * s), 0);
        it.Holder.Opacity = _dragRemove ? 0.35f : 0.75f;
        if (it.Dot != null) it.Dot.IsVisible = false;
    }

    private void OnRelease(Vector2 p)
    {
        ReleaseCapture();
        int index = _pressIndex;
        _pressIndex = -1;
        if (index < 0) return;
        var entry = _items[index].Entry;
        if (_dragging)
        {
            _dragging = false;
            if (_dragRemove) DraggedOut?.Invoke(entry.Id);
            else if (entry.Pinned) Reordered?.Invoke(entry.Id, PinnedInsertIndex(p.X, entry.Id));
            else if (PinnedInsertIndex(p.X, entry.Id) is int at && at < _items.Count(i => i.Entry.Pinned))
                Reordered?.Invoke(entry.Id, at); // çalışan uygulama sabitlenmişlerin arasına bırakıldı: sabitle (macOS gibi)
            _dragRemove = false;
            Recolor();
            Layout();
            return;
        }
        if (HitIndex(p) == index)
        {
            HideLabel();
            if (entry.Kind == DockKind.Stack) ContextRequested?.Invoke(entry, AnchorFor(index, p));
            else Clicked?.Invoke(entry);
        }
    }

    /// <summary>Bırakılan x'e göre sabitlenmişler arasındaki yeni sıra (sürüklenen hariç sayılır).</summary>
    private int PinnedInsertIndex(float xDip, string id)
    {
        int index = 0;
        foreach (var it in _items)
        {
            if (!it.Entry.Pinned || it.Entry.Id == id) continue;
            if (xDip > _pillLeft + it.Slot.X + it.Slot.Size / 2) index++;
        }
        return index;
    }

    // ---- Zıplama, gizleme ----

    public void Bounce(string id)
    {
        var it = _items.FirstOrDefault(i => i.Entry.Id == id && i.Entry.Kind == DockKind.App);
        if (it is null) return;
        var c = Host.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        float up = -BounceDip * Scale;
        a.InsertKeyFrame(0, 0);
        a.InsertKeyFrame(0.45f, up, c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.7f), new Vector2(0.4f, 1)));
        a.InsertKeyFrame(1, 0, c.CreateCubicBezierEasingFunction(new Vector2(0.6f, 0), new Vector2(0.8f, 0.4f)));
        a.Duration = TimeSpan.FromMilliseconds(560);
        a.IterationBehavior = AnimationIterationBehavior.Count;
        a.IterationCount = 2;
        it.Wrapper.StartAnimation("Offset.Y", a);
    }

    /// <summary>Otomatik gizle: alt kenara gelindi.</summary>
    public void RevealIfHidden()
    {
        if (!_autoHidden || _fullscreenHidden) return;
        _hideTimer.Stop();
        SetAutoHidden(false);
        _hideTimer.Start(); // fare dock'a girmezse yeniden iner
    }

    private void SetAutoHidden(bool hidden)
    {
        if (_fullscreenHidden) return;
        _autoHidden = hidden;
        if (hidden) { HideLabel(); Hide(); return; }
        Place();
        Show();
        var c = Host.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, RestHeight * Scale);
        a.InsertKeyFrame(1, 0);
        a.Duration = TimeSpan.FromMilliseconds(220);
        Root.StartAnimation("Offset.Y", a);
    }

    /// <summary>Ayrılan yer çalışma alanına yansımadıysa yeniden kaydolur (bkz. AppBar.EnsureApplied).</summary>
    public void EnsureReserved()
    {
        if (!_autoHide && !_fullscreenHidden) _appBar.EnsureApplied();
    }

    public void SetFullscreenHidden(bool hidden)
    {
        if (hidden == _fullscreenHidden) return;
        _fullscreenHidden = hidden;
        Hosting.FsTrace.Write($"dock@{_monitor.Bounds.Left},{_monitor.Bounds.Top} tam ekran gizli={hidden}");
        if (hidden)
        {
            HideLabel();
            Hide();
            _appBar.Release();
            return;
        }
        if (!_autoHide)
        {
            Place();
            Show();
            // Görünür olduktan sonra: gizli/yerinde olmayan pencerenin ayırdığı yeri Explorer uygulamıyordu (açılışta
            // dock'un yeri 16 sn çalışma alanına yansımadı; pencere yerleşip görününce ayrılan yer hemen yansıdı).
            Reserve();
        }
        // Tam ekrana girerken dock açıksa gizleme zamanlayıcısı SetAutoHidden'da boşa düşer ve _autoHidden false kalırdı;
        // o zaman RevealIfHidden hiç çalışmaz, dock bir daha görünmezdi. Pencere gizli: durumu da öyle yaz.
        else { _autoHidden = true; _hideTimer.Stop(); }
    }

    private bool CursorAtBottomEdge()
    {
        System.Drawing.Point pt;
        if (!GetCursorPos(&pt)) return false;
        var b = _monitor.Bounds;
        return pt.X >= b.Left && pt.X < b.Right && pt.Y >= b.Bottom - 2 && pt.Y < b.Bottom;
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetCursorPos(System.Drawing.Point* p);

    public override void Dispose()
    {
        _hideTimer.Stop();
        _amountTimer?.Stop();
        Host.ThemeChanged -= Recolor;
        HideLabel();
        _appBar.Dispose();
        foreach (var it in _items) it.Dispose();
        _items.Clear();
        _glass.Dispose();
        base.Dispose();
    }
}
