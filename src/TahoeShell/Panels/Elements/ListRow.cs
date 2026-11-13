using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Text;
using Windows.UI.Composition;

namespace TahoeShell.Panels.Elements;

internal enum RowTrailing { None, Check, Lock, Spinner, Chevron }

/// <summary>
/// Liste satırı (taslak .it): isteğe bağlı simge dairesi (açıkken mavi), başlık, isteğe bağlı ikinci satır ve
/// sağda onay / kilit / ok / dönen gösterge. Tıklanabilir satırın üstüne gelince arkası vurgulanır.
/// Simgesiz ve tıklamasız satır durum metni olarak kullanılır (<see cref="Dim"/>).
/// </summary>
internal sealed class ListRow : PanelElement
{
    private readonly RoundRect _hover;
    private readonly RoundRect? _iconBg;
    private readonly IconVisual? _icon;
    private readonly TextVisual _title;
    private TextVisual? _subtitle;
    private IconVisual? _trailing;
    private Spinner? _spinner;
    private RowTrailing _trailingKind;
    private bool _iconOn, _busy, _dim, _hovered;
    private Action? _onClick;

    public ListRow(ShellHost host, Glyphs.Glyph? icon, string title, string? subtitle = null,
        RowTrailing trailing = RowTrailing.None, Action? onClick = null) : base(host)
    {
        _onClick = onClick;
        _hover = new RoundRect(C);
        _hover.Visual.IsVisible = false;
        Visual.Children.InsertAtTop(_hover.Visual);
        if (icon != null)
        {
            _iconBg = new RoundRect(C);
            Visual.Children.InsertAtTop(_iconBg.Visual);
            float g = MathF.Round(PanelMetrics.RowIcon * 0.55f);
            _icon = new IconVisual(host, icon, default, new Vector2(g * icon.WidthDip / icon.HeightDip, g));
            Visual.Children.InsertAtTop(_icon.Visual);
        }
        _title = new TextVisual(host, title, PanelMetrics.RowText, FontWeight.Regular, default);
        Visual.Children.InsertAtTop(_title.Visual);
        if (subtitle != null) SetSubtitle(subtitle);
        SetTrailing(trailing);
        Recolor();
    }

    public string Title { get => _title.Text; set { _title.Text = value; Relayout(); } }

    public string? Subtitle
    {
        get => _subtitle?.Text;
        set
        {
            if (value == Subtitle) return;
            bool heightChanges = (value is null) != (_subtitle is null);
            SetSubtitle(value);
            Recolor();
            Relayout();
            if (heightChanges) HeightChanged?.Invoke();
        }
    }

    /// <summary>İkinci satır eklenip kaldırılınca satırın yüksekliği değişir; panel yeniden yerleşmeli.</summary>
    public event Action? HeightChanged;

    public bool IconOn { get => _iconOn; set { _iconOn = value; Recolor(); } }

    public Glyphs.Glyph? Glyph { set { if (_icon != null && value != null) _icon.Glyph = value; } }

    public RowTrailing Trailing { get => _trailingKind; set { if (value != _trailingKind) { SetTrailing(value); Recolor(); Relayout(); } } }

    /// <summary>İşlem sürüyor: dönen gösterge görünür, tıklama yok sayılır.</summary>
    public bool Busy
    {
        get => _busy;
        set
        {
            if (_busy == value) return;
            _busy = value;
            SetTrailing(_trailingKind);
            Recolor();
            Relayout();
        }
    }

    /// <summary>Soluk durum metni ("Wi‑Fi kapalı").</summary>
    public bool Dim { get => _dim; set { _dim = value; Recolor(); } }

    public Action? OnClick { get => _onClick; set => _onClick = value; }

    private void SetSubtitle(string? text)
    {
        if (text is null)
        {
            if (_subtitle != null) { Visual.Children.Remove(_subtitle.Visual); _subtitle.Dispose(); _subtitle = null; }
            return;
        }
        if (_subtitle is null)
        {
            _subtitle = new TextVisual(Host, text, PanelMetrics.SubText, FontWeight.Regular, default) { Scale = Scale };
            Visual.Children.InsertAtTop(_subtitle.Visual);
        }
        else _subtitle.Text = text;
    }

    private void SetTrailing(RowTrailing kind)
    {
        _trailingKind = kind;
        RowTrailing shown = _busy ? RowTrailing.Spinner : kind;
        if (_trailing != null) { Visual.Children.Remove(_trailing.Visual); _trailing.Dispose(); _trailing = null; }
        if (_spinner != null) { Visual.Children.Remove(_spinner.Visual); _spinner.Dispose(); _spinner = null; }
        var size = new Vector2(PanelMetrics.GlyphSmall);
        switch (shown)
        {
            case RowTrailing.Spinner:
                _spinner = new Spinner(Host, PanelMetrics.Spinner);
                Visual.Children.InsertAtTop(_spinner.Visual);
                break;
            case RowTrailing.Check:
            case RowTrailing.Lock:
            case RowTrailing.Chevron:
                var g = shown switch { RowTrailing.Check => Glyphs.Check, RowTrailing.Lock => Glyphs.Lock, _ => Glyphs.Chevron };
                _trailing = new IconVisual(Host, g, default, size) { Scale = Scale };
                Visual.Children.InsertAtTop(_trailing.Visual);
                break;
        }
    }

