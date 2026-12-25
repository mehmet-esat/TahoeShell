using System.Diagnostics;
using System.Numerics;
using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Notifications;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;
using TahoeShell.Text;

namespace TahoeShell.Panels;

/// <summary>
/// Bildirim merkezi (menü çubuğundaki saate tıklayınca, monitörün sağ üstünde). Tahoe'daki gibi ortak arka panel
/// yok: üstte Windows bildirimleri ayrı cam kartlar olarak (en yenisi üstte, en fazla 8), altında takvim kutusu.
/// Karta tıklama uygulamayı açar ve bildirimi kaldırır; kartın sağ üstündeki × yalnızca kaldırır.
/// </summary>
internal sealed class NotificationCenterWindow : PanelWindow
{
    public const float Width = 344;

    public NotificationCenterWindow(ShellHost host, PanelPlacement place, NotificationService service)
        : base(host, place, glassBackground: false, Width)
    {
        SetContent(new NcMain(host, service, Context), animate: false);
        ShowAndActivate();
        service.Refresh();
    }
}

internal sealed class NcMain : PanelElement
{
    private const float Gap = 10, MaxCards = 8;

    private readonly NotificationService _service;
    private readonly PanelContext _ctx;
    private readonly List<(PanelElement E, Vector2 Pos)> _placed = [];
    private readonly List<PanelElement> _children = [];

    public NcMain(ShellHost host, NotificationService service, PanelContext ctx) : base(host)
    {
        _service = service;
        _ctx = ctx;
        service.Changed += OnChanged;
        Build();
    }

    private void OnChanged() => _ctx.AfterRelease(() =>
    {
        if (IsDisposed) return;
        Build();
        Relayout();
        _ctx.Relayout();
    });

    private void Build()
    {
        foreach (var c in _children) { Visual.Children.Remove(c.Visual); c.Dispose(); }
        _children.Clear();
        var items = _service.Items;
        if (!_service.Allowed)
            _children.Add(new InfoCard(Host, "Bildirimlere erişim kapalı", "Ayarlar › Gizlilik › Bildirimler'den izin verin.",
                () => _ctx.OpenUri("ms-settings:privacy-notifications")));
        if (items.Count > 0)
        {
            _children.Add(new NcHeader(Host, "Bildirimler", items.Count > 1 ? "Temizle" : null, _service.Clear));
            foreach (var n in items.Take((int)MaxCards))
                _children.Add(new NotificationCard(Host, n, open: () => OpenApp(n), dismiss: () => _service.Remove(n)));
        }
        _children.Add(new CalendarTile(Host));
        foreach (var c in _children) Visual.Children.InsertAtTop(c.Visual);
    }

