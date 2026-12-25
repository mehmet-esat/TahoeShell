namespace TahoeShell.Core.Dock;

/// <summary>
/// Dock ölçüleri (DIP). Kullanıcının verdiği macOS Tahoe dock görselinden oranlandı (2026-11-13): aralık ve iç boşluk
/// ikonun ≈ ⅓'ü, hap köşesi ≈ %60'ı, ayırıcı ≈ 1,18 ikon; ilk 52/7/6 ölçüsü "çok büyük" bulundu, 40 "biraz küçük"
/// bulundu. İkonlar büyük istenince dock'un kendisi büyütülmedi (2026-11-14): yuva 40 kalır, resim
/// <see cref="FileIconRatio"/> ile büyür.
/// </summary>
public static class DockMetrics
{
    public const float Icon = 40, Gap = 13, PadX = 12, PadY = 13, Radius = 24, BottomGap = 6, Separator = 1, SeparatorHeight = 47;

    /// <summary>
    /// Tahoe PNG ikonları yuvanın bu katında çizilir: resimlerin ~%13'ü saydam kenar, görünen kutu yuvanın ~%87'siydi
    /// ve ikonlar küçük kalıyordu. Dock'un boyutu değişmeden ikon 45 DIP'teki kadar görünür.
    /// </summary>
    public const float FileIconRatio = 1.125f;
    public const float MaxScale = 1.75f, RangeIcons = 3, Dot = 3, DotGap = 5, LabelGap = 19;
    public const float SquircleRadiusRatio = 0.23f, SquircleIconRatio = 0.7f;

    /// <summary>Kutusuz Windows ikonu yuvanın bu oranında (Windows ikonlarının kendi kenar boşluğu az; macOS kutuları yuvayı doldurur).</summary>
    public const float BareIconRatio = 0.9f;

    /// <summary>Büyüme etki yarıçapı (DIP).</summary>
    public const float Range = RangeIcons * (Icon + Gap);

    /// <summary>Hap yüksekliği (büyümesiz).</summary>
    public const float Height = Icon + 2 * PadY;
}

/// <summary>Büyüme: imleçte en fazla, etki yarıçapında 1'e inen kosinüs eğrisi.</summary>
public static class DockMagnify
{
    public static float Scale(float distance, float range, float max)
    {
        float d = MathF.Abs(distance);
        if (d >= range) return 1;
        return 1 + (max - 1) * (1 + MathF.Cos(MathF.PI * d / range)) / 2;
    }
}

/// <param name="X">Öğenin sol kenarı (hap içi, DIP).</param>
/// <param name="Size">İkon kenarı ya da ayırıcı genişliği.</param>
public readonly record struct DockSlot(float X, float Size);

public sealed record DockLayoutResult(IReadOnlyList<DockSlot> Slots, float Width);

public static class DockLayout
{
    /// <param name="mouseX">İmlecin büyümesiz düzendeki x'i (hap solundan); null: üzerinde değil.</param>
    /// <param name="amount">Büyümenin ne kadarı uygulanıyor (0–1): fare girip çıkarken yumuşak geçiş için.</param>
    public static DockLayoutResult Arrange(IReadOnlyList<bool> isSeparator, float? mouseX, bool magnify, float amount = 1)
    {
        float max = 1 + (DockMetrics.MaxScale - 1) * Math.Clamp(amount, 0, 1);
        var slots = new DockSlot[isSeparator.Count];
        float x = DockMetrics.PadX;
        for (int i = 0; i < isSeparator.Count; i++)
        {
            float rest = isSeparator[i] ? DockMetrics.Separator : DockMetrics.Icon;
            float size = rest;
            if (!isSeparator[i] && magnify && mouseX is { } m)
            {
                float center = RestCenter(isSeparator, i);
                size = rest * DockMagnify.Scale(m - center, DockMetrics.Range, max);
            }
            slots[i] = new DockSlot(x, size);
            x += size + (i < isSeparator.Count - 1 ? DockMetrics.Gap : 0);
        }
        return new DockLayoutResult(slots, x + DockMetrics.PadX);
    }

