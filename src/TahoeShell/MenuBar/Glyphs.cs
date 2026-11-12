namespace TahoeShell.MenuBar;

/// <summary>
/// Menü çubuğu simgeleri: onaylı taslaktaki (docs/superpowers/specs/assets/temel-asama-taslak.html, .mb)
/// SVG yollarının birebir kopyası. <c>{c}</c> renk yer tutucusudur.
/// </summary>
internal static class Glyphs
{
    public sealed record Glyph(string Svg, float WidthDip, float HeightDip);

    public static readonly Glyph Logo = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" fill="none" stroke="{c}" stroke-width="2.4"/><circle cx="12" cy="12" r="3.2" fill="{c}"/></svg>""",
        15, 15);

    public static readonly Glyph WiFi = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><path fill="{c}" d="M12 15.5a1.8 1.8 0 1 1 0 .01zM5.6 9.4a9 9 0 0 1 12.8 0l-1.6 1.6a6.8 6.8 0 0 0-9.6 0zM2 5.8a14 14 0 0 1 20 0l-1.6 1.6a11.7 11.7 0 0 0-16.8 0z"/></svg>""",
        18.7f, 14);

    public static readonly Glyph Volume = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><path fill="{c}" d="M3 6h4l5-4v14l-5-4H3zM15 5.5a5 5 0 0 1 0 7l-1-1a3.6 3.6 0 0 0 0-5zM17.6 3a8.6 8.6 0 0 1 0 12l-1-1a7.2 7.2 0 0 0 0-10z"/></svg>""",
        18.7f, 14);

    public static readonly Glyph ControlCenter = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><rect x="2" y="2" width="20" height="6" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><circle cx="17" cy="5" r="2" fill="{c}"/><rect x="2" y="10" width="20" height="6" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><circle cx="7" cy="13" r="2" fill="{c}"/></svg>""",
        18.7f, 14);
}