    private void OpenApp(NotificationItem n)
    {
        if (n.PhoneKey != null) return; // uygulaması telefonda: açılacak bir şey yok, bildirim kalır
        _service.Remove(n);
        if (n.Aumid is { Length: > 0 } aumid)
        {
            try { Process.Start(new ProcessStartInfo(@"shell:AppsFolder\" + aumid) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) { Host.LogError(e); }
        }
        _ctx.Close();
    }

    protected override void OnLayout()
    {
        _placed.Clear();
        float y = 0;
        foreach (var c in _children)
        {
            c.Layout(WidthDip, Scale);
            c.Visual.Offset = PxOffset(0, y);
            c.OriginDip = OriginDip + new Vector2(0, y);
            _placed.Add((c, new Vector2(0, y)));
            y += c.HeightDip + Gap;
        }
        HeightDip = Math.Max(0, y - Gap);
    }

    public override void Recolor()
    {
        foreach (var c in _children) c.Recolor();
    }

    public override PanelElement? HitTest(Vector2 local)
    {
        foreach (var (e, pos) in _placed)
        {
            var p = local - pos;
            if (p.X >= 0 && p.Y >= 0 && p.X < e.WidthDip && p.Y < e.HeightDip) return e.HitTest(p);
        }
        return null;
    }

    public override void Dispose()
    {
        _service.Changed -= OnChanged;
        foreach (var c in _children) c.Dispose();
        base.Dispose();
    }
}

/// <summary>Kartların üstündeki başlık (duvar kağıdı üzerinde, gölgeli beyaz yazı) ve "Temizle" hapı.</summary>
internal sealed class NcHeader : PanelElement
{
    private readonly TextVisual _title;
    private readonly GlassSurface? _pill;
    private readonly TextVisual? _pillText;
    private readonly Action _onPill;
    private bool _pressed;

    public NcHeader(ShellHost host, string title, string? pill, Action onPill) : base(host)
    {
        _onPill = onPill;
        _title = new TextVisual(host, title, 13, FontWeight.Semibold, new Rgba(255, 255, 255, 255)) { Shadow = true };
        Visual.Children.InsertAtTop(_title.Visual);
        if (pill != null)
        {
            _pill = new GlassSurface(host, new GlassShape.Pill());
            _pillText = new TextVisual(host, pill, 12, FontWeight.Regular, Style.Text);
            _pill.Content.Children.InsertAtTop(_pillText.Visual);
            Visual.Children.InsertAtTop(_pill.Visual);
        }
    }

    private Vector2 PillSize => _pillText is null ? default : new Vector2(_pillText.SizeDip.X + 20, 24);

    protected override void OnLayout()
    {
        HeightDip = 26;
        _title.Scale = Scale;
        _title.Visual.Offset = PxOffset(6, (HeightDip - _title.SizeDip.Y) / 2);
        if (_pill != null && _pillText != null)
        {
            _pillText.Scale = Scale;
            _pill.Scale = Scale;
            _pill.SizeDip = PillSize;
            _pill.Visual.Offset = PxOffset(WidthDip - PillSize.X, (HeightDip - PillSize.Y) / 2);
            _pillText.Visual.Offset = PxOffset(10, (PillSize.Y - _pillText.SizeDip.Y) / 2);
        }
    }

    private bool InPill(Vector2 p) => _pill != null && p.X >= WidthDip - PillSize.X && p.Y >= 0 && p.Y < HeightDip;

    public override PanelElement? HitTest(Vector2 local) => InPill(local) ? this : null;
    public override void OnPress(Vector2 local) => _pressed = InPill(local);

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (_pressed && inside && InPill(local)) _onPill();
        _pressed = false;
    }

    public override void Dispose()
    {
        _title.Dispose();
        _pillText?.Dispose();
        _pill?.Dispose();
        base.Dispose();
    }
}

/// <summary>Tek bildirim: uygulama logosu, uygulama adı ve zaman, kalın başlık, gövde (en fazla ~3 satır).</summary>
internal sealed class NotificationCard : GlassTile
{
    private const float Pad = 12, Icon = 32, TextX = Pad + Icon + 10;

    private readonly IconVisual _icon;
    private readonly TextVisual _app, _time, _title;
    private readonly TextVisual? _body;
    private readonly IconVisual _close;
    private readonly Action _open, _dismiss;
    private bool _hover, _pressedClose, _pressed;

    public NotificationCard(ShellHost host, NotificationItem n, Action open, Action dismiss)
        : base(host, new GlassShape.RoundedRect(22))
    {
        _open = open;
        _dismiss = dismiss;
        _icon = n.Logo is { Length: > 0 } logo
            ? new IconVisual(host, logo, new Vector2(Icon))
            : new IconVisual(host, Glyphs.Bell, Style.Accent, new Vector2(Icon));
        _app = new TextVisual(host, n.App, 11.5f, FontWeight.Semibold, Style.TextSecondary);
        _time = new TextVisual(host, NotificationRules.Ago(DateTime.Now, n.Time.LocalDateTime), 11.5f, FontWeight.Regular, Style.TextSecondary);
        _title = new TextVisual(host, n.Title, 13, FontWeight.Semibold, Style.Text);
        if (n.Body.Length > 0)
            _body = new TextVisual(host, n.Body.Length > 220 ? n.Body[..220] + "…" : n.Body, 13, FontWeight.Regular, Style.Text) { Wrap = true };
        _close = new IconVisual(host, Glyphs.Close, Style.TextSecondary, new Vector2(16));
        foreach (var v in new[] { _icon.Visual, _app.Visual, _time.Visual, _title.Visual, _close.Visual })
            Content.Children.InsertAtTop(v);
        if (_body != null) Content.Children.InsertAtTop(_body.Visual);
        _close.Visual.IsVisible = false;
    }

    private float TextW => WidthDip - TextX - Pad;

    protected override float MeasureHeight()
    {
        foreach (var t in new[] { _app, _time, _title }) t.Scale = Scale;
        _title.MaxWidthDip = TextW;
        _app.MaxWidthDip = TextW - _time.SizeDip.X - 8;
        if (_body != null) { _body.Scale = Scale; _body.MaxWidthDip = TextW; }
        float text = _app.SizeDip.Y + 2 + _title.SizeDip.Y + (_body != null ? Math.Min(_body.SizeDip.Y, 3 * 17) : 0);
        return Pad * 2 + Math.Max(Icon, text);
    }

    protected override void LayoutContent()
    {
        _icon.Scale = Scale;
        _close.Scale = Scale;
        _icon.Visual.Offset = PxOffset(Pad, Pad);
        _app.Visual.Offset = PxOffset(TextX, Pad);
        _time.Visual.Offset = PxOffset(WidthDip - Pad - _time.SizeDip.X, Pad);
        _close.Visual.Offset = PxOffset(WidthDip - Pad - 16, Pad);
        float y = Pad + _app.SizeDip.Y + 2;
        _title.Visual.Offset = PxOffset(TextX, y);
        y += _title.SizeDip.Y;
        if (_body != null)
        {
            _body.Visual.Offset = PxOffset(TextX, y);
            // Uzun gövde 3 satırda kesilir.
            _body.Visual.Clip ??= C.CreateInsetClip();
            _body.Visual.Size = new Vector2(Px(TextW), Px(Math.Min(_body.SizeDip.Y, 3 * 17)));
        }
    }

    private bool InClose(Vector2 p) => p.X >= WidthDip - Pad - 22 && p.Y <= Pad + 22;

    public override PanelElement? HitTest(Vector2 local) => Contains(local) ? this : null;

    public override void OnHover(bool on)
    {
        _hover = on;
        _close.Visual.IsVisible = on; // macOS: üzerine gelince zaman yerine kapatma düğmesi
        _time.Visual.IsVisible = !on;
    }

    public override void OnPress(Vector2 local)
    {
        _pressedClose = InClose(local);
        _pressed = true;
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (_pressed && inside)
        {
            if (_pressedClose && InClose(local)) _dismiss();
            else if (!_pressedClose) _open();
        }
        _pressed = _pressedClose = false;
    }

    public override void Dispose()
    {
        _icon.Dispose();
        _app.Dispose();
        _time.Dispose();
        _title.Dispose();
        _body?.Dispose();
        _close.Dispose();
        base.Dispose();
    }
}

/// <summary>Erişim yok gibi durumlar için tıklanabilir bilgi kartı.</summary>
internal sealed class InfoCard : GlassTile
{
    private readonly TextVisual _title, _sub;
    private readonly Action _onClick;
    private bool _pressed;

    public InfoCard(ShellHost host, string title, string sub, Action onClick) : base(host, new GlassShape.RoundedRect(22))
    {
        _onClick = onClick;
        _title = new TextVisual(host, title, 13, FontWeight.Semibold, Style.Text);
        _sub = new TextVisual(host, sub, 12, FontWeight.Regular, Style.TextSecondary) { Wrap = true };
        Content.Children.InsertAtTop(_title.Visual);
        Content.Children.InsertAtTop(_sub.Visual);
    }

    protected override float MeasureHeight()
    {
        _title.Scale = Scale;
        _sub.Scale = Scale;
        _sub.MaxWidthDip = WidthDip - 28;
        return 14 + _title.SizeDip.Y + 2 + _sub.SizeDip.Y + 14;
    }

    protected override void LayoutContent()
    {
        _title.Visual.Offset = PxOffset(14, 14);
        _sub.Visual.Offset = PxOffset(14, 14 + _title.SizeDip.Y + 2);
    }

    public override PanelElement? HitTest(Vector2 local) => Contains(local) ? this : null;
    public override void OnPress(Vector2 local) => _pressed = true;

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (_pressed && inside) _onClick();
        _pressed = false;
    }

    public override void Dispose()
    {
        _title.Dispose();
        _sub.Dispose();
        base.Dispose();
    }
}

/// <summary>Takvim kutusu (Tahoe takvim aracı): kırmızı ay adı, gün kısaltmaları, bugün kırmızı daire içinde.</summary>
internal sealed class CalendarTile : GlassTile
{
    private const float Pad = 14, RowH = 24, Head = 20, WeekH = 18;
    private static readonly Rgba Red = new(0xFF, 0x3B, 0x30, 255);

