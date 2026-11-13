using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using Windows.UI;
using Windows.UI.Composition;

namespace TahoeShell.Glass;

/// <summary>
/// Liquid Glass yüzeyi (spec 7.2). Katman sırası: gölge → arka plan bulanıklığı (doygunluk/parlaklık
/// efektli, şekle kırpılmış) → tint → üst parlama → kenar ışığı → <see cref="Content"/>.
/// Tüm değerler <see cref="GlassStyle"/>'dan gelir; tema değişince 250 ms'de yumuşak geçer.
/// </summary>
internal sealed class GlassSurface : IDisposable
{
    private static readonly TimeSpan TransitionDuration = TimeSpan.FromMilliseconds(250);
    private static readonly Dictionary<(float, float), CompositionEffectFactory> Factories = [];

    private readonly ShellHost _host;
    private readonly Compositor _c;
    private readonly GlassShape _shape;

    private readonly CompositionRoundedRectangleGeometry _clipGeometry;
    private readonly CompositionRoundedRectangleGeometry _edgeGeometry;
    private readonly CompositionRoundedRectangleGeometry _maskGeometry;
    private readonly ShapeVisual _maskShape;
    private readonly CompositionVisualSurface _maskSurface;
    private readonly DropShadow _shadow;
    private readonly SpriteVisual _shadowSprite, _backdrop, _tint, _glow;
    private readonly ShapeVisual _edge;
    private readonly CompositionColorGradientStop _tintTop, _tintBottom, _glowStop, _edgeStrong, _edgeWeak;
    private readonly CompositionColorBrush _fallback;
    private CompositionEffectBrush? _effectBrush;     // tema/saydamlık değişince eskisi hemen bırakılır
    private CompositionBackdropBrush? _hostBackdrop;

    private GlassStyle _style;
    private Vector2 _sizeDip;
    private float _scale = 1;

    public ContainerVisual Visual { get; }

    /// <summary>Camın üstündeki içerik (metin, ikon). Koordinatlar piksel, yüzeyin sol üstüne göre.</summary>
    public ContainerVisual Content { get; }

    public GlassSurface(ShellHost host, GlassShape shape)
    {
        _host = host;
        _c = host.Compositor;
        _shape = shape;
        _style = Themes.For(host.Theme);

        Visual = _c.CreateContainerVisual();

        // 1) Gölge: şekle uyan maske
        _maskGeometry = _c.CreateRoundedRectangleGeometry();
        _maskShape = _c.CreateShapeVisual();
        var maskSprite = _c.CreateSpriteShape(_maskGeometry);
        maskSprite.FillBrush = _c.CreateColorBrush(Color.FromArgb(255, 0, 0, 0));
        _maskShape.Shapes.Add(maskSprite);
        _maskSurface = _c.CreateVisualSurface();
        _maskSurface.SourceVisual = _maskShape;
        _shadow = _c.CreateDropShadow();
        _shadow.Mask = _c.CreateSurfaceBrush(_maskSurface);
        _shadowSprite = _c.CreateSpriteVisual();
        _shadowSprite.Shadow = _shadow;
        Visual.Children.InsertAtTop(_shadowSprite);

        // 2–4) Kırpılmış katmanlar
        _clipGeometry = _c.CreateRoundedRectangleGeometry();
        _fallback = _c.CreateColorBrush();
        _backdrop = ClippedSprite(null);
        Visual.Children.InsertAtTop(_backdrop);

        var tint = _c.CreateLinearGradientBrush();
        tint.StartPoint = Vector2.Zero;
        tint.EndPoint = Vector2.One;
        _tintTop = _c.CreateColorGradientStop(0, default);
        _tintBottom = _c.CreateColorGradientStop(1, default);
        tint.ColorStops.Add(_tintTop);
        tint.ColorStops.Add(_tintBottom);
        _tint = ClippedSprite(tint);
        Visual.Children.InsertAtTop(_tint);

        var glow = _c.CreateRadialGradientBrush();
        glow.EllipseCenter = new Vector2(0.2f, 0f);   // taslak: radial-gradient(120% 60% at 20% 0%)
        glow.EllipseRadius = new Vector2(1.2f, 0.6f);
        _glowStop = _c.CreateColorGradientStop(0, default);
        glow.ColorStops.Add(_glowStop);
        glow.ColorStops.Add(_c.CreateColorGradientStop(0.55f, Color.FromArgb(0, 255, 255, 255)));
        _glow = ClippedSprite(glow);
        Visual.Children.InsertAtTop(_glow);

        // 5) Kenar ışığı: 1 px, sol üst parlak → sağ alt sönük
        _edgeGeometry = _c.CreateRoundedRectangleGeometry();
        var edgeBrush = _c.CreateLinearGradientBrush();
        edgeBrush.StartPoint = Vector2.Zero;
        edgeBrush.EndPoint = Vector2.One;
        _edgeStrong = _c.CreateColorGradientStop(0, default);
        _edgeWeak = _c.CreateColorGradientStop(1, default);
        edgeBrush.ColorStops.Add(_edgeStrong);
        edgeBrush.ColorStops.Add(_edgeWeak);
        var edgeShape = _c.CreateSpriteShape(_edgeGeometry);
        edgeShape.StrokeBrush = edgeBrush;
        _edge = _c.CreateShapeVisual();
        _edge.Shapes.Add(edgeShape);
        Visual.Children.InsertAtTop(_edge);

        // 6) İçerik
        Content = _c.CreateContainerVisual();
        Visual.Children.InsertAtTop(Content);

        ApplyColors(_style, animate: false);
        ApplyBackdrop();

        host.ThemeChanged += OnThemeChanged;
        host.TransparencyChanged += ApplyBackdrop;
    }

