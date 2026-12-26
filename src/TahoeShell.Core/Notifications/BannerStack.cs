namespace TahoeShell.Core.Notifications;

/// <param name="Count">Gruptan kaç bildirim geldi; birden çoksa kartın altında ikinci bir kart görünür.</param>
/// <param name="Sticky">Kendiliğinden gitmez ve hep üstte durur (gelen arama).</param>
public sealed record BannerSlot(string Group, int Count, bool Sticky);

/// <summary>Ekrandaki balonların sırası: önce aramalar, sonra en yeni üstte. Aynı uygulamanınkiler tek yerde birikir.</summary>
public sealed class BannerStack
{
    /// <summary>Aynı anda görünen balon (aramalar hariç); fazlasında en eskisi gider.</summary>
    public const int Max = 3;

    private readonly List<BannerSlot> _slots = [];

    public IReadOnlyList<BannerSlot> Slots => _slots;

    /// <summary>Balonu ekler ya da grubunun üstüne koyar. Yer açmak için kaldırılan grupları döndürür.</summary>
    public IReadOnlyList<string> Add(string group, bool sticky = false)
    {
        int old = _slots.FindIndex(s => s.Group == group);
        int count = 1;
        if (old >= 0)
        {
            count = sticky ? 1 : _slots[old].Count + 1;
            _slots.RemoveAt(old);
        }
        _slots.Insert(sticky ? 0 : _slots.Count(s => s.Sticky), new BannerSlot(group, count, sticky));

        var removed = _slots.Where(s => !s.Sticky).Skip(Max).Select(s => s.Group).ToList();
        _slots.RemoveAll(s => removed.Contains(s.Group));
        return removed;
    }

    public bool Remove(string group) => _slots.RemoveAll(s => s.Group == group) > 0;
}

public static class CallerRules
{
    /// <summary>Arayanın baş harfleri (en çok iki); ad yerine numara varsa null.</summary>
    public static string? Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetter(w[0])).ToList();
        if (words.Count == 0) return null;
        string initials = words.Count == 1 ? words[0][..1] : words[0][..1] + words[^1][..1];
        return initials.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
    }
}
