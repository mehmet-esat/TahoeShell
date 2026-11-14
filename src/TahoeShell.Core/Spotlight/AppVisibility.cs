namespace TahoeShell.Core.Spotlight;

/// <summary>
/// Uygulamalar ızgarasında (aramasız) neyin görüneceği. Kullanıcı isteği (2026-11-14): yalnızca kendi kurduğu
/// uygulamalar ve gerçekten kullanılan sistem uygulamaları (Ayarlar gibi); Disk Temizleme, Karakter Eşlem,
/// SDK araçları gibi nadiren açılanlar ızgarada kalabalık yapmasın — ama aramada yine bulunsun.
/// Daha önce açılmış bir uygulama her zaman görünür.
/// </summary>
public static class AppVisibility
{
    /// <summary>Başlat menüsündeki bu klasörlerin altındaki kısayollar sistem/geliştirici araçlarıdır.</summary>
    private static readonly HashSet<string> UsefulSystemTools = new(StringComparer.OrdinalIgnoreCase) { "taskmgr.exe" };

    private static readonly string[] NoiseFolders =
    [
        "windows tools", "windows araçları", "administrative tools", "yönetimsel araçlar", "windows kits",
        "accessibility", "erişilebilirlik", "system tools", "sistem araçları", "accessories", "donatılar",
        "windows powershell", "maintenance", "bakım", "windows sdk", "debugging tools", "visual studio tools",
    ];

    /// <summary>Kurulu ama "kullandığım" sayılmayan gömülü paketler (paket aile adının başı).</summary>
    private static readonly string[] NoisePackages =
    [
        "microsoft.getstarted", "microsoft.gethelp", "microsoft.windowsfeedbackhub", "microsoft.windows.devhome",
        "microsoftcorporationii.quickassist", "microsoft.windows.peopleexperiencehost", "microsoft.windowsmaps",
        "microsoft.bingsearch", "microsoft.windows.ai.copilot.provider", "microsoft.microsoft3dviewer",
        "microsoft.mixedreality.portal", "microsoft.windows.secondarytileexperience",
    ];

    /// <summary>
    /// Başlat menüsü kısayolu gürültü mü? <paramref name="relativeFolder"/>: Programs altındaki klasör yolu
    /// ("" = kök). Hedefi Windows klasöründe olan araçlar (cleanmgr, charmap, control…) gürültüdür.
    /// </summary>
    public static bool IsNoiseShortcut(string? target, string relativeFolder, string windowsDir)
    {
        // Herkesin kullandığı sistem araçları gürültü sayılmaz (Uygulamalar ızgarasında görünür).
        if (target != null && UsefulSystemTools.Contains(Path.GetFileName(target))) return false;
        string folder = relativeFolder.Replace('\\', '/').ToLowerInvariant();
        if (NoiseFolders.Any(n => folder.Split('/').Any(part => part == n))) return true;
        if (target != null && windowsDir.Length > 0 &&
            target.StartsWith(windowsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Mağaza paketi gürültü mü? Sistem imzalı paketler (Ayarlar hariç) ve gömülü yardım/tanıtım uygulamaları.
    /// </summary>
    public static bool IsNoisePackage(string familyName, bool systemSigned)
    {
        string f = familyName.ToLowerInvariant();
        if (f.StartsWith("windows.immersivecontrolpanel")) return false; // Ayarlar: herkes kullanır
        if (systemSigned) return true;
        return NoisePackages.Any(n => f.StartsWith(n));
    }
}