    private readonly TextVisual _month;
    private readonly List<TextVisual> _week = [];
    private readonly List<(TextVisual T, int Row, int Col, bool Today)> _days = [];
    private readonly RoundRect _todayDot;
    private readonly int _rows;

    public CalendarTile(ShellHost host) : base(host, new GlassShape.RoundedRect(22))
    {
        var now = DateTime.Now;
        _month = new TextVisual(host, CalendarRules.MonthName(now.Year, now.Month).ToUpper(new System.Globalization.CultureInfo("tr-TR")),
            12, FontWeight.Semibold, Red);
        Content.Children.InsertAtTop(_month.Visual);
        foreach (var w in CalendarRules.WeekdayInitials)
        {
            var t = new TextVisual(host, w, 10.5f, FontWeight.Semibold, Style.TextSecondary);
            _week.Add(t);
            Content.Children.InsertAtTop(t.Visual);
        }
        _todayDot = new RoundRect(C) { Color = Red };
        Content.Children.InsertAtTop(_todayDot.Visual);
        var grid = CalendarRules.MonthGrid(now.Year, now.Month);
        _rows = grid.Length;
        for (int r = 0; r < grid.Length; r++)
            for (int c = 0; c < 7; c++)
            {
                int d = grid[r][c];
                if (d == 0) continue;
                bool today = d == now.Day;
                var t = new TextVisual(host, d.ToString(), 12, today ? FontWeight.Semibold : FontWeight.Regular,
                    today ? new Rgba(255, 255, 255, 255) : (c >= 5 ? Style.TextSecondary : Style.Text));
                _days.Add((t, r, c, today));
                Content.Children.InsertAtTop(t.Visual);
            }
    }

