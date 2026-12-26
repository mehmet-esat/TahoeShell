namespace TahoeShell.MenuBar;

/// <summary>
/// Menü çubuğu simgeleri: onaylı taslaktaki (docs/superpowers/specs/assets/temel-asama-taslak.html, .mb)
/// SVG yollarının birebir kopyası. <c>{c}</c> renk yer tutucusudur.
/// </summary>
internal static class Glyphs
{
    public sealed record Glyph(string Svg, float WidthDip, float HeightDip);

    /// <summary>Apple simgesi (kullanıcı isteği, 2026-11-13; önceki daire logo yerine).</summary>
    public static readonly Glyph Logo = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><path fill="{c}" d="M16.6 12.7c0-2.3 1.9-3.4 2-3.5-1.1-1.6-2.8-1.8-3.4-1.8-1.4-.1-2.8.9-3.5.9-.7 0-1.8-.9-3-.8-1.5 0-3 .9-3.8 2.3-1.6 2.8-.4 7 1.2 9.3.8 1.1 1.7 2.4 2.9 2.3 1.2 0 1.6-.7 3-.7s1.8.7 3 .7c1.3 0 2-1.1 2.8-2.3.9-1.3 1.2-2.5 1.3-2.6-.1 0-2.5-.9-2.5-3.8zM14.4 5.9c.6-.8 1.1-1.8 1-2.9-.9 0-2.1.6-2.7 1.4-.6.7-1.1 1.8-1 2.8 1 .1 2.1-.5 2.7-1.3z"/></svg>""",
        16, 16);

    public static readonly Glyph WiFi = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><path fill="{c}" d="M12 15.5a1.8 1.8 0 1 1 0 .01zM5.6 9.4a9 9 0 0 1 12.8 0l-1.6 1.6a6.8 6.8 0 0 0-9.6 0zM2 5.8a14 14 0 0 1 20 0l-1.6 1.6a11.7 11.7 0 0 0-16.8 0z"/></svg>""",
        18.7f, 14);

    public static readonly Glyph Volume = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><path fill="{c}" d="M3 6h4l5-4v14l-5-4H3zM15 5.5a5 5 0 0 1 0 7l-1-1a3.6 3.6 0 0 0 0-5zM17.6 3a8.6 8.6 0 0 1 0 12l-1-1a7.2 7.2 0 0 0 0-10z"/></svg>""",
        18.7f, 14);

    public static readonly Glyph ControlCenter = new(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18"><rect x="2" y="2" width="20" height="6" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><circle cx="17" cy="5" r="2" fill="{c}"/><rect x="2" y="10" width="20" height="6" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><circle cx="7" cy="13" r="2" fill="{c}"/></svg>""",
        18.7f, 14);

    // ---- 1c: ağ simgesi bağlantıya göre (spec 7.3), panel ve denetim merkezi simgeleri ----
    // Kaynak: docs/superpowers/specs/assets/1c-paneller-taslak.html (<symbol>) ve koyu-mod-taslak.html (.cc).

    private const string WiFiDot = "M12 15.5a1.8 1.8 0 1 1 0 .01z";
    private const string WiFiMid = "M5.6 9.4a9 9 0 0 1 12.8 0l-1.6 1.6a6.8 6.8 0 0 0-9.6 0z";
    private const string WiFiOuter = "M2 5.8a14 14 0 0 1 20 0l-1.6 1.6a11.7 11.7 0 0 0-16.8 0z";

    private static Glyph Bar(string body) => new($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 18">{body}</svg>""", 18.7f, 14);
    private static Glyph Square(string body) => new($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24">{body}</svg>""", 24, 24);

    public static readonly Glyph Ethernet = Bar(
        """<path fill="{c}" d="M7.5 3.5 2 9l5.5 5.5 1.4-1.4L4.8 9l4.1-4.1zM16.5 3.5 22 9l-5.5 5.5-1.4-1.4L19.2 9l-4.1-4.1z"/><circle fill="{c}" cx="8.8" cy="9" r="1.4"/><circle fill="{c}" cx="12" cy="9" r="1.4"/><circle fill="{c}" cx="15.2" cy="9" r="1.4"/>""");
    public static readonly Glyph WiFi1 = Bar($$"""<path fill="{c}" d="{{WiFiDot}}"/><path fill="{c}" opacity="0.3" d="{{WiFiMid}}{{WiFiOuter}}"/>""");
    public static readonly Glyph WiFi2 = Bar($$"""<path fill="{c}" d="{{WiFiDot}}{{WiFiMid}}"/><path fill="{c}" opacity="0.3" d="{{WiFiOuter}}"/>""");
    public static readonly Glyph WiFiDisconnected = Bar($$"""<path fill="{c}" opacity="0.35" d="{{WiFiDot}}{{WiFiMid}}{{WiFiOuter}}"/>""");
    public static readonly Glyph WiFiOff = Bar($$"""<path fill="{c}" opacity="0.35" d="{{WiFiDot}}{{WiFiMid}}{{WiFiOuter}}"/><path stroke="{c}" stroke-width="2" stroke-linecap="round" d="M3 1.5 21 16.5"/>""");

    public static readonly Glyph Check = Square("""<path fill="{c}" d="M9.5 16.2 5.3 12l-1.4 1.4 5.6 5.6L20.1 8.4 18.7 7z"/>""");
    public static readonly Glyph Lock = Square("""<path fill="{c}" d="M7 10V7a5 5 0 0 1 10 0v3h1.5v11h-13V10zm2 0h6V7a3 3 0 0 0-6 0z"/>""");
    public static readonly Glyph Chevron = Square("""<path fill="{c}" d="M9 5.5 15.5 12 9 18.5 7.6 17.1 12.7 12 7.6 6.9z"/>""");
    public static readonly Glyph Back = Square("""<path fill="{c}" d="M15 5.5 8.5 12l6.5 6.5 1.4-1.4L11.3 12l5.1-5.1z"/>""");
    public static readonly Glyph Spinner = Square("""<circle cx="12" cy="12" r="9" fill="none" stroke="{c}" stroke-opacity="0.25" stroke-width="2.6"/><path d="M12 3a9 9 0 0 1 9 9" fill="none" stroke="{c}" stroke-width="2.6" stroke-linecap="round"/>""");
    public static readonly Glyph Sun = Square("""<circle fill="{c}" cx="12" cy="12" r="4.2"/><path fill="{c}" d="M11 1.5h2v3h-2zM11 19.5h2v3h-2zM1.5 11h3v2h-3zM19.5 11h3v2h-3zM4.2 5.6l1.4-1.4 2.1 2.1-1.4 1.4zM16.3 17.7l1.4-1.4 2.1 2.1-1.4 1.4zM4.2 18.4l2.1-2.1 1.4 1.4-2.1 2.1zM16.3 6.3l2.1-2.1 1.4 1.4-2.1 2.1z"/>""");
    public static readonly Glyph Speaker = Square("""<rect fill="{c}" x="5" y="2" width="14" height="20" rx="3"/>""");
    public static readonly Glyph Headphones = Square("""<path fill="{c}" d="M12 3a9 9 0 0 0-9 9v6a3 3 0 0 0 3 3h2v-8H5v-1a7 7 0 0 1 14 0v1h-3v8h2a3 3 0 0 0 3-3v-6a9 9 0 0 0-9-9z"/>""");
    public static readonly Glyph Display = Square("""<path fill="{c}" d="M3 4h18v12H3zM9 18h6v2H9z"/>""");
    public static readonly Glyph Keyboard = Square("""<path fill="{c}" fill-rule="evenodd" d="M2 6h20v12H2zm3 3v2h2V9zm4 0v2h2V9zm4 0v2h2V9zm4 0v2h2V9zM7 13v2h10v-2z"/>""");
    public static readonly Glyph Mouse = Square("""<path fill="{c}" fill-rule="evenodd" d="M12 2a6 6 0 0 0-6 6v8a6 6 0 0 0 12 0V8a6 6 0 0 0-6-6zM11 5h2v4h-2z"/>""");
    public static readonly Glyph Phone = Square("""<path fill="{c}" fill-rule="evenodd" d="M7 2h10a1.5 1.5 0 0 1 1.5 1.5v17A1.5 1.5 0 0 1 17 22H7a1.5 1.5 0 0 1-1.5-1.5v-17A1.5 1.5 0 0 1 7 2zm3 16.5h4v1.5h-4z"/>""");

    /// <summary>Telefondan gelen bildirimin rozetindeki telefon.</summary>
    public static readonly Glyph PhoneOutline = Square("""<rect x="6" y="2" width="12" height="20" rx="2.8" fill="none" stroke="{c}" stroke-width="1.9"/><path d="M10.6 5h2.8" stroke="{c}" stroke-width="1.9" stroke-linecap="round"/>""");
    private const string Handset = "M2.5 14.2C2.5 7 21.5 7 21.5 14.2v1.3a1.6 1.6 0 0 1-1.9 1.6l-3.2-.6a1.6 1.6 0 0 1-1.3-1.6v-1.7c-2-.7-4.2-.7-6.2 0v1.7a1.6 1.6 0 0 1-1.3 1.6l-3.2.6a1.6 1.6 0 0 1-1.9-1.6z";
    public static readonly Glyph HangUp = Square($$"""<path fill="{c}" d="{{Handset}}"/>""");
    public static readonly Glyph PickUp = Square($$"""<path fill="{c}" transform="rotate(-135 12 12)" d="{{Handset}}"/>""");
    public static readonly Glyph Person = Square("""<circle fill="{c}" cx="12" cy="8.5" r="4"/><path fill="{c}" d="M4 20.5c0-9 16-9 16 0z"/>""");

    /// <summary>Menü çubuğundaki telefon: içi pil düzeyi kadar dolu, şarjda şimşekli. Aynı düzey için aynı metin (kayıt eşitliği).</summary>
    public static Glyph PhoneBattery(int? percent, bool charging)
    {
        int step = percent is { } p ? TahoeShell.Core.Phone.PhoneDrawing.BatteryStep(p) : 0;
        double h = step * 1.4;
        string y = (19 - h).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture), hs = h.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        string body = $$"""<rect x="5.5" y="2" width="13" height="20" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><rect x="8" y="{{y}}" width="8" height="{{hs}}" rx="1" fill="{c}"/>""";
        if (charging) body += """<path fill="{c}" d="M23.2 7.5h-2.6L19.8 13h1.7l-.7 4.5 3.2-6h-1.7z"/>""";
        return new($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="3 0 22 24">{body}</svg>""", 14.7f, 16);
    }

    public static readonly Glyph Bluetooth = Square("""<path d="M7 7l10 10-5 5V2l5 5L7 17" fill="none" stroke="{c}" stroke-width="2.2"/>""");
    public static readonly Glyph Airplane = Square("""<path fill="{c}" d="M21 16v-2l-8-5V3.5a1.5 1.5 0 0 0-3 0V9l-8 5v2l8-2.5V19l-2 1.5V22l3.5-1 3.5 1v-1.5L13 19v-5.5z"/>""");
    public static readonly Glyph Moon = Square("""<path fill="{c}" d="M20 15.5A8.5 8.5 0 0 1 8.5 4a8.5 8.5 0 1 0 11.5 11.5z"/>""");
    public static readonly Glyph DarkMode = Square("""<circle cx="12" cy="12" r="8.2" fill="none" stroke="{c}" stroke-width="2"/><path fill="{c}" d="M12 3.8a8.2 8.2 0 0 0 0 16.4z"/>""");
    public static readonly Glyph Screenshot = Square("""<path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3" stroke="{c}" stroke-width="2" fill="none"/><circle fill="{c}" cx="12" cy="12" r="3"/>""");
    // Spotlight (2. aşama)
    public static readonly Glyph Search = Square("""<circle cx="10.5" cy="10.5" r="6.6" fill="none" stroke="{c}" stroke-width="2.2"/><path d="M15.6 15.6 20.5 20.5" stroke="{c}" stroke-width="2.5" stroke-linecap="round"/>""");
    public static readonly Glyph Apps = Square("""<path d="M9.4 3.8 16 15.2M14.6 3.8 8 15.2M4.2 15.2h15.6M6.4 15.2l-1.6 2.9M17.6 15.2l1.6 2.9" stroke="{c}" stroke-width="2" stroke-linecap="round" fill="none"/>""");
    public static readonly Glyph Folder = Square("""<path fill="none" stroke="{c}" stroke-width="1.8" stroke-linejoin="round" d="M3 6.5A1.5 1.5 0 0 1 4.5 5h4.6l2 2h8.4A1.5 1.5 0 0 1 21 8.5v9a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 17.5zM3 9.5h18"/>""");
    public static readonly Glyph Globe = Square("""<g fill="none" stroke="{c}" stroke-width="1.7"><circle cx="12" cy="12" r="9"/><ellipse cx="12" cy="12" rx="3.8" ry="9"/><path d="M3 12h18M4.5 7.5h15M4.5 16.5h15"/></g>""");
    public static readonly Glyph Calculator = Square("""<rect x="5" y="2.5" width="14" height="19" rx="3" fill="none" stroke="{c}" stroke-width="1.8"/><rect x="7.8" y="5.3" width="8.4" height="3.6" rx="0.8" fill="{c}"/><g fill="{c}"><circle cx="9" cy="12.6" r="1.1"/><circle cx="12" cy="12.6" r="1.1"/><circle cx="15" cy="12.6" r="1.1"/><circle cx="9" cy="15.8" r="1.1"/><circle cx="12" cy="15.8" r="1.1"/><circle cx="15" cy="15.8" r="1.1"/><circle cx="9" cy="19" r="1.1"/><circle cx="12" cy="19" r="1.1"/><circle cx="15" cy="19" r="1.1"/></g>""");
    public static readonly Glyph Close = Square("""<circle cx="12" cy="12" r="10" fill="{c}" opacity="0.25"/><path d="M8.5 8.5l7 7M15.5 8.5l-7 7" stroke="{c}" stroke-width="2" stroke-linecap="round"/>""");
    // Denetim merkezi (Tahoe fotoğrafı): AirDrop, Stage Manager, Ekran Yansıtma, Zamanlayıcı
    public static readonly Glyph AirDrop = Square("""<g fill="none" stroke="{c}" stroke-width="1.9" stroke-linecap="round"><path d="M6.3 17.2a8 8 0 1 1 11.4 0"/><path d="M8.6 14.9a4.8 4.8 0 1 1 6.8 0"/></g><circle cx="12" cy="12.1" r="1.7" fill="{c}"/><path fill="{c}" d="M12 14.6 15 21H9z"/>""");
    public static readonly Glyph StageManager = Square("""<g fill="{c}"><rect x="2.5" y="6" width="3" height="3" rx="0.8"/><rect x="2.5" y="10.5" width="3" height="3" rx="0.8"/><rect x="2.5" y="15" width="3" height="3" rx="0.8"/></g><rect x="8" y="5.5" width="13.5" height="13" rx="2.5" fill="none" stroke="{c}" stroke-width="1.9"/>""");
    public static readonly Glyph ScreenMirroring = Square("""<rect x="2.5" y="4" width="14" height="10.5" rx="2" fill="none" stroke="{c}" stroke-width="1.9"/><rect x="7.5" y="9" width="14" height="10.5" rx="2" fill="{c}" fill-opacity="0.25" stroke="{c}" stroke-width="1.9"/>""");
    public static readonly Glyph Timer = Square("""<circle cx="12" cy="13" r="8" fill="none" stroke="{c}" stroke-width="2"/><path d="M12 13 15.5 9.5" stroke="{c}" stroke-width="2" stroke-linecap="round"/><path d="M10 2.5h4" stroke="{c}" stroke-width="2" stroke-linecap="round"/>""");

    public static readonly Glyph Bell = Square("""<path fill="{c}" d="M12 2.5a1.5 1.5 0 0 1 1.5 1.5v.6A6.5 6.5 0 0 1 18.5 11v4l2 2.5v1H3.5v-1l2-2.5v-4a6.5 6.5 0 0 1 5-6.4V4A1.5 1.5 0 0 1 12 2.5zM9.5 20h5a2.5 2.5 0 0 1-5 0z"/>""");

    public static readonly Glyph Previous = Square("""<path fill="{c}" d="M11 6v12L3 12zM20 6v12l-8-6z"/>""");
    public static readonly Glyph Play = Square("""<path fill="{c}" d="M7 4l13 8-13 8z"/>""");
    public static readonly Glyph Pause = Square("""<path fill="{c}" d="M6 4h4v16H6zM14 4h4v16h-4z"/>""");
    public static readonly Glyph Next = Square("""<path fill="{c}" d="M13 6v12l8-6zM4 6v12l8-6z"/>""");
    // Denetim merkezi ince kaydırıcısının uçları (macOS Tahoe: solda dalgasız, sağda dalgalı hoparlör).
    public static readonly Glyph SpeakerLow = Bar("""<path fill="{c}" d="M3 6h4l5-4v14l-5-4H3z"/>""");
    // Ses çıkışı düğmesi (Tahoe'daki AirPlay düğmesinin yeri): halkalar ve altta üçgen.
    public static readonly Glyph AudioOutput = Square("""<path d="M7.5 16.5a6.5 6.5 0 1 1 9 0" fill="none" stroke="{c}" stroke-width="2" stroke-linecap="round"/><path d="M9.6 13.6a3.2 3.2 0 1 1 4.8 0" fill="none" stroke="{c}" stroke-width="2" stroke-linecap="round"/><path fill="{c}" d="M7.5 21h9L12 15.5z"/>""");
    public static readonly Glyph SpeakerOff = Bar("""<path fill="{c}" d="M3 6h4l5-4v14l-5-4H3z"/><path stroke="{c}" stroke-width="1.8" stroke-linecap="round" d="M15 6l6 6M21 6l-6 6"/>""");
}
