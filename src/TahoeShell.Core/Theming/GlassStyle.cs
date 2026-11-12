namespace TahoeShell.Core.Theming;

/// <summary>Bir temadaki tüm Liquid Glass değerleri. Uzunluklar DIP cinsinden.</summary>
public sealed record GlassStyle(
    Rgba TintTop,
    Rgba TintBottom,
    Rgba EdgeLightStrong,
    Rgba EdgeLightWeak,
    Rgba TopGlow,
    Rgba ShadowColor,
    float ShadowBlur,
    float ShadowOffsetY,
    float BlurAmount,
    float Saturation,
    float Brightness,
    Rgba FallbackFill,
    Rgba Text,
    Rgba TextSecondary,
    Rgba Accent)
{
    /// <summary>İki tema arasında aradeğer (tema geçiş animasyonu için).</summary>
    public static GlassStyle Lerp(GlassStyle a, GlassStyle b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        if (t == 0) return a;
        if (t == 1) return b;
        float F(float x, float y) => (float)(x + (y - x) * t);
        return new GlassStyle(
            Rgba.Lerp(a.TintTop, b.TintTop, t),
            Rgba.Lerp(a.TintBottom, b.TintBottom, t),
            Rgba.Lerp(a.EdgeLightStrong, b.EdgeLightStrong, t),
            Rgba.Lerp(a.EdgeLightWeak, b.EdgeLightWeak, t),
            Rgba.Lerp(a.TopGlow, b.TopGlow, t),
            Rgba.Lerp(a.ShadowColor, b.ShadowColor, t),
            F(a.ShadowBlur, b.ShadowBlur),
            F(a.ShadowOffsetY, b.ShadowOffsetY),
            F(a.BlurAmount, b.BlurAmount),
            F(a.Saturation, b.Saturation),
            F(a.Brightness, b.Brightness),
            Rgba.Lerp(a.FallbackFill, b.FallbackFill, t),
            Rgba.Lerp(a.Text, b.Text, t),
            Rgba.Lerp(a.TextSecondary, b.TextSecondary, t),
            Rgba.Lerp(a.Accent, b.Accent, t));
    }
}
