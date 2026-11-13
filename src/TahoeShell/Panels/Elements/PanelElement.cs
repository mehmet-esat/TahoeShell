using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using Windows.UI.Composition;

namespace TahoeShell.Panels.Elements;

/// <summary>
/// Panel içeriğinin yapı taşı. Konumlar DIP; <see cref="OriginDip"/> panel içeriğinin sol üstüne göre öğenin
/// sol üstüdür (kapsayıcı, çocuğunu yerleştirmeden önce ayarlar). Fare olayları öğeye yerel konumla gelir.
/// </summary>
internal abstract class PanelElement : IDisposable
{
    protected PanelElement(ShellHost host)
    {
        Host = host;
        Visual = host.Compositor.CreateContainerVisual();
    }

    protected ShellHost Host { get; }
    protected Compositor C => Host.Compositor;
    protected GlassStyle Style => Themes.For(Host.Theme);
    protected PanelColors Colors => PanelColors.For(Host.Theme);

    public ContainerVisual Visual { get; }
    public float WidthDip { get; private set; }
    public float HeightDip { get; protected set; }
    public float Scale { get; private set; } = 1;
    public Vector2 OriginDip { get; set; }

    public void Layout(float widthDip, float scale)
    {
        WidthDip = widthDip;
        Scale = scale;
        OnLayout();
    }

    /// <summary>Son genişlik ve ölçekle yeniden yerleştirir (metin değişince).</summary>
    protected void Relayout() { if (WidthDip > 0) OnLayout(); }

    protected abstract void OnLayout();

    /// <summary>Tema değişince renkleri yeniden uygular.</summary>
    public virtual void Recolor() { }

    /// <summary>Yerel konumdaki etkileşimli öğe (yoksa null).</summary>
    public virtual PanelElement? HitTest(Vector2 local) => null;

    public virtual void OnHover(bool on) { }
    public virtual void OnPress(Vector2 local) { }
    public virtual void OnDrag(Vector2 local) { }
    public virtual void OnRelease(Vector2 local, bool inside) { }
    public virtual bool OnWheel(int delta) => false;

    protected float Px(float dip) => MathF.Round(dip * Scale);
    protected Vector3 PxOffset(float xDip, float yDip) => new(Px(xDip), Px(yDip), 0);
    protected bool Contains(Vector2 p) => p.X >= 0 && p.Y >= 0 && p.X < WidthDip && p.Y < HeightDip;

    protected static Rgba WithAlpha(Rgba c, byte a) => new(c.R, c.G, c.B, (byte)(c.A * a / 255));

    /// <summary>Atıldı mı (panel penceresi basılı öğeyi yeniden düzende tutup tutmayacağına buna göre karar verir).</summary>
    public bool IsDisposed { get; private set; }

    public virtual void Dispose()
    {
        IsDisposed = true;
        Visual.Dispose();
    }
}

/// <summary>Düz renkli yuvarlak dikdörtgen (satır vurgusu, simge dairesi, kaydırıcı izi).</summary>
internal sealed class RoundRect : IDisposable
{
    private readonly CompositionRoundedRectangleGeometry _geometry;
    private readonly CompositionColorBrush _brush;

    public ShapeVisual Visual { get; }

    public RoundRect(Compositor c)
    {
        _geometry = c.CreateRoundedRectangleGeometry();
        _brush = c.CreateColorBrush();
        // Renk değişimleri (aç/kapa dairesi, satır vurgusu, hover) bir anda değil 150 ms'de geçer (macOS gibi).
        var anim = c.CreateColorKeyFrameAnimation();
        anim.Target = "Color";
        anim.InsertExpressionKeyFrame(1, "this.FinalValue");
        anim.Duration = TimeSpan.FromMilliseconds(150);
        var implicitAnims = c.CreateImplicitAnimationCollection();
        implicitAnims["Color"] = anim;
        _brush.ImplicitAnimations = implicitAnims;
        var shape = c.CreateSpriteShape(_geometry);
        shape.FillBrush = _brush;
        Visual = c.CreateShapeVisual();
        Visual.Shapes.Add(shape);
    }

    public Rgba Color { set => _brush.Color = value.ToColor(); }

    /// <summary>Konum, boyut ve köşe yarıçapı piksel.</summary>
    public void Set(Vector2 offsetPx, Vector2 sizePx, float radiusPx)
    {
        Visual.Offset = new Vector3(offsetPx, 0);
        Visual.Size = sizePx;
        _geometry.Size = sizePx;
        _geometry.CornerRadius = new Vector2(MathF.Min(radiusPx, MathF.Min(sizePx.X, sizePx.Y) / 2));
    }

    public void Dispose() => Visual.Dispose();
}
