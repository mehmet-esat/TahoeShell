using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Text;
using Windows.UI.Composition;

namespace TahoeShell.Panels.Elements;

/// <summary>
/// Panel başlığı (taslak .hd): kalın başlık, isteğe bağlı sağda aç/kapa anahtarı (.sw) ve isteğe bağlı solda
/// geri oku (ayrıntı görünümlerinde "‹ Bluetooth"). Anahtar ve geri bölgesi ayrı ayrı tıklanır.
/// </summary>
internal sealed class SwitchHeader : PanelElement
{
    private readonly TextVisual _title;
    private readonly IconVisual? _back;
    private readonly RoundRect? _track, _knob;
    private readonly Action<bool>? _onToggle;
    private readonly Action? _onBack;
    private bool _on, _busy, _pressedSwitch, _pressedBack;

    public SwitchHeader(ShellHost host, string title, bool? on = null, Action<bool>? onToggle = null, Action? onBack = null)
        : base(host)
    {
        _onToggle = onToggle;
        _onBack = onBack;
        if (onBack != null)
        {
            _back = new IconVisual(host, Glyphs.Back, default, new Vector2(PanelMetrics.GlyphSmall));
            Visual.Children.InsertAtTop(_back.Visual);
        }
        _title = new TextVisual(host, title, PanelMetrics.TitleText, FontWeight.Semibold, default);
        Visual.Children.InsertAtTop(_title.Visual);
        if (on is { } value)
        {
            _on = value;
            _track = new RoundRect(C);
            _knob = new RoundRect(C);
            Visual.Children.InsertAtTop(_track.Visual);
            Visual.Children.InsertAtTop(_knob.Visual);
        }
        Recolor();
    }

    public bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            Recolor();
            MoveKnob(animate: true);
        }
    }

    /// <summary>İşlem sürerken anahtar soluk ve tıklanmaz.</summary>
    public bool Busy { get => _busy; set { _busy = value; Recolor(); } }

    private float BackWidth => _back != null ? PanelMetrics.GlyphSmall + 3 : 0;

    protected override void OnLayout()
    {
        HeightDip = PanelMetrics.HeaderHeight;
        float x = PanelMetrics.RowPadX;
        if (_back != null)
        {
            _back.Scale = Scale;
            _back.Visual.Offset = PxOffset(x - 3, (HeightDip - PanelMetrics.GlyphSmall) / 2);
        }
        _title.Scale = Scale;
        _title.MaxWidthDip = WidthDip - 2 * x - BackWidth - (_track != null ? PanelMetrics.SwitchW + 8 : 0);
        _title.Visual.Offset = PxOffset(x + BackWidth, (HeightDip - _title.SizeDip.Y) / 2);
        if (_track != null)
        {
            var r = SwitchRect();
            _track.Set(new Vector2(Px(r.X), Px(r.Y)), new Vector2(Px(PanelMetrics.SwitchW), Px(PanelMetrics.SwitchH)), Px(PanelMetrics.SwitchH / 2));
            MoveKnob(animate: false);
        }
    }

    private Vector2 SwitchRect() =>
        new(WidthDip - PanelMetrics.RowPadX - PanelMetrics.SwitchW, (HeightDip - PanelMetrics.SwitchH) / 2);

    private void MoveKnob(bool animate)
    {
        if (_knob is null) return;
        var r = SwitchRect();
        float pad = (PanelMetrics.SwitchH - PanelMetrics.Knob) / 2;
        float kx = _on ? r.X + PanelMetrics.SwitchW - pad - PanelMetrics.Knob : r.X + pad;
        var size = new Vector2(Px(PanelMetrics.Knob));
        var target = new Vector3(Px(kx), Px(r.Y + pad), 0);
        _knob.Set(new Vector2(_knob.Visual.Offset.X, target.Y), size, size.X / 2);
        if (animate)
        {
            var a = C.CreateVector3KeyFrameAnimation();
            a.InsertKeyFrame(1, target);
            a.Duration = TimeSpan.FromMilliseconds(200);
            _knob.Visual.StartAnimation("Offset", a);
        }
        else _knob.Visual.Offset = target;
    }

    public override void Recolor()
    {
        var text = Style.Text;
        _title.Color = text;
        if (_back != null) _back.Color = text;
        if (_track != null && _knob != null)
        {
            var track = _on ? Colors.IconOnBg : Colors.Track;
            _track.Color = _busy ? WithAlpha(track, 150) : track;
            _knob.Color = new(255, 255, 255, 255);
        }
    }

    private bool InSwitch(Vector2 p)
    {
        if (_track is null) return false;
        var r = SwitchRect();
        return p.X >= r.X - 4 && p.X < r.X + PanelMetrics.SwitchW + 4 && p.Y >= 0 && p.Y < HeightDip;
    }

    private bool InBack(Vector2 p) =>
        _back != null && p.X < PanelMetrics.RowPadX + BackWidth + _title.SizeDip.X && Contains(p);

    public override PanelElement? HitTest(Vector2 local) => InSwitch(local) || InBack(local) ? this : null;

    public override void OnPress(Vector2 local)
    {
        _pressedSwitch = InSwitch(local);
        _pressedBack = InBack(local);
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (!inside) return;
        if (_pressedSwitch && InSwitch(local) && !_busy) _onToggle?.Invoke(!_on);
        else if (_pressedBack && InBack(local)) _onBack?.Invoke();
    }

    public override void Dispose()
    {
        _title.Dispose();
        _back?.Dispose();
        _track?.Dispose();
        _knob?.Dispose();
        base.Dispose();
    }
}
