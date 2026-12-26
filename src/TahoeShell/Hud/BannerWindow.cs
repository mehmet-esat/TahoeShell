using System.Numerics;
using TahoeShell.Core.Notifications;
using TahoeShell.Core.Phone;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Panels;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace TahoeShell.Hud;

/// <summary>
/// Bir monitörün balonları alt alta: yenisi üste sağdan girer, ötekiler aşağı kayar. Aynı uygulamanın yenisi eskisinin
/// yerine geçer ve kartın altından ikinci bir kart görünür. Son balon gidince pencere kapanır.
/// </summary>
internal sealed class BannerWindow : SurfaceWindow
{
    private const float Width = NotificationCenterWindow.Width, Margin = 30, EdgeGap = 16, TopGap = 8, Gap = 6.5f;
    private const int StayMs = 5000, StayAfterHoverMs = 2500, MoveMs = 380, LeaveMs = 260;

    private sealed class Slot(string group, ContainerVisual visual)
    {
        public string Group { get; } = group;
        public ContainerVisual Visual { get; } = visual;
        public required PanelElement Card { get; set; }
        public StackedCard? Under { get; set; }
        public Windows.System.DispatcherQueueTimer? Stay { get; set; }
        /// <summary>Gösterdiği bildirim ve tıklanınca yapılacak iş; aramada yok.</summary>
        public NotificationItem? Item { get; set; }
        public Action? Open { get; set; }
        public float Y { get; set; } = float.NaN;
        public float Height => Card.HeightDip + (Under is null ? 0 : StackedCard.Peek);
    }

    private readonly BannerStack _stack = new();
    private readonly Dictionary<string, Slot> _slots = [];
    private readonly HashSet<Slot> _leaving = [];
    private Slot? _hover, _pressed;
    private bool _disposed, _trackingLeave;

    public MonitorInfo Monitor { get; }

    /// <summary>Son balon da gidiyor; bu pencereye yenisi eklenmemeli.</summary>
    public event Action? Closed;

    public BannerWindow(ShellHost host, MonitorInfo monitor, int barBottomPx) : base(host, Place(monitor, barBottomPx), activatable: false)
    {
        Monitor = monitor;
        Show();
    }

    public void Show(NotificationItem n, Action open)
    {
        var slot = Put(n.Group, NewCard(n, open));
        (slot.Item, slot.Open) = (n, open);
        slot.Stay ??= NewTimer(slot);
        Restart(slot, StayMs);
    }

    private NotificationCard NewCard(NotificationItem n, Action open) =>
        new(Host, n, open: () => { open(); Close(n.Group); }, dismiss: () => Close(n.Group), banner: true);

    /// <summary>Telefondaki uygulamanın simgesi ilk bildiriminden biraz sonra gelir; gelince kart yerinde yenilenir.</summary>
    public void FillIcons(IEnumerable<NotificationItem> items)
    {
        foreach (var slot in _slots.Values.Where(s => s.Item is { PhoneKey: not null, Logo: null } && s != _pressed))
            if (items.FirstOrDefault(i => i.PhoneKey == slot.Item!.PhoneKey) is { Logo: not null } n)
            {
                slot.Item = n;
                SetCard(slot, NewCard(n, slot.Open!));
                Arrange();
            }
    }

    /// <summary>Aramayı gösterir; kartı zaten açıksa yerinde yeniler.</summary>
    public void Show(PhoneCall call, Action<bool> act)
    {
        var card = new CallCard(Host, call, act);
        if (_slots.TryGetValue(CallGroup(call.Key), out var slot))
        {
            SetCard(slot, card);
            Arrange();
        }
        else Put(CallGroup(call.Key), card, sticky: true);
    }

    public void EndCall(string key) => Close(CallGroup(key));

    /// <summary>Telefonda artık olmayan bildirimlerin balonlarını kapatır.</summary>
    public void CloseMissing(IEnumerable<string> phoneKeys)
    {
        var gone = _slots.Values.Where(s => s.Item?.PhoneKey != null).ToList();
        if (gone.Count == 0) return;
        var known = phoneKeys.ToHashSet();
        foreach (var s in gone)
            if (!known.Contains(s.Item!.PhoneKey!)) Close(s.Group);
    }

    public void CloseAll()
    {
        foreach (string group in _slots.Keys.ToList()) Close(group);
    }

    private static string CallGroup(string key) => "call:" + key;

