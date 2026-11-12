using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Text;
using Windows.UI.Composition;

namespace TahoeShell.ControlCenter.Tiles;

/// <summary>Denetim merkezi kutusu: kendi cam yüzeyi olan panel öğesi. İçerik camın <see cref="Content"/>'ine konur.</summary>
internal abstract class GlassTile : PanelElement
{
    protected GlassTile(ShellHost host, GlassShape shape) : base(host)
    {
        Glass = new GlassSurface(host, shape);
        Visual.Children.InsertAtTop(Glass.Visual);
    }

    protected GlassSurface Glass { get; }
    protected ContainerVisual Content => Glass.Content;

    /// <summary>Kutunun yüksekliği (DIP) — genişliğe göre.</summary>
    protected abstract float MeasureHeight();

    protected abstract void LayoutContent();

    protected sealed override void OnLayout()
    {
        HeightDip = MeasureHeight();
        Glass.SizeDip = new Vector2(WidthDip, HeightDip);
        Glass.Scale = Scale;
        LayoutContent();
    }

    public override void Dispose()
    {
        Glass.Dispose();
        base.Dispose();
    }
}

/// <summary>
/// Aç/kapa kutusu (taslak .tile.row): solda simge dairesi (açıkken mavi), başlık ve alt satır, isteğe bağlı ok.
/// Daireye tıklama aç/kapa yapar; kutunun geri kalanı ayrıntıyı açar (ayrıntısı olmayan kutuda her yer aç/kapa).
/// </summary>
internal sealed class Tile : GlassTile
{
    private readonly RoundRect _iconBg;
    private readonly IconVisual _icon;
    private readonly TextVisual _title;
    private readonly TextVisual? _sub;
    private readonly IconVisual? _chevron;
    private readonly Action? _onIcon, _onTile;
    private bool _on, _pressedIcon, _dim;

    public Tile(ShellHost host, Glyphs.Glyph glyph, string title, string? subtitle, bool on,
        Action? onIconClick, Action? onTileClick, bool chevron = false, float radiusDip = PanelMetrics.TileRadius)
        : base(host, new GlassShape.RoundedRect(radiusDip))
    {
        _on = on;
        _onIcon = onIconClick;
        _onTile = onTileClick;
        _iconBg = new RoundRect(C);
        Content.Children.InsertAtTop(_iconBg.Visual);
        float g = MathF.Round(PanelMetrics.TileIcon * 0.55f);
        _icon = new IconVisual(host, glyph, default, new Vector2(g * glyph.WidthDip / glyph.HeightDip, g));
        Content.Children.InsertAtTop(_icon.Visual);
        _title = new TextVisual(host, title, PanelMetrics.TileTitleText, FontWeight.Semibold, default);
        Content.Children.InsertAtTop(_title.Visual);
        if (subtitle != null)
        {
            _sub = new TextVisual(host, subtitle, PanelMetrics.TileSubText, FontWeight.Regular, default);
            Content.Children.InsertAtTop(_sub.Visual);
        }
        if (chevron)
        {
            _chevron = new IconVisual(host, Glyphs.Chevron, default, new Vector2(PanelMetrics.GlyphSmall));
            Content.Children.InsertAtTop(_chevron.Visual);
        }
        Recolor();
    }

    public bool On { get => _on; set { if (_on != value) { _on = value; Recolor(); } } }
    public string Title { set { _title.Text = value; Relayout(); } }
    public string Subtitle { set { if (_sub != null) { _sub.Text = value; Relayout(); } } }
    public Glyphs.Glyph Glyph { set => _icon.Glyph = value; }

    /// <summary>İşlem sürerken simge dairesi soluk.</summary>
    public bool Dim { get => _dim; set { _dim = value; Recolor(); } }

    protected override float MeasureHeight() => 2 * PanelMetrics.TilePad + PanelMetrics.TileIcon;

    private float IconX => PanelMetrics.TilePad;

