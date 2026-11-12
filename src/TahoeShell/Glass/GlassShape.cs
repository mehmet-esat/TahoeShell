using System.Numerics;

namespace TahoeShell.Glass;

/// <summary>Cam yüzeyin şekli.</summary>
internal abstract record GlassShape
{
    /// <summary>Hap: köşe yarıçapı yüksekliğin yarısı.</summary>
    public sealed record Pill : GlassShape;

    /// <summary>Yuvarlak köşeli dikdörtgen; yarıçap DIP.</summary>
    public sealed record RoundedRect(float RadiusDip) : GlassShape;

    /// <summary>Daire: kısa kenarın yarısı.</summary>
    public sealed record Circle : GlassShape;

    /// <summary>Piksel cinsinden köşe yarıçapı.</summary>
    public float RadiusPx(Vector2 sizePx, float scale) => this switch
    {
        RoundedRect r => MathF.Min(r.RadiusDip * scale, MathF.Min(sizePx.X, sizePx.Y) / 2),
        _ => MathF.Min(sizePx.X, sizePx.Y) / 2,
    };
}
