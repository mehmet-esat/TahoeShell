namespace TahoeShell.Core.Audio;

public enum AudioKind { Speakers, Headphones, Display, Other }

public static class AudioRules
{
    /// <summary>Fare tekerleğinde bir çentik (120) başına değişim — Windows'un kendi ses simgesiyle aynı.</summary>
    public const float WheelStep = 0.02f;

    /// <summary>Kaydırıcıdaki imleç konumundan ses düzeyi (0–1).</summary>
    public static float FromPointer(float xDip, float widthDip) =>
        widthDip <= 0 ? 0 : Math.Clamp(xDip / widthDip, 0f, 1f);

    /// <summary>Ses tuşu: macOS gibi 16 kademe; önce en yakın kademeye oturur, sonra bir kademe kayar.</summary>
    public static float Key(float current, bool up)
    {
        float step = 1f / 16;
        float snapped = MathF.Round(current / step) * step;
        return Math.Clamp(snapped + (up ? step : -step), 0f, 1f);
    }

    public static float Wheel(float current, int wheelDelta) =>
        Math.Clamp(current + wheelDelta / 120f * WheelStep, 0f, 1f);

    /// <summary>PKEY_AudioEndpoint_FormFactor → simge türü.</summary>
    public static AudioKind Kind(uint formFactor) => formFactor switch
    {
        1 => AudioKind.Speakers,
        3 or 5 => AudioKind.Headphones,
        9 => AudioKind.Display,
        _ => AudioKind.Other,
    };

    /// <summary>Kısa ad (DeviceDesc, ör. "Hoparlör"); aynı kısa ad birden çok cihazdaysa uzun ad (FriendlyName).</summary>
    public static IReadOnlyList<string> DisplayNames(IReadOnlyList<(string Desc, string Friendly)> devices)
    {
        var counts = devices.GroupBy(d => d.Desc).ToDictionary(g => g.Key, g => g.Count());
        return devices.Select(d => counts[d.Desc] == 1 && d.Desc.Length > 0 ? d.Desc : d.Friendly).ToList();
    }
}
