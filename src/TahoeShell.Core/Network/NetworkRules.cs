using System.Globalization;

namespace TahoeShell.Core.Network;

/// <summary>Menü çubuğundaki ağ simgesi: o anki bağlantı (spec 7.3).</summary>
public enum NetworkGlyph { Ethernet, WiFi1, WiFi2, WiFi3, WiFiDisconnected, WiFiOff }

/// <summary>Bir ağ bağdaştırıcısının özeti (GetIfTable2 satırından).</summary>
public readonly record struct AdapterInfo(uint IfType, bool IsHardware, bool IsUp, ulong SpeedBps, string Alias);

public static class NetworkRules
{
    private const uint IfTypeEthernet = 6;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static NetworkGlyph Glyph(bool ethernetUp, bool wifiConnected, int wifiBars, bool wifiRadioOn)
    {
        if (ethernetUp) return NetworkGlyph.Ethernet;
        if (wifiConnected) return wifiBars <= 1 ? NetworkGlyph.WiFi1 : wifiBars == 2 ? NetworkGlyph.WiFi2 : NetworkGlyph.WiFi3;
        return wifiRadioOn ? NetworkGlyph.WiFiDisconnected : NetworkGlyph.WiFiOff;
    }

    /// <summary>Bağlı fiziksel Ethernet bağdaştırıcısı; sanal (Hyper‑V, VPN) ve kablosuz sayılmaz. Birden çoksa en hızlısı.</summary>
    public static AdapterInfo? PickWired(IEnumerable<AdapterInfo> adapters)
    {
        AdapterInfo? best = null;
        foreach (var a in adapters)
            if (a.IfType == IfTypeEthernet && a.IsHardware && a.IsUp && (best is null || a.SpeedBps > best.Value.SpeedBps))
                best = a;
        return best;
    }

    /// <summary>Bağlantı hızı: "2,5 Gbit/sn", "100 Mbit/sn"; bilinmiyorsa boş.</summary>
    public static string Speed(ulong bps) => bps switch
    {
        0 => "",
        >= 1_000_000_000 => (bps / 1e9).ToString("0.#", Tr) + " Gbit/sn",
        >= 1_000_000 => (bps / 1e6).ToString("0.#", Tr) + " Mbit/sn",
        _ => (bps / 1e3).ToString("0.#", Tr) + " Kbit/sn",
    };
}
