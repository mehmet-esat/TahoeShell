using TahoeShell.Core.Network;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;

namespace TahoeShell.Panels;

/// <summary>
/// Ağ paneli (taslak #p-net) ve denetim merkezindeki ağ ayrıntısı: kablolu bağlantı satırı, Wi‑Fi anahtarı,
/// "Bilinen ağ(lar)" / "Diğer ağlar", "Ağ Ayarları…". Açılınca bir kez tarar; servis değişince yeniden kurulur.
/// </summary>
internal sealed class NetworkPanel : PanelStack
{
    private readonly NetworkService _net;
    private readonly PanelContext _ctx;
    private WifiScan? _scan;
    private bool _scanning, _disposed;
    private string? _connecting;

    public NetworkPanel(ShellHost host, NetworkService net, PanelContext ctx) : base(host)
    {
        _net = net;
        _ctx = ctx;
        net.Changed += OnChanged;
        net.NetworksChanged += OnNetworksChanged;
        // Tarama önce başlar ki ilk kurulum "Ağ bulunamadı" yerine "Ağlar aranıyor…" göstersin.
        Rescan();
        Build();
    }

    public static Glyphs.Glyph GlyphFor(NetworkGlyph g) => g switch
    {
        NetworkGlyph.Ethernet => Glyphs.Ethernet,
        NetworkGlyph.WiFi1 => Glyphs.WiFi1,
        NetworkGlyph.WiFi2 => Glyphs.WiFi2,
        NetworkGlyph.WiFi3 => Glyphs.WiFi,
        NetworkGlyph.WiFiOff => Glyphs.WiFiOff,
        _ => Glyphs.WiFiDisconnected,
    };

    private static Glyphs.Glyph BarsGlyph(int bars) => bars <= 1 ? Glyphs.WiFi1 : bars == 2 ? Glyphs.WiFi2 : Glyphs.WiFi;

    private void Build()
    {
        Clear();
        if (_net.EthernetUp)
        {
            string speed = NetworkRules.Speed(_net.EthernetSpeedBps);
            Add(new ListRow(Host, Glyphs.Ethernet, _net.EthernetAlias, speed.Length > 0 ? "Bağlı · " + speed : "Bağlı") { IconOn = true });
            Add(new SeparatorLine(Host));
        }

        if (!_net.WifiAvailable)
        {
            Add(new SwitchHeader(Host, "Wi‑Fi"));
            Add(new ListRow(Host, null, "Wi‑Fi bulunamadı") { Dim = true });
        }
        else
        {
            var header = new SwitchHeader(Host, "Wi‑Fi", _net.WifiRadioOn, ToggleRadio) { Busy = _net.RadioGate.IsBusy };
            Add(header);
            if (!_net.WifiRadioOn) Add(new ListRow(Host, null, "Wi‑Fi kapalı") { Dim = true });
            else AddNetworks();
        }

        Add(new SeparatorLine(Host));
        Add(new ListRow(Host, null, "Ağ Ayarları…", onClick: () => _ctx.OpenUri("ms-settings:network")));
    }

    private void AddNetworks()
    {
        if (_scan is { LocationDenied: true })
        {
            Add(new ListRow(Host, null, "Ağları görmek için konum izni gerekli") { Dim = true });
            Add(new ListRow(Host, null, "Konum Ayarlarını Aç", onClick: () => _ctx.OpenUri("ms-settings:privacy-location")));
            return;
        }

        // Tarama bitmeden bağlı ağ bilinen bölümde gösterilir.
        var known = _scan?.List.Known ?? (_net.ConnectedSsid is { } c ? [new WifiNetwork(c, _net.ConnectedBars, true)] : []);
        var others = _scan?.List.Others ?? [];
        if (known.Count > 0)
        {
            Add(new SectionLabel(Host, known.Count == 1 ? "Bilinen ağ" : "Bilinen ağlar"));
            foreach (var n in known) Add(NetworkRow(n));
        }
        if (others.Count > 0)
        {
            Add(new SectionLabel(Host, "Diğer ağlar"));
            foreach (var n in others) Add(NetworkRow(n));
        }
        if (_scanning && _scan is null)
            Add(new ListRow(Host, null, "Ağlar aranıyor…") { Dim = true, Busy = true });
        else if (known.Count == 0 && others.Count == 0)
            Add(new ListRow(Host, null, "Ağ bulunamadı") { Dim = true });
    }

