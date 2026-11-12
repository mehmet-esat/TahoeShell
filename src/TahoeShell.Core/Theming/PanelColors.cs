namespace TahoeShell.Core.Theming;

/// <summary>Panel öğelerinin renkleri (1c-paneller-taslak.html, .stage değişkenleri).</summary>
public sealed record PanelColors(
    Rgba Track,
    Rgba Fill,
    Rgba Hover,
    Rgba Separator,
    Rgba IconOffBg,
    Rgba IconOffFg,
    Rgba IconOnBg,
    Rgba IconOnFg,
    Rgba SliderIcon)
{
    private static readonly Rgba Blue = new(0x2f, 0x6b, 0xff, 255);
    private static readonly Rgba White = new(255, 255, 255, 255);
    private static readonly Rgba SliderGlyph = new(0x8a, 0x8a, 0x92, 255);

    public static PanelColors Dark { get; } = new(
        Track: new(255, 255, 255, 36),      // .14
        Fill: new(0xf5, 0xf5, 0xf7, 255),
        Hover: new(255, 255, 255, 31),      // .12
        Separator: new(255, 255, 255, 36),  // .14
        IconOffBg: new(255, 255, 255, 36),  // .14
        IconOffFg: new(0xf5, 0xf5, 0xf7, 255),
        IconOnBg: Blue,
        IconOnFg: White,
        SliderIcon: SliderGlyph);

    public static PanelColors Light { get; } = new(
        Track: new(0, 0, 0, 26),            // .10
        Fill: White,
        Hover: new(0, 0, 0, 15),            // .06
        Separator: new(0, 0, 0, 31),        // .12
        IconOffBg: new(0, 0, 0, 20),        // .08
        IconOffFg: new(0x1d, 0x1d, 0x1f, 255),
        IconOnBg: Blue,
        IconOnFg: White,
        SliderIcon: SliderGlyph);

    public static PanelColors For(ThemeMode mode) => mode == ThemeMode.Dark ? Dark : Light;
}