    protected override float MeasureHeight() => Pad + Head + 4 + WeekH + _rows * RowH + Pad - 4;

    protected override void LayoutContent()
    {
        float s = Scale;
        _month.Scale = s;
        _month.Visual.Offset = PxOffset(Pad + 4, Pad);
        float cellW = (WidthDip - 2 * Pad) / 7;
        float wy = Pad + Head + 4;
        for (int c = 0; c < 7; c++)
        {
            var t = _week[c];
            t.Scale = s;
            t.Visual.Offset = PxOffset(Pad + c * cellW + (cellW - t.SizeDip.X) / 2, wy);
        }
        float gy = wy + WeekH;
        foreach (var (t, r, c, today) in _days)
        {
            t.Scale = s;
            float cx = Pad + c * cellW + cellW / 2, cy = gy + r * RowH + RowH / 2;
            t.Visual.Offset = PxOffset(cx - t.SizeDip.X / 2, cy - t.SizeDip.Y / 2);
            if (today) _todayDot.Set(new Vector2(Px(cx - 11), Px(cy - 11)), new Vector2(Px(22)), Px(11));
        }
    }

    public override void Dispose()
    {
        _month.Dispose();
        foreach (var t in _week) t.Dispose();
        foreach (var d in _days) d.T.Dispose();
        _todayDot.Dispose();
        base.Dispose();
    }
}