    protected override void OnLayout()
    {
        float h = _subtitle != null ? PanelMetrics.RowHeight2 : PanelMetrics.RowHeight;
        HeightDip = h;
        float x = PanelMetrics.RowPadX;
        _hover.Set(Vector2.Zero, new Vector2(Px(WidthDip), Px(h)), Px(PanelMetrics.RowRadius));

        if (_iconBg != null && _icon != null)
        {
            float d = PanelMetrics.RowIcon;
            _iconBg.Set(new Vector2(Px(x), Px((h - d) / 2)), new Vector2(Px(d)), Px(d / 2));
            _icon.Scale = Scale;
            _icon.Visual.Offset = PxOffset(x + (d - _icon.SizeDip.X) / 2, (h - _icon.SizeDip.Y) / 2);
            x += d + PanelMetrics.RowGap;
        }

        float trailingW = _trailing != null || _spinner != null ? PanelMetrics.GlyphSmall + 8 : 0;
        float maxText = MathF.Max(10, WidthDip - x - PanelMetrics.RowPadX - trailingW);
        _title.Scale = Scale;
        _title.MaxWidthDip = maxText;
        if (_subtitle != null)
        {
            _subtitle.Scale = Scale;
            _subtitle.MaxWidthDip = maxText;
            float total = _title.SizeDip.Y + _subtitle.SizeDip.Y - 2;
            float top = (h - total) / 2;
            _title.Visual.Offset = PxOffset(x, top);
            _subtitle.Visual.Offset = PxOffset(x, top + _title.SizeDip.Y - 2);
        }
        else _title.Visual.Offset = PxOffset(x, (h - _title.SizeDip.Y) / 2);

        float tx = WidthDip - PanelMetrics.RowPadX;
        if (_trailing != null)
        {
            _trailing.Scale = Scale;
            _trailing.Visual.Offset = PxOffset(tx - PanelMetrics.GlyphSmall, (h - PanelMetrics.GlyphSmall) / 2);
        }
        if (_spinner != null)
        {
            _spinner.Scale = Scale;
            _spinner.Visual.Offset = PxOffset(tx - PanelMetrics.Spinner, (h - PanelMetrics.Spinner) / 2);
        }
    }

    public override void Recolor()
    {
        var text = Style.Text;
        _hover.Color = Colors.Hover;
        if (_iconBg != null && _icon != null)
        {
            // Denetim merkeziyle aynı Tahoe dili: açık durum beyaz daire + mavi simge.
            _iconBg.Color = _iconOn ? Colors.TileOnBg : Colors.IconOffBg;
            _icon.Color = _iconOn ? Colors.TileOnFg : Colors.IconOffFg;
        }
        _title.Color = _dim ? WithAlpha(text, 166) : text;
        if (_subtitle != null) _subtitle.Color = WithAlpha(text, PanelMetrics.SubAlpha);
        if (_trailing != null)
            _trailing.Color = _trailingKind switch
            {
                RowTrailing.Lock => WithAlpha(text, 153),
                RowTrailing.Chevron => WithAlpha(text, 140),
                _ => text,
            };
        _spinner?.Recolor(text);
    }

    public override PanelElement? HitTest(Vector2 local) => _onClick != null && Contains(local) ? this : null;

    public override void OnHover(bool on)
    {
        _hovered = on;
        _hover.Visual.IsVisible = on && _onClick != null;
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (inside && !_busy) _onClick?.Invoke();
    }

    public override void Dispose()
    {
        _hover.Dispose();
        _iconBg?.Dispose();
        _icon?.Dispose();
        _title.Dispose();
        _subtitle?.Dispose();
        _trailing?.Dispose();
        _spinner?.Dispose();
        base.Dispose();
    }
}

/// <summary>Dönen gösterge (taslak .spin): 800 ms'de bir tur, sonsuz.</summary>
internal sealed class Spinner : IDisposable
{
    private readonly IconVisual _icon;
    private readonly float _sizeDip;

    public Spinner(ShellHost host, float sizeDip)
    {
        _sizeDip = sizeDip;
        _icon = new IconVisual(host, Glyphs.Spinner, Themes.For(host.Theme).Text, new Vector2(sizeDip));
        var c = host.Compositor;
        var anim = c.CreateScalarKeyFrameAnimation();
        anim.InsertKeyFrame(0, 0, c.CreateLinearEasingFunction());
        anim.InsertKeyFrame(1, 360, c.CreateLinearEasingFunction());
        anim.Duration = TimeSpan.FromMilliseconds(800);
        anim.IterationBehavior = AnimationIterationBehavior.Forever;
        _icon.Visual.StartAnimation("RotationAngleInDegrees", anim);
        Scale = 1;
    }

    public SpriteVisual Visual => _icon.Visual;

    public float Scale
    {
        set
        {
            _icon.Scale = value;
            float px = MathF.Round(_sizeDip * value);
            _icon.Visual.CenterPoint = new Vector3(px / 2, px / 2, 0);
        }
    }

    public void Recolor(Rgba color) => _icon.Color = color;

    public void Dispose() => _icon.Dispose();
}
