using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;
using TahoeShell.Text;
using Windows.UI.Composition;

namespace TahoeShell.ControlCenter.Tiles;

/// <summary>
/// Şu an çalan kutusu (taslak .np, iki satır yüksekliğinde): üstte kapak, başlık ve alt satır; altta geri,
/// oynat/duraklat ve ileri. Kapak yoksa taslaktaki degrade. Oturum yokken düğmeler soluk ve tıklanmaz.
/// </summary>
internal sealed class NowPlayingTile : GlassTile
{
    private const float ControlSize = 22, TextGap = 10, ControlHit = 36;

    private readonly MediaService _media;
    private readonly ContainerVisual _artHost;
    private readonly CompositionRoundedRectangleGeometry _artClip;
    private readonly SpriteVisual _gradient;
    private IconVisual? _art;
    private byte[]? _artBytes;
    private readonly TextVisual _title, _sub;
    private readonly IconVisual[] _buttons;
    private int _pressed = -1;

    public NowPlayingTile(ShellHost host, MediaService media) : base(host, new GlassShape.RoundedRect(PanelMetrics.TileRadius))
    {
        _media = media;
        _artHost = C.CreateContainerVisual();
        _artClip = C.CreateRoundedRectangleGeometry();
        _artHost.Clip = C.CreateGeometricClip(_artClip);
        Content.Children.InsertAtTop(_artHost);

        // Taslak .art: linear-gradient(135deg, #ff7a59, #c2378c 60%, #5b2bd6)
        var grad = C.CreateLinearGradientBrush();
        grad.StartPoint = Vector2.Zero;
        grad.EndPoint = Vector2.One;
        grad.ColorStops.Add(C.CreateColorGradientStop(0f, Windows.UI.Color.FromArgb(255, 0xff, 0x7a, 0x59)));
        grad.ColorStops.Add(C.CreateColorGradientStop(0.6f, Windows.UI.Color.FromArgb(255, 0xc2, 0x37, 0x8c)));
        grad.ColorStops.Add(C.CreateColorGradientStop(1f, Windows.UI.Color.FromArgb(255, 0x5b, 0x2b, 0xd6)));
        _gradient = C.CreateSpriteVisual();
        _gradient.Brush = grad;
        _artHost.Children.InsertAtTop(_gradient);

        _title = new TextVisual(host, "", PanelMetrics.TileTitleText, FontWeight.Semibold, default);
        _sub = new TextVisual(host, "", PanelMetrics.TileSubText, FontWeight.Regular, default);
        Content.Children.InsertAtTop(_title.Visual);
        Content.Children.InsertAtTop(_sub.Visual);

        _buttons =
        [
            new IconVisual(host, Glyphs.Previous, default, new Vector2(ControlSize)),
            new IconVisual(host, Glyphs.Play, default, new Vector2(ControlSize)),
            new IconVisual(host, Glyphs.Next, default, new Vector2(ControlSize)),
        ];
        foreach (var b in _buttons) Content.Children.InsertAtTop(b.Visual);

        media.Changed += Update;
        Update();
    }

    /// <summary>Kutunun yüksekliği ızgaradan verilir (iki kutu + aralık).</summary>
    public float FixedHeight { get; set; } = 100;

    protected override float MeasureHeight() => FixedHeight;

    private void Update()
    {
        _title.Text = _media.Title;
        _sub.Text = _media.Subtitle;
        _buttons[1].Glyph = _media.IsPlaying ? Glyphs.Pause : Glyphs.Play;
        if (!ReferenceEquals(_artBytes, _media.Artwork))
        {
            _artBytes = _media.Artwork;
            _art?.Visual.Parent?.Children.Remove(_art.Visual);
            _art?.Dispose();
            _art = null;
            if (_artBytes != null)
            {
                _art = new IconVisual(Host, _artBytes, new Vector2(PanelMetrics.Art));
                if (_art.ImageFailed) { _art.Dispose(); _art = null; }
                else _artHost.Children.InsertAtTop(_art.Visual);
            }
        }
        Recolor();
        Relayout();
    }

    private float ArtX => PanelMetrics.TilePad;
    private float ArtY => PanelMetrics.TilePad;

    private Vector2 ButtonCenter(int i)
    {
        // Taslak .ctl: justify-content:space-around → her düğme eşit genişlikte bir hücrenin ortasında.
        float pad = PanelMetrics.TilePad, cell = (WidthDip - 2 * pad) / 3;
        return new Vector2(pad + cell * (i + 0.5f), HeightDip - pad - ControlSize / 2);
    }

    protected override void LayoutContent()
    {
        float a = PanelMetrics.Art;
        _artHost.Offset = PxOffset(ArtX, ArtY);
        _artHost.Size = new Vector2(Px(a));
        _artClip.Size = new Vector2(Px(a));
        _artClip.CornerRadius = new Vector2(Px(PanelMetrics.ArtRadius));
        _gradient.Size = new Vector2(Px(a));
        if (_art != null) _art.Scale = Scale;

        float x = ArtX + a + TextGap, max = WidthDip - x - PanelMetrics.TilePad + 4;
        _title.Scale = _sub.Scale = Scale;
        _title.MaxWidthDip = _sub.MaxWidthDip = max;
        bool sub = _sub.Text.Length > 0;
        float total = _title.SizeDip.Y + (sub ? _sub.SizeDip.Y - 2 : 0);
        float y = ArtY + (a - total) / 2;
        _title.Visual.Offset = PxOffset(x, y);
        _sub.Visual.Offset = PxOffset(x, y + _title.SizeDip.Y - 2);
        _sub.Visual.IsVisible = sub;

        for (int i = 0; i < 3; i++)
        {
            _buttons[i].Scale = Scale;
            var c = ButtonCenter(i);
            _buttons[i].Visual.Offset = PxOffset(c.X - ControlSize / 2, c.Y - ControlSize / 2);
        }
    }

    public override void Recolor()
    {
        _title.Color = Style.Text;
        _sub.Color = WithAlpha(Style.Text, PanelMetrics.TileSubAlpha);
        // Taslak .ctl opacity .9; oturum yokken %40.
        byte alpha = _media.HasSession ? (byte)230 : (byte)102;
        for (int i = 0; i < 3; i++)
            _buttons[i].Color = WithAlpha(Style.Text, i == _pressed ? (byte)(alpha / 2) : alpha);
    }

    private int ButtonAt(Vector2 p)
    {
        if (!_media.HasSession) return -1;
        for (int i = 0; i < 3; i++)
            if (MathF.Abs(p.X - ButtonCenter(i).X) <= ControlHit / 2 && MathF.Abs(p.Y - ButtonCenter(i).Y) <= ControlHit / 2) return i;
        return -1;
    }

    public override PanelElement? HitTest(Vector2 local) => ButtonAt(local) >= 0 ? this : null;

    public override void OnPress(Vector2 local)
    {
        _pressed = ButtonAt(local);
        Recolor();
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        int b = _pressed;
        _pressed = -1;
        Recolor();
        if (!inside || b < 0 || ButtonAt(local) != b) return;
        _ = b switch
        {
            0 => _media.PreviousAsync(),
            1 => _media.TogglePlayPauseAsync(),
            _ => _media.NextAsync(),
        };
    }

    public override void Dispose()
    {
        _media.Changed -= Update;
        _art?.Dispose();
        _gradient.Dispose();
        _artHost.Dispose();
        _title.Dispose();
        _sub.Dispose();
        foreach (var b in _buttons) b.Dispose();
        base.Dispose();
    }
}
