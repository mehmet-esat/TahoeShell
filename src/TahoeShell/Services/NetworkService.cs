using TahoeShell.Core.Network;
using TahoeShell.Hosting;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Win32;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.NetworkManagement.WiFi;
using Windows.Win32.Foundation;

namespace TahoeShell.Services;

internal sealed record WifiScan(WifiList List, bool LocationDenied, bool NoAdapter);

/// <summary>
/// Ağ durumu: kablolu bağlantı (GetIfTable2), Wi‑Fi radyosu (Radios), bağlı Wi‑Fi ağı ve sinyali, tarama, kayıtlı
/// profiller (wlanapi), bağlanma. Değişiklikler <c>NetworkInformation.NetworkStatusChanged</c>, radyo
/// <c>StateChanged</c> ve bağdaştırıcı <c>AvailableNetworksChanged</c> bildirimleriyle gelir (yoklama yok);
/// durum UI iş parçacığında güncellenir.
/// </summary>
internal sealed class NetworkService : IDisposable
{
    /// <summary>Wi‑Fi radyosu değişimi sürerken ikinci işlem başlamasın; panel kapatılıp açılsa da (ya da kutu ile ayrıntı arasında) ortak.</summary>
    public Core.Panels.BusyGate RadioGate { get; } = new();
    /// <summary>Ağa bağlanma sürerken ikinci işlem başlamasın; panel kapatılıp açılsa da (ya da kutu ile ayrıntı arasında) ortak.</summary>
    public Core.Panels.BusyGate ConnectGate { get; } = new();

    private readonly ShellHost _host;
    private WiFiAdapter? _adapter;
    private Radio? _radio;
    private Dictionary<string, WiFiAvailableNetwork> _available = [];
    private bool _disposed;
    private volatile bool _locationDenied;
    private int _wifiGeneration;

    public bool EthernetUp { get; private set; }
    public string EthernetAlias { get; private set; } = "Ethernet";
    public ulong EthernetSpeedBps { get; private set; }
    /// <summary>Wi‑Fi radyosu ya da bağdaştırıcısı var (konum izni olmasa da radyo açılıp kapatılabilir).</summary>
    public bool WifiAvailable => _adapter != null || _radio != null;
    public bool WifiRadioOn { get; private set; }
    /// <summary>Bir Wi‑Fi ağına bağlı. SSID konum izni olmadan okunamayabilir; bağlılık ondan bağımsız.</summary>
    public bool WifiConnected { get; private set; }
    public string? ConnectedSsid { get; private set; }
    public int ConnectedBars { get; private set; }
    public IReadOnlySet<string> Profiles { get; private set; } = new HashSet<string>();
    public NetworkGlyph Glyph => NetworkRules.Glyph(EthernetUp, WifiConnected, ConnectedBars, WifiRadioOn);

    public event Action? Changed;

    /// <summary>Bağdaştırıcının gördüğü ağ listesi değişti (UI iş parçacığında); panel yeniden taramadan okur.</summary>
    public event Action? NetworksChanged;

    public NetworkService(ShellHost host)
    {
        _host = host;
        ReadEthernet();
        NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        _ = InitWifiAsync();
    }

