namespace TahoeShell.Core.Dock;

/// <summary>Dock yığını (İndirilenler): en yeni öğeler ve yanlarında kısa "ne zaman" yazısı.</summary>
public static class StackRules
{
    public const int MaxItems = 12;

    public sealed record Entry(string Path, string Name, DateTime Modified, bool IsFolder);

    /// <summary>Gizli/sistem ve yarım inen (.crdownload, .part, .tmp) dosyalar hariç, en yeni önce.</summary>
    public static IReadOnlyList<Entry> Newest(IEnumerable<Entry> all, int max = MaxItems) =>
        [.. all.Where(e => !IsPartial(e.Name) && !e.Name.StartsWith('.') && !e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
               .OrderByDescending(e => e.Modified)
               .Take(max)];

    public static bool IsPartial(string name) =>
        name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase);

    /// <summary>"şimdi", "5 dk", "3 sa", "dün", "4 gün", sonra tarih (gg.aa.yyyy).</summary>
    public static string Ago(DateTime modified, DateTime now)
    {
        var d = now - modified;
        if (d.TotalMinutes < 1) return "şimdi";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes} dk";
        if (modified.Date == now.Date) return $"{(int)d.TotalHours} sa";
        if (modified.Date == now.Date.AddDays(-1)) return "dün";
        if (d.TotalDays < 7) return $"{(now.Date - modified.Date).Days} gün";
        return modified.ToString("dd.MM.yyyy");
    }

    /// <summary>Uzun adlar ortadan kısaltılır, uzantı görünür kalır.</summary>
    public static string Shorten(string name, int max = 40)
    {
        if (name.Length <= max) return name;
        string ext = System.IO.Path.GetExtension(name);
        if (ext.Length > 8) ext = "";
        int keep = max - ext.Length - 1;
        return name[..keep] + "…" + ext;
    }
}