    private Slot Put(string group, PanelElement card, bool sticky = false)
    {
        foreach (string dropped in _stack.Add(group, sticky)) Leave(dropped);
        if (!_slots.TryGetValue(group, out var slot))
        {
            slot = new Slot(group, Host.Compositor.CreateContainerVisual()) { Card = card };
            _slots[group] = slot;
            Root.Children.InsertAtTop(slot.Visual);
        }
        if (slot.Under is null && _stack.Slots.First(s => s.Group == group).Count > 1)
        {
            slot.Under = new StackedCard(Host);
            slot.Visual.Children.InsertAtBottom(slot.Under.Visual);
        }
        SetCard(slot, card);
        Arrange();
        return slot;
    }

    private void SetCard(Slot slot, PanelElement card)
    {
        card.Layout(Width, Scale);
        if (slot.Card != card)
        {
            slot.Visual.Children.Remove(slot.Card.Visual);
            slot.Card.Dispose();
            slot.Card = card;
        }
        slot.Visual.Children.InsertAtTop(card.Visual);
        slot.Under?.Layout(card.HeightDip, Scale);
        if (_hover == slot) card.OnHover(true);
    }

    /// <summary>Kartları sırasına göre yerleştirir; yeni gelen sağdan girer, yeri değişen oraya kayar.</summary>
    private void Arrange()
    {
        float y = 0;
        foreach (var s in _stack.Slots)
        {
            var slot = _slots[s.Group];
            if (slot.Y != y)
            {
                bool fresh = float.IsNaN(slot.Y);
                slot.Y = y;
                float target = Px(Margin + y);
                if (fresh)
                {
                    slot.Visual.Offset = new Vector3(Px(Margin), target, 0);
                    Animate(slot.Visual, "Offset.X", Px(Margin), MoveMs, from: Px(Margin + Width + Margin));
                    Animate(slot.Visual, "Opacity", 1, 200, from: 0);
                }
                else Animate(slot.Visual, "Offset.Y", target, MoveMs);
            }
            y += slot.Height + Gap;
        }
        // Büyürken hemen, küçülürken hareket bitince: kayan kart kesilmesin.
        float height = Math.Max(0, y - Gap);
        if (HeightPx(height) >= Bounds.bottom - Bounds.top) Resize(height);
        else Host.After(TimeSpan.FromMilliseconds(MoveMs), () => { if (!_disposed) Resize(Total()); });
    }

    private float Total() => _slots.Count == 0 ? 0 : _slots.Values.Max(s => s.Y + s.Height);
    private int HeightPx(float content) => (int)MathF.Ceiling((content + 2 * Margin) * Scale);
    private float Px(float dip) => MathF.Round(dip * Scale);

    private void Resize(float content)
    {
        var b = Bounds;
        SetBounds(new RECT { left = b.left, top = b.top, right = b.right, bottom = b.top + HeightPx(content) });
    }