    protected override void LayoutContent()
    {
        float d = PanelMetrics.TileIcon, pad = PanelMetrics.TilePad, h = HeightDip;
        _iconBg.Set(new Vector2(Px(IconX), Px(pad)), new Vector2(Px(d)), Px(d / 2));
        _icon.Scale = Scale;
        _icon.Visual.Offset = PxOffset(IconX + (d - _icon.SizeDip.X) / 2, pad + (d - _icon.SizeDip.Y) / 2);
        float x = IconX + d + 10;
        // Oksuz kutuda yazı sağ kenara kadar uzayabilir ("Uçak Modu" dar sütuna sığsın).
        float max = WidthDip - x - (_chevron != null ? pad + PanelMetrics.GlyphSmall + 2 : 6);
        _title.Scale = Scale;
        _title.MaxWidthDip = max;
        if (_sub != null)
        {
            _sub.Scale = Scale;
            _sub.MaxWidthDip = max;
            float total = _title.SizeDip.Y + _sub.SizeDip.Y - 2;
            _title.Visual.Offset = PxOffset(x, (h - total) / 2);
            _sub.Visual.Offset = PxOffset(x, (h - total) / 2 + _title.SizeDip.Y - 2);
        }
        else _title.Visual.Offset = PxOffset(x, (h - _title.SizeDip.Y) / 2);
        if (_chevron != null)
        {
            _chevron.Scale = Scale;
            _chevron.Visual.Offset = PxOffset(WidthDip - pad - PanelMetrics.GlyphSmall + 2, (h - PanelMetrics.GlyphSmall) / 2);
        }
    }

    public override void Recolor()
    {
        var bg = _on ? Colors.IconOnBg : Colors.IconOffBg;
        _iconBg.Color = _dim ? WithAlpha(bg, 140) : bg;
        _icon.Color = _on ? Colors.IconOnFg : Colors.IconOffFg;
        _title.Color = Style.Text;
        if (_sub != null) _sub.Color = WithAlpha(Style.Text, PanelMetrics.TileSubAlpha);
        if (_chevron != null) _chevron.Color = WithAlpha(Style.Text, 140);
    }

    private bool InIcon(Vector2 p)
    {
        float d = PanelMetrics.TileIcon, pad = PanelMetrics.TilePad;
        return Vector2.Distance(p, new Vector2(IconX + d / 2, pad + d / 2)) <= d / 2 + 4;
    }

    public override PanelElement? HitTest(Vector2 local) => Contains(local) && (_onIcon != null || _onTile != null) ? this : null;

    public override void OnPress(Vector2 local) => _pressedIcon = InIcon(local);

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (!inside) return;
        if (_pressedIcon && InIcon(local) && _onIcon != null) _onIcon();
        else if (_onTile != null) _onTile();
        else _onIcon?.Invoke();
    }

    public override void Dispose()
    {
        _iconBg.Dispose();
        _icon.Dispose();
        _title.Dispose();
        _sub?.Dispose();
        _chevron?.Dispose();
        base.Dispose();
    }
}

/// <summary>Cam daire düğme (taslak .circ): karanlık mod, ekran görüntüsü. Açıkken mavi dolgu, beyaz simge.</summary>
internal sealed class CircleTile : GlassTile
{
    private readonly RoundRect _fill;
    private readonly IconVisual _icon;
    private readonly Action _onClick;
    private bool _on;

    public CircleTile(ShellHost host, Glyphs.Glyph glyph, bool on, Action onClick) : base(host, new GlassShape.Circle())
    {
        _on = on;
        _onClick = onClick;
        _fill = new RoundRect(C);
        Content.Children.InsertAtTop(_fill.Visual);
        float g = MathF.Round(PanelMetrics.Circle * 0.4f);
        _icon = new IconVisual(host, glyph, default, new Vector2(g));
        Content.Children.InsertAtTop(_icon.Visual);
        Recolor();
    }

    public bool On { get => _on; set { if (_on != value) { _on = value; Recolor(); } } }

    protected override float MeasureHeight() => WidthDip;

    protected override void LayoutContent()
    {
        _fill.Set(Vector2.Zero, new Vector2(Px(WidthDip)), Px(WidthDip / 2));
        _icon.Scale = Scale;
        _icon.Visual.Offset = PxOffset((WidthDip - _icon.SizeDip.X) / 2, (WidthDip - _icon.SizeDip.Y) / 2);
    }

    public override void Recolor()
    {
        _fill.Visual.IsVisible = _on;
        _fill.Color = Colors.IconOnBg;
        _icon.Color = _on ? Colors.IconOnFg : Style.Text;
    }

    public override PanelElement? HitTest(Vector2 local) =>
        Vector2.Distance(local, new Vector2(WidthDip / 2)) <= WidthDip / 2 ? this : null;

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (inside) _onClick();
    }

    public override void Dispose()
    {
        _fill.Dispose();
        _icon.Dispose();
        base.Dispose();
    }
}

