using TahoeShell.Core.Network;

namespace TahoeShell.Core.Tests;

public class NetworkRulesTests
{
    [Theory]
    [InlineData(true, true, 3, true, NetworkGlyph.Ethernet)]
    [InlineData(false, true, 1, true, NetworkGlyph.WiFi1)]
    [InlineData(false, true, 2, true, NetworkGlyph.WiFi2)]
    [InlineData(false, true, 4, true, NetworkGlyph.WiFi3)]
    [InlineData(false, false, 0, false, NetworkGlyph.WiFiOff)]
    [InlineData(false, false, 0, true, NetworkGlyph.WiFiDisconnected)]
    public void Network_glyph(bool eth, bool wifi, int bars, bool radio, NetworkGlyph g) =>
        Assert.Equal(g, NetworkRules.Glyph(eth, wifi, bars, radio));

    [Fact]
    public void Wired_ignores_virtual_and_wifi()
    {
        var r = NetworkRules.PickWired([
            new(6, false, true, 10_000_000_000, "vEthernet (Default Switch)"),
            new(71, true, true, 866_000_000, "Wi-Fi"),
            new(6, true, true, 2_500_000_000, "Ethernet")]);
        Assert.Equal("Ethernet", r!.Value.Alias);
        Assert.Null(NetworkRules.PickWired([new(6, true, false, 1_000_000_000, "Ethernet")]));
    }

    [Theory]
    [InlineData(2_500_000_000UL, "2,5 Gbit/sn")]
    [InlineData(1_000_000_000UL, "1 Gbit/sn")]
    [InlineData(100_000_000UL, "100 Mbit/sn")]
    [InlineData(0UL, "")]
    public void Speed_text(ulong bps, string s) => Assert.Equal(s, NetworkRules.Speed(bps));

    [Fact]
    public void Wifi_list_sections()
    {
        var l = WifiListModel.Build(
            [new("Kafe", 3, false), new("Ev", 2, true), new("", 4, true), new("Komşu", 1, true), new("Ev", 4, true)],
            new HashSet<string> { "Ev" }, connectedSsid: null);
        Assert.Equal(["Ev"], l.Known.Select(n => n.Ssid));
        Assert.Equal(4, l.Known[0].Bars);
        Assert.Equal(["Kafe", "Komşu"], l.Others.Select(n => n.Ssid));
    }

    [Fact]
    public void Wifi_connected_comes_first_and_others_capped_at_ten()
    {
        var scanned = Enumerable.Range(0, 15).Select(i => new WifiNetwork($"Ağ{i:00}", i % 5, true))
            .Append(new WifiNetwork("Ev", 1, true)).Append(new WifiNetwork("İş", 4, true));
        var l = WifiListModel.Build(scanned, new HashSet<string> { "Ev", "İş" }, connectedSsid: "Ev");
        Assert.Equal(["Ev", "İş"], l.Known.Select(n => n.Ssid));
        Assert.Equal(10, l.Others.Count);
        Assert.True(l.Others.Zip(l.Others.Skip(1)).All(p => p.First.Bars >= p.Second.Bars));
    }

    [Fact]
    public void Empty_scan_yields_empty_sections()
    {
        var l = WifiListModel.Build([], new HashSet<string>(), null);
        Assert.Empty(l.Known);
        Assert.Empty(l.Others);
    }

    [Fact]
    public void Wifi_click_action()
    {
        var p = new HashSet<string> { "Ev" };
        Assert.Equal(WifiClick.Connect, WifiListModel.OnClick(new("Ev", 2, true), p, null));
        Assert.Equal(WifiClick.Connect, WifiListModel.OnClick(new("Kafe", 3, false), p, null));
        Assert.Equal(WifiClick.OpenWindowsPanel, WifiListModel.OnClick(new("Komşu", 1, true), p, null));
        Assert.Equal(WifiClick.None, WifiListModel.OnClick(new("Ev", 2, true), p, "Ev"));
    }
}
