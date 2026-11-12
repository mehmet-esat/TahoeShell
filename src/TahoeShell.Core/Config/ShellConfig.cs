using System.Text.Json.Serialization;

namespace TahoeShell.Core.Config;

/// <summary>%APPDATA%\TahoeShell\config.json içeriği.</summary>
public sealed class ShellConfig
{
    public static IReadOnlyList<string> DefaultPinnedApps { get; } =
        ["explorer.exe", "chrome.exe", "discord.exe", "steam.exe", "code.exe", "ms-settings:"];

    /// <summary>Dock'a sabitlenmiş uygulamalar, sırasıyla (exe adı ya da URI).</summary>
    public List<string> PinnedApps { get; set; } = [.. DefaultPinnedApps];

    public bool Magnification { get; set; } = true;

    public bool AutoHideDock { get; set; }

    public string? LogoImagePath { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ShellConfig))]
internal sealed partial class ShellConfigJsonContext : JsonSerializerContext;
