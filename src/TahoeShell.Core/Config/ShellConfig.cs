using System.Text.Json.Serialization;

namespace TahoeShell.Core.Config;

/// <summary>%APPDATA%\TahoeShell\config.json içeriği.</summary>
public sealed class ShellConfig
{
    public static IReadOnlyList<string> DefaultPinnedApps { get; } =
        ["explorer.exe", "chrome.exe", "discord.exe", "steam.exe", "code.exe", "ms-settings:"];

    /// <summary>Dock'a sabitlenmiş uygulamalar, sırasıyla (exe adı ya da URI).</summary>
    public List<string> PinnedApps { get; set; } = [.. DefaultPinnedApps];

    /// <summary>Dock: sabitlenmiş kimliğin (exe adı) çalışırken görülen tam yolu; başlatmak için.</summary>
    public Dictionary<string, string> AppPaths { get; set; } = [];

    public bool Magnification { get; set; } = true;

    public bool AutoHideDock { get; set; }

    /// <summary>Sahne Yöneticisi açık mı (denetim merkezindeki daire).</summary>
    public bool StageManager { get; set; }

    /// <summary>Etkin köşeler: köşe adı → eylem adı (<see cref="HotCorners"/>). Olmayan köşe kapalıdır.</summary>
    public Dictionary<string, string> HotCorners { get; set; } = TahoeShell.Core.Config.HotCorners.Defaults();

    public string? LogoImagePath { get; set; }

    /// <summary>Arayüz yazı tipi (boşsa: kuruluysa Inter, değilse Segoe UI Variable).</summary>
    public string? FontFamily { get; set; }

    /// <summary>Spotlight: uygulama başına açılma sayısı (sık açılan öne çıkar, "Öneriler").</summary>
    public Dictionary<string, int> LaunchCounts { get; set; } = [];
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ShellConfig))]
internal sealed partial class ShellConfigJsonContext : JsonSerializerContext;