    private async Task InitWifiAsync()
    {
        try
        {
            await TryFindAdapterAsync();
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed)
            {
                foreach (var r in await Radio.GetRadiosAsync())
                {
                    if (r.Kind != RadioKind.WiFi) continue;
                    _radio = r;
                    r.StateChanged += OnRadioStateChanged;
                    break;
                }
            }
        }
        catch (Exception e) { _host.LogError(e); }
        await RefreshWifiAsync();
    }

    /// <summary>
    /// Wi‑Fi bağdaştırıcısını bulur. Konum izni yoksa (24H2+) erişim reddedilir: durum not edilir ve panel her
    /// açılışta yeniden dener, böylece izin sonradan verilirse kabuğu yeniden başlatmak gerekmez.
    /// </summary>
    private async Task<bool> TryFindAdapterAsync()
    {
        if (_adapter != null) return true;
        try
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed)
            {
                _locationDenied = true;
                return false;
            }
            _locationDenied = false;
            var adapters = await WiFiAdapter.FindAllAdaptersAsync();
            if (adapters.Count == 0) return false;
            var a = adapters[0];
            if (Interlocked.CompareExchange(ref _adapter, a, null) is null)
                a.AvailableNetworksChanged += OnAvailableNetworksChanged;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            _locationDenied = true;
            return false;
        }
        catch (Exception e)
        {
            _host.LogError(e);
            return false;
        }
    }

    // ---- Kablolu ----

    private unsafe void ReadEthernet()
    {
        MIB_IF_TABLE2* table = null;
        var adapters = new List<AdapterInfo>();
        try
        {
            if (PInvoke.GetIfTable2(&table) != WIN32_ERROR.NO_ERROR) return;
            var rows = new ReadOnlySpan<MIB_IF_ROW2>(&table->Table.e0, (int)table->NumEntries);
            foreach (ref readonly var row in rows)
            {
                string alias = row.Alias.ToString();
                adapters.Add(new AdapterInfo(row.Type, row.InterfaceAndOperStatusFlags._bitfield % 2 == 1,
                    (int)row.OperStatus == 1 /* IfOperStatusUp */, row.ReceiveLinkSpeed, alias));
            }
        }
        catch (Exception e) { _host.LogError(e); }
        finally
        {
            if (table != null) PInvoke.FreeMibTable(table);
        }
        var wired = NetworkRules.PickWired(adapters);
        EthernetUp = wired != null;
        EthernetAlias = wired?.Alias ?? "Ethernet";
        EthernetSpeedBps = wired?.SpeedBps ?? 0;
    }

    // ---- Wi‑Fi ----

    private async Task RefreshWifiAsync()
    {
        // Yenilemeler üç bildirimden aynı anda başlayabilir: yalnızca en son başlayanın sonucu uygulanır, yoksa
        // eski bir okuma (radyo hâlâ açıkken) yenisinin üstüne yazıp anahtarı yanlış bırakabilirdi.
        int gen = Interlocked.Increment(ref _wifiGeneration);
        bool radioOn = _radio?.State == RadioState.On;
        bool connected = false;
        string? ssid = null;
        int bars = 0;
        try
        {
            if (radioOn || _radio is null)
            {
                // Bağdaştırıcı yoksa (konum izni yok) bağlılık sistemin internet profilinden okunur.
                var profile = _adapter != null
                    ? await _adapter.NetworkAdapter.GetConnectedProfileAsync()
                    : NetworkInformation.GetInternetConnectionProfile();
                if (profile is { IsWlanConnectionProfile: true })
                {
                    connected = true;
                    bars = profile.GetSignalBars() ?? 0;
                    try { ssid = profile.WlanConnectionProfileDetails.GetConnectedSsid(); }
                    catch (Exception) { ssid = null; } // izin yoksa SSID okunamaz; bağlılık yine doğru
                }
            }
        }
        catch (Exception e) { _host.LogError(e); }
        var profiles = ReadProfiles();
        _host.Post(() =>
        {
            if (_disposed || gen != Volatile.Read(ref _wifiGeneration)) return;
            var before = (WifiRadioOn, WifiConnected, ConnectedSsid, ConnectedBars, EthernetUp, EthernetAlias, EthernetSpeedBps);
            // Radyo durumu UI iş parçacığında yeniden okunur: SetStateAsync'ten hemen sonraki okuma gecikebilir.
            WifiRadioOn = _radio?.State == RadioState.On;
            WifiConnected = connected && (WifiRadioOn || _radio is null);
            ConnectedSsid = WifiConnected && !string.IsNullOrEmpty(ssid) ? ssid : null;
            ConnectedBars = WifiConnected ? bars : 0;
            ReadEthernet();
            bool profilesChanged = !Profiles.SetEquals(profiles);
            Profiles = profiles;
            // Ağ bildirimleri sık gelir (sanal bağdaştırıcılar dahil); yalnızca gerçek değişiklik bildirilir ki
            // açık panel boşuna yeniden kurulmasın (yeniden kurulum basılı tıklamayı düşürür).
            if (profilesChanged || before != (WifiRadioOn, WifiConnected, ConnectedSsid, ConnectedBars, EthernetUp, EthernetAlias, EthernetSpeedBps))
                Changed?.Invoke();
        });
    }

    /// <summary>Kayıtlı Wi‑Fi profilleri (profil adı = SSID).</summary>
    private unsafe HashSet<string> ReadProfiles()
    {
        var set = new HashSet<string>();
        HANDLE client = default;
        WLAN_INTERFACE_INFO_LIST* ifaces = null;
        try
        {
            uint version;
            HANDLE h;
            if (PInvoke.WlanOpenHandle(2, null, &version, &h) != 0) return set;
            client = h;
            if (PInvoke.WlanEnumInterfaces(client, null, &ifaces) != 0) return set;
            for (int i = 0; i < ifaces->dwNumberOfItems; i++)
            {
                Guid id = ifaces->InterfaceInfo[i].InterfaceGuid;
                WLAN_PROFILE_INFO_LIST* profiles = null;
                if (PInvoke.WlanGetProfileList(client, &id, null, &profiles) != 0) continue;
                try
                {
                    for (int j = 0; j < profiles->dwNumberOfItems; j++)
                    {
                        set.Add(profiles->ProfileInfo[j].strProfileName.ToString());
                    }
                }
                finally { PInvoke.WlanFreeMemory(profiles); }
            }
        }
        catch (Exception e) { _host.LogError(e); }
        finally
        {
            if (ifaces != null) PInvoke.WlanFreeMemory(ifaces);
            if (!client.IsNull) PInvoke.WlanCloseHandle(client, null);
        }
        return set;
    }

    /// <summary>
    /// Çevredeki ağlar. <paramref name="fresh"/> true ise önce taranır; false ise bağdaştırıcının son raporu okunur
    /// (tarama da <c>AvailableNetworksChanged</c> doğurduğu için bildirime yeniden taramayla yanıt verilmez).
    /// Radyo kapalıysa ya da bağdaştırıcı yoksa boş liste döner.
    /// </summary>
    public async Task<WifiScan> ScanAsync(bool fresh = true)
    {
        if (_radio != null && _radio.State != RadioState.On) return new WifiScan(new([], []), false, false);
        if (!await TryFindAdapterAsync() || _adapter is null)
            return new WifiScan(new([], []), LocationDenied: _locationDenied, NoAdapter: !_locationDenied);
        try
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed)
                return new WifiScan(new([], []), LocationDenied: true, NoAdapter: false);
            if (fresh) await _adapter.ScanAsync();
            var nets = _adapter.NetworkReport.AvailableNetworks;
            var map = new Dictionary<string, WiFiAvailableNetwork>();
            var list = new List<WifiNetwork>();
            foreach (var n in nets)
            {
                if (string.IsNullOrEmpty(n.Ssid)) continue;
                bool secured = n.SecuritySettings.NetworkAuthenticationType is not (NetworkAuthenticationType.Open80211 or NetworkAuthenticationType.None);
                list.Add(new WifiNetwork(n.Ssid, n.SignalBars, secured));
                if (!map.TryGetValue(n.Ssid, out var prev) || prev.SignalBars < n.SignalBars) map[n.Ssid] = n;
            }
            _available = map;
            var profiles = ReadProfiles();
            return new WifiScan(WifiListModel.Build(list, profiles, ConnectedSsid), false, false);
        }
        catch (System.Runtime.InteropServices.COMException e) when ((uint)e.HResult == 0x80070032)
        {
            // Radyo yeni açıldı, bağdaştırıcı henüz hazır değil: boş liste; ağlar gelince NetworksChanged yeniler.
            return new WifiScan(new([], []), false, false);
        }
        catch (UnauthorizedAccessException)
        {
            return new WifiScan(new([], []), LocationDenied: true, NoAdapter: false);
        }
        catch (Exception e)
        {
            _host.LogError(e);
            return new WifiScan(new([], []), false, false);
        }
    }

    public async Task SetWifiRadioAsync(bool on)
    {
        if (_radio is null) return;
        try { await _radio.SetStateAsync(on ? RadioState.On : RadioState.Off); }
        catch (Exception e) { _host.LogError(e); }
        await RefreshWifiAsync();
    }

    /// <summary>Kayıtlı ya da açık bir ağa bağlanır; başarılıysa true.</summary>
    public async Task<bool> ConnectAsync(WifiNetwork network)
    {
        if (_adapter is null || !_available.TryGetValue(network.Ssid, out var n)) return false;
        try
        {
            var result = await _adapter.ConnectAsync(n, WiFiReconnectionKind.Automatic);
            await RefreshWifiAsync();
            return result.ConnectionStatus == WiFiConnectionStatus.Success;
        }
        catch (Exception e)
        {
            _host.LogError(e);
            return false;
        }
    }

    // ---- Bildirimler (herhangi bir iş parçacığı) ----

    private void OnNetworkStatusChanged(object? sender) => _ = RefreshWifiAsync();
    private void OnRadioStateChanged(Radio sender, object args) => _ = RefreshWifiAsync();
    private void OnAvailableNetworksChanged(WiFiAdapter sender, object args)
    {
        _ = RefreshWifiAsync();
        _host.Post(() => { if (!_disposed) NetworksChanged?.Invoke(); });
    }

    public void Dispose()
    {
        _disposed = true;
        NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;
        if (_radio != null) _radio.StateChanged -= OnRadioStateChanged;
        if (_adapter != null) _adapter.AvailableNetworksChanged -= OnAvailableNetworksChanged;
    }
}
