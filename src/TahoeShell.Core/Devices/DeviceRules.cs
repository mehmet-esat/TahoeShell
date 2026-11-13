namespace TahoeShell.Core.Devices;

public enum BtKind { Headphones, Keyboard, Mouse, Phone, Other }

public static class DeviceRules
{
    /// <summary>Klasik Bluetooth "Class of Device" değerinden tür.</summary>
    public static BtKind KindFromClassOfDevice(uint cod)
    {
        uint major = (cod >> 8) & 0x1F;
        return major switch
        {
            4 => BtKind.Headphones,
            5 => ((cod >> 6) & 3) switch { 1 => BtKind.Keyboard, 2 => BtKind.Mouse, _ => BtKind.Other },
            2 => BtKind.Phone,
            _ => BtKind.Other,
        };
    }

    /// <summary>Bluetooth LE "Appearance" değerinden tür (HID klavye/fare).</summary>
    public static BtKind KindFromAppearance(ushort appearance) =>
        appearance >> 6 == 15
            ? (appearance & 0x3F) switch { 1 => BtKind.Keyboard, 2 => BtKind.Mouse, _ => BtKind.Other }
            : BtKind.Other;

    public static string BtSubtitle(bool connected, int? battery) =>
        !connected ? "Bağlı değil" : battery is { } b ? $"Bağlı · %{b}" : "Bağlı";

    /// <summary>Uçak modu: en az bir radyo var ve hepsi kapalı.</summary>
    public static bool AirplaneOn(IReadOnlyList<bool> radioOn) => radioOn.Count > 0 && radioOn.All(on => !on);

    /// <summary>Şu an çalan kutusunun iki satırı.</summary>
    public static (string Title, string Subtitle) NowPlaying(string? title, string? artist, string? app, bool hasSession)
    {
        if (!hasSession) return ("Çalan bir şey yok", "");
        if (string.IsNullOrWhiteSpace(title)) return (app ?? "Medya", "");
        return (title, string.IsNullOrWhiteSpace(artist) ? app ?? "" : artist);
    }

    /// <summary>
    /// Medya oturumunun uygulama kimliğinden (AUMID) görünen ad: "Spotify.exe" → "Spotify", paketli uygulamada
    /// "!" sonrası; Firefox gibi anlamsız onaltılık kimlikler için null.
    /// </summary>
    public static string? MediaAppName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return null;
        string name = aumid.Contains('!') ? aumid[(aumid.LastIndexOf('!') + 1)..] : aumid;
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length >= 12 && name.All(Uri.IsHexDigit)) return null;
        return name.Length == 0 ? null : name;
    }

    public static uint ToMonitor(float level, uint min, uint max) =>
        (uint)MathF.Round(min + Math.Clamp(level, 0f, 1f) * (max - min));

    /// <summary>Monitörlerin parlaklık ortalaması (her biri kendi aralığında 0–1).</summary>
    public static float FromMonitors(IEnumerable<(uint Cur, uint Min, uint Max)> monitors)
    {
        float sum = 0;
        int n = 0;
        foreach (var (cur, min, max) in monitors)
        {
            sum += max > min ? (float)(cur - min) / (max - min) : 0;
            n++;
        }
        return n == 0 ? 0 : sum / n;
    }
}
