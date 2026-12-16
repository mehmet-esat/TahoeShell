namespace TahoeShell.Core.Stage;

/// <summary>
/// Sahne Yöneticisi'nin durumu, monitör başına: sahnedeki (öndeki) uygulama ve şeritteki uygulamalar (en son
/// kullanılan önce). Uygulamalar dock'taki kimlikleriyle (<c>chrome.exe</c> gibi) tutulur.
/// </summary>
public sealed class StageModel
{
    /// <summary>Şeritte görünen en fazla uygulama (fazlası gizli kalır, dock ve Alt+Tab ile ulaşılır).</summary>
    public const int MaxStrip = 6;

    private sealed class Screen
    {
        public string? Stage;
        public readonly List<string> Strip = [];
    }

    private readonly Dictionary<nint, Screen> _screens = [];

    public string? StageApp(nint monitor) => _screens.TryGetValue(monitor, out var s) ? s.Stage : null;

    public IReadOnlyList<string> Strip(nint monitor) => _screens.TryGetValue(monitor, out var s) ? s.Strip : [];

    /// <summary>Uygulama bu monitörde sahneye gelir; sahneden şeride inen önceki uygulamayı döner (yoksa null).</summary>
    public string? Activate(nint monitor, string appId)
    {
        if (!_screens.TryGetValue(monitor, out var s)) _screens[monitor] = s = new Screen();
        if (s.Stage == appId) return null;
        string? previous = s.Stage;
        s.Strip.Remove(appId);
        if (previous != null) s.Strip.Insert(0, previous);
        s.Stage = appId;
        return previous;
    }

    /// <summary>
    /// Sahnedeki uygulama şeridin başına iner, sahne boşalır (son penceresi küçültüldü: Mac'te küçültülen pencere
    /// Dock'a değil şeride gider). İnen uygulamayı döner (sahne boşsa null).
    /// </summary>
    public string? Vacate(nint monitor)
    {
        if (!_screens.TryGetValue(monitor, out var s) || s.Stage is not { } stage) return null;
        s.Strip.Insert(0, stage);
        s.Stage = null;
        return stage;
    }

    /// <summary>Uygulamanın bu monitörde penceresi kalmadı.</summary>
    public void Remove(nint monitor, string appId)
    {
        if (!_screens.TryGetValue(monitor, out var s)) return;
        s.Strip.Remove(appId);
        if (s.Stage == appId) s.Stage = null;
    }

    public void Clear() => _screens.Clear();
}