    private static float RestCenter(IReadOnlyList<bool> isSeparator, int index)
    {
        float x = DockMetrics.PadX;
        for (int i = 0; i < index; i++) x += (isSeparator[i] ? DockMetrics.Separator : DockMetrics.Icon) + DockMetrics.Gap;
        return x + DockMetrics.Icon / 2;
    }
}

public sealed record DockApp(string Id, bool Pinned, bool Running);

/// <summary>Dock öğeleri: kimlik exe dosya adı (küçük harf) ya da URI.</summary>
public static class DockItems
{
    public static bool IsUri(string entry) => entry.Contains(':') && !entry.Contains('\\') && !entry.Contains('/');

    public static string IdFor(string entry) =>
        IsUri(entry) ? entry.ToLowerInvariant() : Path.GetFileName(entry).ToLowerInvariant();

    public static List<DockApp> Merge(IReadOnlyList<string> pinned, IReadOnlyList<string> runningIds)
    {
        var running = new HashSet<string>(runningIds);
        var result = new List<DockApp>();
        var seen = new HashSet<string>();
        foreach (var p in pinned)
        {
            string id = IdFor(p);
            if (seen.Add(id)) result.Add(new DockApp(id, true, running.Contains(id)));
        }
        foreach (var id in runningIds)
            if (seen.Add(id)) result.Add(new DockApp(id, false, true));
        return result;
    }

    public static List<string> Pin(IReadOnlyList<string> pinned, string entry)
    {
        var list = pinned.ToList();
        if (!list.Any(p => IdFor(p) == IdFor(entry))) list.Add(entry);
        return list;
    }

    public static List<string> Unpin(IReadOnlyList<string> pinned, string id) =>
        pinned.Where(p => IdFor(p) != IdFor(id)).ToList();

    public static List<string> Move(IReadOnlyList<string> pinned, string id, int newIndex)
    {
        var list = pinned.ToList();
        int i = list.FindIndex(p => IdFor(p) == IdFor(id));
        string item = id; // listede yoksa (çalışan, sabitlenmemiş uygulama sürüklendi): sabitlenir
        if (i >= 0)
        {
            item = list[i];
            list.RemoveAt(i);
        }
        list.Insert(Math.Clamp(newIndex, 0, list.Count), item);
        return list;
    }
}

public static class DockIconNames
{
    private static readonly Dictionary<string, string> UriSources = new()
    {
        ["ms-settings:"] = @"C:\Windows\ImmersiveControlPanel\SystemSettings.exe",
    };

    /// <summary>Kabuğun kendi dock öğesi: Uygulamalar (Spotlight'ın uygulama ızgarası).</summary>
    public const string AppsId = "tahoeshell:apps";

    /// <summary>İndirilenler yığını (Çöp Kutusu'nun solunda).</summary>
    public const string DownloadsId = "tahoeshell:downloads";

    /// <summary>İkon klasöründe aranacak dosya adları, öncelik sırasıyla.</summary>
    public static IReadOnlyList<string> Candidates(string id)
    {
        var names = new List<string>();
        void Add(string stem) { names.Add(stem + ".png"); names.Add(stem + ".ico"); }
        if (id == AppsId) return ["apps.png", "launchpad.png", "apps.svg"];
        if (id == DownloadsId) return ["downloads.png", "folder-downloads.png", "downloads.svg"];
        if (DockItems.IsUri(id))
        {
            Add(id.TrimEnd(':').Replace(':', '-'));
            if (UriSources.TryGetValue(id, out var src)) Add(Path.GetFileNameWithoutExtension(src).ToLowerInvariant());
        }
        else Add(Path.GetFileNameWithoutExtension(id).ToLowerInvariant());
        return names;
    }

    /// <summary>URI için Windows ikonunun alınacağı exe (yoksa null).</summary>
    public static string? UriIconSource(string id) => UriSources.GetValueOrDefault(id.ToLowerInvariant());
}