    private ListRow NetworkRow(WifiNetwork n)
    {
        bool connected = n.Ssid == _net.ConnectedSsid;
        var row = new ListRow(Host, BarsGlyph(connected ? Math.Max(n.Bars, _net.ConnectedBars) : n.Bars), n.Ssid,
            trailing: n.Secured ? RowTrailing.Lock : RowTrailing.None)
        {
            IconOn = connected,
            Busy = _connecting == n.Ssid,
        };
        row.OnClick = () => OnNetworkClick(n);
        return row;
    }

    private void OnNetworkClick(WifiNetwork n)
    {
        switch (WifiListModel.OnClick(n, _net.Profiles, _net.ConnectedSsid))
        {
            case WifiClick.OpenWindowsPanel:
                _ctx.OpenUri("ms-availablenetworks:");
                break;
            case WifiClick.Connect when _net.ConnectGate.TryEnter():
                _connecting = n.Ssid;
                Rebuild();
                _ = ConnectAsync(n);
                break;
        }
    }

    private async Task ConnectAsync(WifiNetwork n)
    {
        try { await _net.ConnectAsync(n).ConfigureAwait(false); }
        catch (Exception e) { Host.LogError(e); } // kilit serviste: hata onu takılı bırakmasın
        Host.Post(() =>
        {
            _net.ConnectGate.Exit();
            _connecting = null;
            if (_disposed) return;
            Rescan();
        });
    }

    private void ToggleRadio(bool on)
    {
        if (!_net.RadioGate.TryEnter()) return;
        Rebuild();
        _ = ToggleRadioAsync(on);
    }

    private async Task ToggleRadioAsync(bool on)
    {
        try { await _net.SetWifiRadioAsync(on).ConfigureAwait(false); }
        catch (Exception e) { Host.LogError(e); }
        Host.Post(() =>
        {
            _net.RadioGate.Exit();
            if (_disposed) return;
            _scan = null;
            Rebuild();
            if (on) Rescan();
        });
    }

    private void Rescan(bool fresh = true)
    {
        if (_scanning || !_net.WifiAvailable || !_net.WifiRadioOn) return;
        _scanning = true;
        _ = RescanAsync(fresh);
    }

    private void OnNetworksChanged() => Rescan(fresh: false);

    private async Task RescanAsync(bool fresh)
    {
        var result = await _net.ScanAsync(fresh).ConfigureAwait(false);
        Host.Post(() =>
        {
            _scanning = false;
            if (_disposed) return;
            bool same = _scan is { } old && old.LocationDenied == result.LocationDenied
                && old.List.Known.SequenceEqual(result.List.Known) && old.List.Others.SequenceEqual(result.List.Others);
            _scan = result;
            if (!same) Rebuild(); // aynı liste için yeniden kurma: tıklama sırasında satırlar atılmasın
        });
    }

    private void OnChanged()
    {
        Rebuild();
        if (_net.WifiRadioOn && _scan is null) Rescan();
    }

    private void Rebuild() => _ctx.AfterRelease(RebuildNow);

    private void RebuildNow()
    {
        if (_disposed) return;
        Build();
        _ctx.Relayout();
    }

    public override void Dispose()
    {
        _disposed = true;
        _net.Changed -= OnChanged;
        _net.NetworksChanged -= OnNetworksChanged;
        base.Dispose();
    }
}
