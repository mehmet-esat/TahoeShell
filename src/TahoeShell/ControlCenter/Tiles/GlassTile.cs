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
        _title = new TextVisual(host, title, PanelMetrics.TileTitleText, FontWeight.Semibold, default) { Wrap = true };
        Content.Children.InsertAtTop(_title.Visual);
        if (subtitle != null)
        {
            // macOS Tahoe: alt satır başlıkla aynı boyutta, ince ve soluk.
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

    protected override float MeasureHeight() => PanelMetrics.TileHeight;

    private float IconX => PanelMetrics.TilePad;
    private float IconY => (HeightDip - PanelMetrics.TileIcon) / 2;

    private const float LineOverlap = 3; // Tahoe'da başlık ve alt satır sıkı

    protected override void LayoutContent()
    {
        float d = PanelMetrics.TileIcon, pad = PanelMetrics.TilePad, h = HeightDip;
        _iconBg.Set(new Vector2(Px(IconX), Px(IconY)), new Vector2(Px(d)), Px(d / 2));
        _icon.Scale = Scale;
        _icon.Visual.Offset = PxOffset(IconX + (d - _icon.SizeDip.X) / 2, IconY + (d - _icon.SizeDip.Y) / 2);
        float x = IconX + d + PanelMetrics.TileTextGap;
        // Dar sütunda başlık sözcük sınırından ikinci satıra iner ("Uçak / Modu"), macOS'taki gibi.
        float max = WidthDip - x - (_chevron != null ? pad + PanelMetrics.GlyphSmall + 2 : 8);
        _title.Scale = Scale;
        _title.MaxWidthDip = max;
        if (_sub != null)
        {
            _sub.Scale = Scale;
            _sub.MaxWidthDip = max;
            float total = _title.SizeDip.Y + _sub.SizeDip.Y - LineOverlap;
            _title.Visual.Offset = PxOffset(x, (h - total) / 2);
            _sub.Visual.Offset = PxOffset(x, (h - total) / 2 + _title.SizeDip.Y - LineOverlap);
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
        var bg = _on ? Colors.TileOnBg : Colors.IconOffBg;
        _iconBg.Color = _dim ? WithAlpha(bg, 140) : bg;
        _icon.Color = _on ? Colors.TileOnFg : Colors.IconOffFg;
        _title.Color = Style.Text;
        if (_sub != null) _sub.Color = WithAlpha(Style.Text, PanelMetrics.TileSubAlpha);
        if (_chevron != null) _chevron.Color = WithAlpha(Style.Text, 140);
    }

    private bool InIcon(Vector2 p)
    {
        float d = PanelMetrics.TileIcon;
        return Vector2.Distance(p, new Vector2(IconX + d / 2, IconY + d / 2)) <= d / 2 + 4;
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
        float g = MathF.Round(PanelMetrics.Circle * 0.36f);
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
        _fill.Color = Colors.TileOnBg;
        _icon.Color = _on ? Colors.TileOnFg : Style.Text;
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

/// <summary>
/// Kaydırıcı kutusu (macOS Tahoe "Display"/"Sound"): başlık, altında iki ucunda simge olan ince kaydırıcı ve
/// isteğe bağlı ses çıkışı düğmesi (Tahoe'daki AirPlay düğmesinin yerinde; ayrıntıyı açar).
/// </summary>
internal sealed class SliderTile : GlassTile
{
    private const float TitleTop = 12, SliderCenter = 45, OutputGap = 10, OutputGlyph = 16;

    private readonly TextVisual _title;
    private readonly RoundRect? _outputBg;
    private readonly IconVisual? _outputIcon;
    private readonly Action? _onOutput;
    private bool _outputPressed;

    public SliderTile(ShellHost host, string title, Glyphs.Glyph leftIcon, Glyphs.Glyph rightIcon, float value,
        Action<float> onChange, Action? onOutput = null)
        : base(host, new GlassShape.RoundedRect(PanelMetrics.TileRadius))
    {
        _onOutput = onOutput;
        _title = new TextVisual(host, title, PanelMetrics.TileTitleText, FontWeight.Semibold, default);
        Content.Children.InsertAtTop(_title.Visual);
        Slider = new ThinSlider(host, leftIcon, rightIcon, value, onChange);
        Content.Children.InsertAtTop(Slider.Visual);
        if (onOutput != null)
        {
            _outputBg = new RoundRect(C);
            Content.Children.InsertAtTop(_outputBg.Visual);
            _outputIcon = new IconVisual(host, Glyphs.AudioOutput, default, new Vector2(OutputGlyph));
            Content.Children.InsertAtTop(_outputIcon.Visual);
        }
        Recolor();
    }

    public ThinSlider Slider { get; }

    private static float Pad => PanelMetrics.TilePad + 4;
    private static float SliderX => Pad;
    private static float SliderY => SliderCenter - ThinSlider.Height / 2;
    private float OutputX => WidthDip - PanelMetrics.TilePad - PanelMetrics.OutputButton;
    private float SliderW => (_onOutput != null ? OutputX - OutputGap : WidthDip - Pad) - SliderX;

    protected override float MeasureHeight() => PanelMetrics.SliderTileHeight;

    protected override void LayoutContent()
    {
        _title.Scale = Scale;
        _title.Visual.Offset = PxOffset(Pad, TitleTop);
        Slider.OriginDip = OriginDip + new Vector2(SliderX, SliderY);
        Slider.Layout(SliderW, Scale);
        Slider.Visual.Offset = PxOffset(SliderX, SliderY);
        if (_outputBg != null && _outputIcon != null)
        {
            float b = PanelMetrics.OutputButton, y = SliderCenter - b / 2;
            _outputBg.Set(new Vector2(Px(OutputX), Px(y)), new Vector2(Px(b)), Px(b / 2));
            _outputIcon.Scale = Scale;
            _outputIcon.Visual.Offset = PxOffset(OutputX + (b - OutputGlyph) / 2, y + (b - OutputGlyph) / 2);
        }
    }

    public override void Recolor()
    {
        _title.Color = Style.Text;
        if (_outputBg != null) _outputBg.Color = _outputPressed ? WithAlpha(Colors.TileButtonBg, 140) : Colors.TileButtonBg;
        if (_outputIcon != null) _outputIcon.Color = Colors.IconOffFg;
        Slider.Recolor();
    }

    private bool InOutput(Vector2 p) => _onOutput != null &&
        Vector2.Distance(p, new Vector2(OutputX + PanelMetrics.OutputButton / 2, SliderCenter)) <= PanelMetrics.OutputButton / 2 + 4;

    public override PanelElement? HitTest(Vector2 local)
    {
        if (InOutput(local)) return this;
        return Slider.HitTest(local - new Vector2(SliderX, SliderY));
    }

    public override void OnPress(Vector2 local)
    {
        _outputPressed = InOutput(local);
        Recolor();
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        bool fire = _outputPressed && inside && InOutput(local);
        _outputPressed = false;
        Recolor();
        if (fire) _onOutput?.Invoke();
    }

    public override void Dispose()
    {
        _title.Dispose();
        _outputBg?.Dispose();
        _outputIcon?.Dispose();
        Slider.Dispose();
        base.Dispose();
    }
}

/// <summary>
/// İnce kaydırıcı (macOS Tahoe): solda küçük, sağda büyük simge; arada yarı saydam ince iz ve beyaz dolgu.
/// Basılı tutup sürükleme ve fare tekerleği değiştirir; sürüklerken dışarıdan gelen değer yok sayılır.
/// </summary>
internal sealed class ThinSlider : PanelElement
{
    public const float Height = 24;
    private const float IconGap = 9;

    private readonly RoundRect _track, _fill;
    private readonly IconVisual _left, _right;
    private readonly Action<float> _onChange;
    private float _value;
    private bool _dragging;

    public ThinSlider(ShellHost host, Glyphs.Glyph leftIcon, Glyphs.Glyph rightIcon, float value, Action<float> onChange) : base(host)
    {
        _value = Math.Clamp(value, 0, 1);
        _onChange = onChange;
        _track = new RoundRect(C);
        _fill = new RoundRect(C);
        _left = new IconVisual(host, leftIcon, default, IconSize(leftIcon, PanelMetrics.ThinIconSmall));
        _right = new IconVisual(host, rightIcon, default, IconSize(rightIcon, PanelMetrics.ThinIconLarge));
        Visual.Children.InsertAtTop(_track.Visual);
        Visual.Children.InsertAtTop(_fill.Visual);
        Visual.Children.InsertAtTop(_left.Visual);
        Visual.Children.InsertAtTop(_right.Visual);
        Recolor();
    }

    private static Vector2 IconSize(Glyphs.Glyph g, float h) => new(MathF.Round(h * g.WidthDip / g.HeightDip), h);

    public float Value
    {
        get => _value;
        set
        {
            if (_dragging) return;
            _value = Math.Clamp(value, 0, 1);
            LayoutFill();
        }
    }

    /// <summary>Soldaki simge (sessizken üstü çizili hoparlör).</summary>
    public Glyphs.Glyph Glyph { set => _left.Glyph = value; }

    /// <summary>Yatay kenar boşluğu (menü çubuğu panelinde satırlarla hizalı); denetim merkezi kutusunda 0.</summary>
    public float InsetX { get; init; }

    /// <summary>Üst ve alt boşluk (panel satırları arasında).</summary>
    public float MarginY { get; init; }

    private float TrackX => InsetX + _left.SizeDip.X + IconGap;
    private float TrackW => MathF.Max(1, WidthDip - TrackX - IconGap - _right.SizeDip.X - InsetX);

    protected override void OnLayout()
    {
        HeightDip = Height + 2 * MarginY;
        float t = PanelMetrics.ThinTrack, cy = MarginY + Height / 2;
        _track.Set(new Vector2(Px(TrackX), Px(cy - t / 2)), new Vector2(Px(TrackW), Px(t)), Px(t / 2));
        _left.Scale = _right.Scale = Scale;
        _left.Visual.Offset = PxOffset(InsetX, cy - _left.SizeDip.Y / 2);
        _right.Visual.Offset = PxOffset(WidthDip - InsetX - _right.SizeDip.X, cy - _right.SizeDip.Y / 2);
        LayoutFill();
    }

    private void LayoutFill()
    {
        if (WidthDip <= 0) return;
        float t = PanelMetrics.ThinTrack;
        float w = MathF.Max(t, _value * TrackW);
        _fill.Set(new Vector2(Px(TrackX), Px(MarginY + Height / 2 - t / 2)), new Vector2(Px(w), Px(t)), Px(t / 2));
    }

    public override void Recolor()
    {
        _track.Color = Colors.TileTrack;
        _fill.Color = Colors.Fill;
        _left.Color = _right.Color = Style.Text;
    }

    public override PanelElement? HitTest(Vector2 local) =>
        local.X >= TrackX - 8 && local.X < TrackX + TrackW + 8 && local.Y >= 0 && local.Y < HeightDip ? this : null;

    private void SetFromPointer(Vector2 local)
    {
        _value = Core.Audio.AudioRules.FromPointer(local.X - TrackX, TrackW);
        LayoutFill();
        _onChange(_value);
    }

    public override void OnPress(Vector2 local)
    {
        _dragging = true;
        SetFromPointer(local);
    }

    public override void OnDrag(Vector2 local)
    {
        if (_dragging) SetFromPointer(local);
    }

    public override void OnRelease(Vector2 local, bool inside) => _dragging = false;

    public override bool OnWheel(int delta)
    {
        _value = Core.Audio.AudioRules.Wheel(_value, delta);
        LayoutFill();
        _onChange(_value);
        return true;
    }

    public override void Dispose()
    {
        _track.Dispose();
        _fill.Dispose();
        _left.Dispose();
        _right.Dispose();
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