    /// <summary>Yüzey boyutu (DIP).</summary>
    public Vector2 SizeDip
    {
        get => _sizeDip;
        set { _sizeDip = value; Layout(); }
    }

    public float Scale
    {
        get => _scale;
        set { _scale = value; Layout(); }
    }

    public GlassStyle Style => _style;

    /// <summary>Tema değerlerini uygular (geçiş animasyonlu).</summary>
    public void ApplyStyle(GlassStyle style)
    {
        _style = style;
        ApplyColors(style, animate: true);
        ApplyBackdrop();
        Layout();
    }

    private void OnThemeChanged() => ApplyStyle(Themes.For(_host.Theme));

    private SpriteVisual ClippedSprite(CompositionBrush? brush)
    {
        var s = _c.CreateSpriteVisual();
        s.Brush = brush;
        s.Clip = _c.CreateGeometricClip(_clipGeometry);
        return s;
    }

    private void Layout()
    {
        Vector2 size = _sizeDip * _scale;
        float r = _shape.RadiusPx(size, _scale);

        Visual.Size = size;
        foreach (var v in new Visual[] { _shadowSprite, _backdrop, _tint, _glow, _edge, Content, _maskShape })
            v.Size = size;

        _clipGeometry.Size = size;
        _clipGeometry.CornerRadius = new Vector2(r);
        _maskGeometry.Size = size;
        _maskGeometry.CornerRadius = new Vector2(r);
        _maskSurface.SourceSize = size;

        float half = 0.5f * _scale;
        _edgeGeometry.Offset = new Vector2(half);
        // Boyut henüz verilmemişken (ölçek önce ayarlanırsa) eksi boyut Composition'da istisnadır.
        _edgeGeometry.Size = Vector2.Max(Vector2.Zero, size - new Vector2(_scale));
        _edgeGeometry.CornerRadius = new Vector2(MathF.Max(0, r - half));
        ((CompositionSpriteShape)_edge.Shapes[0]).StrokeThickness = _scale;

        _shadow.BlurRadius = _style.ShadowBlur * _scale;
        _shadow.Offset = new Vector3(0, _style.ShadowOffsetY * _scale, 0);
    }

    private void ApplyColors(GlassStyle s, bool animate)
    {
        Set(_tintTop, s.TintTop);
        Set(_tintBottom, s.TintBottom);
        Set(_glowStop, s.TopGlow);
        Set(_edgeStrong, s.EdgeLightStrong);
        Set(_edgeWeak, s.EdgeLightWeak);
        Set(_fallback, s.FallbackFill);
        Set(_shadow, s.ShadowColor);

        void Set(CompositionObject target, Rgba value)
        {
            Color color = value.ToColor();
            if (!animate)
            {
                switch (target)
                {
                    case CompositionColorGradientStop g: g.Color = color; break;
                    case CompositionColorBrush b: b.Color = color; break;
                    case DropShadow d: d.Color = color; break;
                }
                return;
            }
            // Tek anahtar kare: animasyon o anki (belki yarıda kalmış) değerden yeni hedefe gider.
            var anim = _c.CreateColorKeyFrameAnimation();
            anim.InsertKeyFrame(1, color);
            anim.Duration = TransitionDuration;
            anim.InterpolationColorSpace = CompositionColorSpace.Rgb;
            target.StartAnimation("Color", anim);
        }
    }

    /// <summary>Saydamlık açıksa efektli host backdrop, kapalıysa yarı saydam düz dolgu.</summary>
    private void ApplyBackdrop()
    {
        if (!_host.TransparencyEnabled)
        {
            _backdrop.Brush = _fallback;
            ReleaseEffectBrush();
            return;
        }
        var key = (_style.Saturation, _style.Brightness);
        if (!Factories.TryGetValue(key, out var factory))
        {
            factory = ColorMatrixEffect.CreateFactory(_c, "Backdrop",
                ColorMatrixEffect.SaturationBrightness(_style.Saturation, _style.Brightness));
            Factories[key] = factory;
        }
        var brush = factory.CreateBrush();
        var hostBackdrop = _c.CreateHostBackdropBrush();
        brush.SetSourceParameter("Backdrop", hostBackdrop);
        _backdrop.Brush = brush;
        ReleaseEffectBrush();
        _effectBrush = brush;
        _hostBackdrop = hostBackdrop;
    }

    private void ReleaseEffectBrush()
    {
        _effectBrush?.Dispose();
        _hostBackdrop?.Dispose();
        _effectBrush = null;
        _hostBackdrop = null;
    }

    public void Dispose()
    {
        _host.ThemeChanged -= OnThemeChanged;
        _host.TransparencyChanged -= ApplyBackdrop;
        Visual.Dispose();
        ReleaseEffectBrush();
    }
}