/// <summary>Kaydırıcı kutusu (taslak .tile.span2): başlık, altında kaydırıcı, isteğe bağlı ok (ayrıntı).</summary>
internal sealed class SliderTile : GlassTile
{
    private const float TitleGap = 8.7f;

    private readonly TextVisual _title;
    private readonly IconVisual? _chevron;
    private readonly Action? _onChevron;

    public SliderTile(ShellHost host, string title, Glyphs.Glyph glyph, float value, Action<float> onChange, Action? onChevron = null)
        : base(host, new GlassShape.RoundedRect(PanelMetrics.TileRadius))
    {
        _onChevron = onChevron;
        _title = new TextVisual(host, title, PanelMetrics.TileTitleText, FontWeight.Semibold, default);
        Content.Children.InsertAtTop(_title.Visual);
        Slider = new SliderRow(host, glyph, value, onChange, compact: true);
        Content.Children.InsertAtTop(Slider.Visual);
        if (onChevron != null)
        {
            _chevron = new IconVisual(host, Glyphs.Chevron, default, new Vector2(PanelMetrics.GlyphSmall));
            Content.Children.InsertAtTop(_chevron.Visual);
        }
        Recolor();
    }

    public SliderRow Slider { get; }

    private float SliderY => PanelMetrics.TilePad + _title.SizeDip.Y + TitleGap - 4;
    private float SliderW => WidthDip - 2 * PanelMetrics.TilePad - (_chevron != null ? PanelMetrics.GlyphSmall + 8 : 0);

    protected override float MeasureHeight()
    {
        _title.Scale = Scale;
        return SliderY + PanelMetrics.SliderH + PanelMetrics.TilePad;
    }

    protected override void LayoutContent()
    {
        float pad = PanelMetrics.TilePad;
        _title.Visual.Offset = PxOffset(pad + 2, pad - 2);
        Slider.OriginDip = OriginDip + new Vector2(pad, SliderY);
        Slider.Layout(SliderW, Scale);
        Slider.Visual.Offset = PxOffset(pad, SliderY);
        if (_chevron != null)
        {
            _chevron.Scale = Scale;
            _chevron.Visual.Offset = PxOffset(WidthDip - pad - PanelMetrics.GlyphSmall + 2, SliderY + (PanelMetrics.SliderH - PanelMetrics.GlyphSmall) / 2);
        }
    }

    public override void Recolor()
    {
        _title.Color = Style.Text;
        if (_chevron != null) _chevron.Color = WithAlpha(Style.Text, 140);
        Slider.Recolor();
    }

    public override PanelElement? HitTest(Vector2 local)
    {
        var inSlider = local - new Vector2(PanelMetrics.TilePad, SliderY);
        if (Slider.HitTest(inSlider) is { } s) return s;
        if (_chevron != null && local.X >= WidthDip - PanelMetrics.TilePad - PanelMetrics.GlyphSmall - 8 && Contains(local)) return this;
        return null;
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (inside) _onChevron?.Invoke();
    }

    public override void Dispose()
    {
        _title.Dispose();
        _chevron?.Dispose();
        Slider.Dispose();
        base.Dispose();
    }
}

/// <summary>Cam kutu içinde bir yığın (denetim merkezi ayrıntı görünümü, taslak .det).</summary>
internal sealed class GlassBox : GlassTile
{
    private readonly PanelElement _child;

    public GlassBox(ShellHost host, PanelElement child) : base(host, new GlassShape.RoundedRect(PanelMetrics.TileRadius))
    {
        _child = child;
        Content.Children.InsertAtTop(child.Visual);
    }

    private const float Pad = PanelMetrics.PopoverPad;

    protected override float MeasureHeight()
    {
        _child.OriginDip = OriginDip + new Vector2(Pad);
        _child.Layout(WidthDip - 2 * Pad, Scale);
        return _child.HeightDip + 2 * Pad;
    }

    protected override void LayoutContent() => _child.Visual.Offset = PxOffset(Pad, Pad);

    public override void Recolor() => _child.Recolor();

    public override PanelElement? HitTest(Vector2 local) => _child.HitTest(local - new Vector2(Pad));

    public override void Dispose()
    {
        _child.Dispose();
        base.Dispose();
    }
}
