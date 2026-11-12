namespace TahoeShell.Core.Theming;

/// <summary>
/// Onaylanan tema değerleri (docs/superpowers/specs/assets/koyu-mod-taslak.html):
/// açık = "Açık · koyu yazı", koyu = "Koyu".
/// </summary>
public static class Themes
{
    private static readonly Rgba Blue = new(0x2f, 0x6b, 0xff, 255);

    public static GlassStyle Light { get; } = new(
        TintTop: new(255, 255, 255, 158),        // .62
        TintBottom: new(255, 255, 255, 102),     // .40
        EdgeLightStrong: new(255, 255, 255, 242), // .95
        EdgeLightWeak: new(255, 255, 255, 115),  // .45
        TopGlow: new(255, 255, 255, 102),        // .40
        ShadowColor: new(15, 10, 90, 56),        // .22
        ShadowBlur: 30,
        ShadowOffsetY: 10,
        BlurAmount: 18,
        Saturation: 1.7f,
        Brightness: 1.12f,
        FallbackFill: new(246, 246, 248, 235),
        Text: new(0x1d, 0x1d, 0x1f, 255),
        TextSecondary: new(0x1d, 0x1d, 0x1f, 184), // .72
        Accent: Blue);

    public static GlassStyle Dark { get; } = new(
        TintTop: new(44, 44, 52, 158),           // .62
        TintBottom: new(22, 22, 28, 122),        // .48
        EdgeLightStrong: new(255, 255, 255, 97), // .38
        EdgeLightWeak: new(255, 255, 255, 26),   // .10
        TopGlow: new(255, 255, 255, 26),         // .10
        ShadowColor: new(0, 0, 0, 115),          // .45
        ShadowBlur: 30,
        ShadowOffsetY: 10,
        BlurAmount: 18,
        Saturation: 1.5f,
        Brightness: 0.82f,
        FallbackFill: new(36, 36, 44, 235),
        Text: new(0xf5, 0xf5, 0xf7, 255),
        TextSecondary: new(0xf5, 0xf5, 0xf7, 184),
        Accent: Blue);

    public static GlassStyle For(ThemeMode mode) => mode == ThemeMode.Dark ? Dark : Light;
}

/// <summary>Köşe yarıçapları (DIP). Hap = yükseklik / 2.</summary>
public static class Radii
{
    public const float Menu = 12, Panel = 22, Tile = 16;
}