public static class AppWindowRule
{
    private static readonly HashSet<string> ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>Dock'ta "çalışıyor" sayılan üst düzey pencere (görev çubuğunun kuralları).</summary>
    public static bool IsAppWindow(bool visible, bool hasOwner, bool toolWindow, bool appWindowStyle, bool cloaked,
        bool noActivate, int titleLength, string className)
    {
        if (!visible || cloaked || titleLength == 0 || ShellClasses.Contains(className)) return false;
        if (appWindowStyle) return true;
        return !hasOwner && !toolWindow && !noActivate;
    }
}

/// <summary>Fare başka bir monitörün alt kenarında 400 ms durursa dock oraya taşınır.</summary>
public sealed class DockEdgeDwell
{
    public const int DwellMs = 400;
    private nint _monitor;
    private long _since = -1;

    /// <returns>Taşınılacak monitör ya da null.</returns>
    public nint? Update(nint monitor, bool atBottomEdge, long nowMs, nint dockMonitor)
    {
        if (!atBottomEdge || monitor == dockMonitor)
        {
            _since = -1;
            return null;
        }
        if (_since < 0 || monitor != _monitor)
        {
            _monitor = monitor;
            _since = nowMs;
            return null;
        }
        if (nowMs - _since < DwellMs) return null;
        _since = -1;
        return monitor;
    }
}

/// <param name="Paths">Exe adayları (ortam değişkenleri açılmış).</param>
/// <param name="LaunchPath">Başlatma farklıysa (Discord: Squirrel güncelleyicisi).</param>
public sealed record KnownApp(IReadOnlyList<string> Paths, string? LaunchPath = null, string? LaunchArgs = null, string? IconPath = null);

/// <summary>
/// Varsayılan sabitlenmiş uygulamaların yerleri (çalışmıyorken ikon ve başlatma için) ve pencereleri yardımcı bir
/// süreçte olan uygulamalar (Steam'in penceresi steamwebhelper.exe'de).
/// </summary>
public static class KnownApps
{
    private static readonly Dictionary<string, string> Aliases = new() { ["steamwebhelper.exe"] = "steam.exe" };

    public static string CanonicalId(string id) => Aliases.GetValueOrDefault(id, id);

    public static KnownApp? For(string id)
    {
        static string E(string s) => Environment.ExpandEnvironmentVariables(s);
        return id switch
        {
            "explorer.exe" => new([E(@"%WINDIR%\explorer.exe")]),
            "chrome.exe" => new([E(@"%ProgramFiles%\Google\Chrome\Application\chrome.exe"),
                E(@"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe"), E(@"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe")]),
            "steam.exe" => new([E(@"%ProgramFiles(x86)%\Steam\steam.exe"), E(@"%ProgramFiles%\Steam\steam.exe")]),
            "code.exe" => new([E(@"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe"), E(@"%ProgramFiles%\Microsoft VS Code\Code.exe")]),
            "discord.exe" => new([], E(@"%LOCALAPPDATA%\Discord\Update.exe"), "--processStart Discord.exe", E(@"%LOCALAPPDATA%\Discord\app.ico")),
            _ => null,
        };
    }
}

/// <summary>
/// Mağaza (paketli) uygulamasının exe yolu. Paket klasörünün adında sürüm var, uygulama güncellenince yol ölür;
/// değişmeyen aile adı ve paket içindeki yoldur.
/// </summary>
public sealed record StorePath(string FamilyName, string Relative)
{
    private const string Root = @"\WindowsApps\";

    /// <summary>…\WindowsApps\Ad_Sürüm_Mimari_Kaynak_Yayıncı\x.exe; paketli yol değilse null.</summary>
    public static StorePath? Parse(string path)
    {
        int i = path.IndexOf(Root, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        string rest = path[(i + Root.Length)..];
        int slash = rest.IndexOf('\\');
        if (slash < 0 || slash == rest.Length - 1) return null;
        string[] parts = rest[..slash].Split('_');
        return parts.Length == 5 ? new StorePath($"{parts[0]}_{parts[4]}", rest[(slash + 1)..]) : null;
    }
}
