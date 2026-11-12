using System.Numerics;
using TahoeShell.Core.Audio;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;

namespace TahoeShell.Panels.Elements;

/// <summary>
/// Kaydırıcı (taslak .sl): iz, beyaz dolgu, solda simge. Basılı tutup sürükleme ve fare tekerleği değiştirir.
/// Sürüklerken dışarıdan gelen değer (ör. Windows'tan ses değişikliği) yok sayılır.
/// </summary>
internal sealed class SliderRow : PanelElement
{
    private const float TopMargin = 3, BottomMargin = 5;

    private readonly RoundRect _track, _fill;
    private readonly IconVisual _icon;
    private readonly Action<float> _onChange;
    private readonly bool _compact;
    private float _value;
    private bool _dragging;

    /// <param name="compact">true: kenar ve üst/alt boşluk yok (denetim merkezi kutusunun içinde).</param>
    public SliderRow(ShellHost host, Glyphs.Glyph icon, float value, Action<float> onChange, bool compact = false) : base(host)
    {
        _value = Math.Clamp(value, 0, 1);
        _onChange = onChange;
        _compact = compact;
        _track = new RoundRect(C);
        _fill = new RoundRect(C);
        float g = PanelMetrics.SliderIcon;
        _icon = new IconVisual(host, icon, default, new Vector2(g * icon.WidthDip / icon.HeightDip, g));
        Visual.Children.InsertAtTop(_track.Visual);
        Visual.Children.InsertAtTop(_fill.Visual);
        Visual.Children.InsertAtTop(_icon.Visual);
        Recolor();
    }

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

    public Glyphs.Glyph Glyph { set => _icon.Glyph = value; }

    private float InsetX => _compact ? 0 : PanelMetrics.RowPadX;
    private float TrackY => _compact ? 0 : TopMargin;
    private float TrackW => WidthDip - 2 * InsetX;

    protected override void OnLayout()
    {
        HeightDip = PanelMetrics.SliderH + (_compact ? 0 : TopMargin + BottomMargin);
        float h = PanelMetrics.SliderH;
        _track.Set(new Vector2(Px(InsetX), Px(TrackY)), new Vector2(Px(TrackW), Px(h)), Px(h / 2));
        _icon.Scale = Scale;
        _icon.Visual.Offset = PxOffset(InsetX + PanelMetrics.SliderIconInset, TrackY + (h - _icon.SizeDip.Y) / 2);
        LayoutFill();
    }

    private void LayoutFill()
    {
        if (WidthDip <= 0) return;
        float h = PanelMetrics.SliderH;
        float w = MathF.Max(h, _value * TrackW);
        _fill.Set(new Vector2(Px(InsetX), Px(TrackY)), new Vector2(Px(w), Px(h)), Px(h / 2));
    }

    public override void Recolor()
    {
        _track.Color = Colors.Track;
        _fill.Color = Colors.Fill;
        _icon.Color = Colors.SliderIcon;
    }

    public override PanelElement? HitTest(Vector2 local) =>
        local.X >= InsetX && local.X < InsetX + TrackW && local.Y >= 0 && local.Y < HeightDip ? this : null;

    private void SetFromPointer(Vector2 local)
    {
        _value = AudioRules.FromPointer(local.X - InsetX, TrackW);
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
        _value = AudioRules.Wheel(_value, delta);
        LayoutFill();
        _onChange(_value);
        return true;
    }

    public override void Dispose()
    {
        _track.Dispose();
        _fill.Dispose();
        _icon.Dispose();
        base.Dispose();
    }
}
