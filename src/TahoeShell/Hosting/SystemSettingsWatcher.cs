using Microsoft.Win32;
using TahoeShell.Core.Theming;

namespace TahoeShell.Hosting;

/// <summary>Windows açık/koyu modunu ve "Saydamlık efektleri" ayarını okur.</summary>
internal static class SystemSettingsWatcher
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// Kabuk yüzeyleri Windows'un görev çubuğu/Başlat gibi "Windows modu"nu izler
    /// (SystemUsesLightTheme), uygulama modunu değil.
    /// </summary>
    public static ThemeMode ReadTheme() =>
        ReadDword("SystemUsesLightTheme", 1) == 0 ? ThemeMode.Dark : ThemeMode.Light;

    public static bool ReadTransparency() => ReadDword("EnableTransparency", 1) != 0;

    private static int ReadDword(string name, int fallback)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue(name) is int v ? v : fallback;
    }
}
