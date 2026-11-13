using System.Globalization;

namespace TahoeShell.Core.Network;

public sealed record WifiNetwork(string Ssid, int Bars, bool Secured);

public sealed record WifiList(IReadOnlyList<WifiNetwork> Known, IReadOnlyList<WifiNetwork> Others);

public enum WifiClick { None, Connect, OpenWindowsPanel }

/// <summary>Ağ panelindeki Wi‑Fi listesi (taslak #p-net): "Bilinen ağ(lar)" ve "Diğer ağlar".</summary>
public static class WifiListModel
{
    public const int MaxOthers = 10;
    private static readonly StringComparer Tr = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public static WifiList Build(IEnumerable<WifiNetwork> scanned, IReadOnlySet<string> profiles, string? connectedSsid)
    {
        var unique = scanned
            .Where(n => !string.IsNullOrEmpty(n.Ssid))
            .GroupBy(n => n.Ssid)
            .Select(g => g.MaxBy(n => n.Bars)!)
            .ToList();

        var known = unique
            .Where(n => profiles.Contains(n.Ssid) || n.Ssid == connectedSsid)
            .OrderByDescending(n => n.Ssid == connectedSsid)
            .ThenByDescending(n => n.Bars)
            .ThenBy(n => n.Ssid, Tr)
            .ToList();
        var others = unique
            .Except(known)
            .OrderByDescending(n => n.Bars)
            .ThenBy(n => n.Ssid, Tr)
            .Take(MaxOthers)
            .ToList();
        return new WifiList(known, others);
    }

    /// <summary>Bağlıysa hiçbir şey; bilinen ya da açık ağa bağlan; parolalı yeni ağda Windows'un ağ paneli.</summary>
    public static WifiClick OnClick(WifiNetwork n, IReadOnlySet<string> profiles, string? connectedSsid)
    {
        if (n.Ssid == connectedSsid) return WifiClick.None;
        if (profiles.Contains(n.Ssid) || !n.Secured) return WifiClick.Connect;
        return WifiClick.OpenWindowsPanel;
    }
}