    private void Animate(Visual v, string property, float to, int ms, float? from = null)
    {
        var c = Host.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0, f);
        a.InsertKeyFrame(1, to, c.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f)));
        a.Duration = TimeSpan.FromMilliseconds(ms);
        v.StartAnimation(property, a);
    }

    private Windows.System.DispatcherQueueTimer NewTimer(Slot slot)
    {
        var t = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        t.IsRepeating = false;
        t.Tick += (_, _) => { if (_hover != slot) Close(slot.Group); };
        return t;
    }

    private static void Restart(Slot slot, int ms)
    {
        if (slot.Stay is not { } t) return;
        t.Stop();
        t.Interval = TimeSpan.FromMilliseconds(ms);
        t.Start();
    }

    private void Close(string group)
    {
        if (_disposed || !_stack.Remove(group)) return;
        Leave(group);
        if (_slots.Count > 0) Arrange();
        else Closed?.Invoke();
    }

    /// <summary>Kart sağa kayarak gider; sonuncusuysa pencere de kapanır.</summary>
    private void Leave(string group)
    {
        if (!_slots.Remove(group, out var slot)) return;
        slot.Stay?.Stop();
        if (_hover == slot) _hover = null;
        if (_pressed == slot) _pressed = null;
        _leaving.Add(slot);
        var c = Host.Compositor;
        var slide = c.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(1, Px(Margin + Width + Margin), c.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0f), new Vector2(0.9f, 0.6f)));
        slide.Duration = TimeSpan.FromMilliseconds(LeaveMs);
        slot.Visual.StartAnimation("Offset.X", slide);
        Host.After(TimeSpan.FromMilliseconds(LeaveMs + 20), () =>
        {
            if (_disposed) return;
            _leaving.Remove(slot);
            Free(slot);
            if (_slots.Count == 0 && _leaving.Count == 0) Dispose();
        });
    }

    private void Free(Slot slot)
    {
        Root.Children.Remove(slot.Visual);
        slot.Card.Dispose();
        slot.Under?.Dispose();
        slot.Visual.Dispose();
    }

    private static RECT Place(MonitorInfo m, int barBottomPx)
    {
        float s = m.Scale;
        int w = (int)MathF.Ceiling((Width + 2 * Margin) * s);
        int right = m.Bounds.Right - (int)(EdgeGap * s) + (int)(Margin * s);
        int top = barBottomPx + (int)(TopGap * s) - (int)(Margin * s);
        return new RECT { left = right - w, top = top, right = right, bottom = top + (int)(2 * Margin * s) };
    }

    private Vector2 Local(LPARAM l) =>
        new Vector2((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF)) / Scale - new Vector2(Margin);

    private Slot? At(Vector2 p) => p.X < 0 || p.X >= Width ? null
        : _slots.Values.FirstOrDefault(s => p.Y >= s.Y && p.Y < s.Y + s.Card.HeightDip);

    private void HoverTo(Slot? slot)
    {
        if (_hover == slot) return;
        if (_hover is { } old)
        {
            old.Card.OnHover(false);
            Restart(old, StayAfterHoverMs); // macOS: fare ayrılınca kısa süre sonra gider
        }
        _hover = slot;
        slot?.Card.OnHover(true);
    }

    protected override unsafe nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        if (_disposed) { handled = false; return 0; }
        try
        {
            switch (msg)
            {
                case PInvoke.WM_NCHITTEST:
                {
                    // Kartların dışı (gölge payı) tıklamayı alttaki pencereye geçirir.
                    var pt = new Vector2((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF));
                    return At((pt - new Vector2(Bounds.left, Bounds.top)) / Scale - new Vector2(Margin)) != null ? 1 /*HTCLIENT*/ : -1 /*HTTRANSPARENT*/;
                }
                case PInvoke.WM_MOUSEMOVE:
                    if (!_trackingLeave)
                    {
                        var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
                        PInvoke.TrackMouseEvent(ref tme);
                        _trackingLeave = true;
                    }
                    HoverTo(At(Local(l)));
                    return 0;
                case PInvoke.WM_MOUSELEAVE:
                    _trackingLeave = false;
                    HoverTo(null);
                    return 0;
                case PInvoke.WM_LBUTTONDOWN:
                {
                    var p = Local(l);
                    _pressed = At(p);
                    _pressed?.Card.OnPress(p - new Vector2(0, _pressed.Y));
                    return 0;
                }
                case PInvoke.WM_LBUTTONUP:
                    if (_pressed is { } slot)
                    {
                        _pressed = null;
                        var p = Local(l);
                        slot.Card.OnRelease(p - new Vector2(0, slot.Y), At(p) == slot);
                    }
                    return 0;
            }
        }
        catch (Exception e) { Host.LogError(e); }
        handled = false;
        return 0;
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var s in _slots.Values.Concat(_leaving))
        {
            s.Stay?.Stop();
            Free(s);
        }
        base.Dispose();
    }
}

/// <summary>Üst üste binen bildirimlerde kartın altından görünen ikinci kartın alt kenarı.</summary>
internal sealed class StackedCard : IDisposable
{
    /// <summary>Kartın altından görünen kısım.</summary>
    public const float Peek = 8;

    private const float Inset = 13, Height = 48;
    private readonly GlassSurface _glass;
    private readonly InsetClip _clip;

    public ContainerVisual Visual { get; }

    public StackedCard(ShellHost host)
    {
        Visual = host.Compositor.CreateContainerVisual();
        _glass = new GlassSurface(host, new GlassShape.RoundedRect(CardMetrics.Radius));
        Visual.Children.InsertAtTop(_glass.Visual);
        _clip = host.Compositor.CreateInsetClip();
        Visual.Clip = _clip;
    }

    public void Layout(float cardHeight, float scale)
    {
        var size = new Vector2(NotificationCenterWindow.Width - 2 * Inset, Height);
        _glass.SizeDip = size;
        _glass.Scale = scale;
        Visual.Size = size * scale;
        Visual.Offset = new Vector3(MathF.Round(Inset * scale), MathF.Round((cardHeight + Peek) * scale) - MathF.Round(Height * scale), 0);
        // Üstteki kart da cam: altında kalan kısım çizilirse içinden görünür. Yanlar ve alt, gölge için açık.
        _clip.TopInset = MathF.Round(Height * scale) - MathF.Round(Peek * scale);
        _clip.LeftInset = _clip.RightInset = _clip.BottomInset = -30 * scale;
    }

    public void Dispose()
    {
        _glass.Dispose();
        Visual.Dispose();
    }
}
