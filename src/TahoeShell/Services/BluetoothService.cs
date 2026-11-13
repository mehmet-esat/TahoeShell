using TahoeShell.Core.Devices;
using TahoeShell.Hosting;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace TahoeShell.Services;

internal sealed record BtDevice(string Id, string Name, BtKind Kind, bool Connected, int? Battery, bool CanToggle);

/// <summary>
/// Bluetooth: radyo (Windows.Devices.Radios) ve eşleşmiş klasik/LE cihazlar. Cihaz izleyicileri yalnızca Bluetooth
/// ayrıntısı açıkken (<see cref="Activate"/> / <see cref="Deactivate"/>) çalışır; bağlantı durumu cihaz nesnesinin
/// ConnectionStatus'undan (1c spike: DeviceInformation ek özellikleri CsWinRT'de geçilemiyor, bu yüzden pil de yok).
/// Bağlan/kopar spike'ta denenemedi → <see cref="BtDevice.CanToggle"/> hep false, satır Bluetooth ayarlarını açar.
/// Tüm durum ve <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed class BluetoothService : IDisposable
{
    /// <summary>Bluetooth radyosu değişimi sürerken ikinci işlem başlamasın; panel kapatılıp açılsa da (ya da kutu ile ayrıntı arasında) ortak.</summary>
    public Core.Panels.BusyGate RadioGate { get; } = new();

    private readonly ShellHost _host;
    private Radio? _radio;
    private readonly List<DeviceWatcher> _watchers = [];
    private readonly Dictionary<string, Entry> _entries = [];
    /// <summary>Removed olayı, cihaz nesnesi (FromIdAsync) hazır olmadan geldiyse: geç gelen ekleme bırakılır.</summary>
    private readonly HashSet<string> _removedBeforeAdd = [];
    private int _active, _generation;
    private bool _disposed;

    private sealed class Entry(string id, string name, BtKind kind, IDisposable device, Func<bool> connected)
    {
        public string Id = id, Name = name;
        public BtKind Kind = kind;
        public IDisposable Device = device;
        public Func<bool> Connected = connected;
        public Action? Unsubscribe;
    }

    public bool Available { get; private set; }
    public bool RadioOn { get; private set; }
    public IReadOnlyList<BtDevice> Devices { get; private set; } = [];
    public event Action? Changed;

    public BluetoothService(ShellHost host)
    {
        _host = host;
        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return;
            foreach (var r in await Radio.GetRadiosAsync())
            {
                if (r.Kind != RadioKind.Bluetooth) continue;
                _host.Post(() =>
                {
                    if (_disposed || _radio != null) return;
                    _radio = r;
                    r.StateChanged += OnRadioStateChanged;
                    Available = true;
                    RadioOn = r.State == RadioState.On;
                    Changed?.Invoke();
                });
                break;
            }
        }
        catch (Exception e) { _host.LogError(e); }
    }

    private void OnRadioStateChanged(Radio sender, object args) => _host.Post(() =>
    {
        if (_disposed) return;
        bool on = sender.State == RadioState.On;
        if (on == RadioOn) return;
        RadioOn = on;
        Changed?.Invoke();
    });

    public async Task SetRadioAsync(bool on)
    {
        if (_radio is not { } r) return;
        var result = await r.SetStateAsync(on ? RadioState.On : RadioState.Off);
        if (result != RadioAccessStatus.Allowed)
            throw new InvalidOperationException($"Bluetooth radyosu değiştirilemedi: {result}");
    }

    // ---- Eşleşmiş cihazlar ----

    public void Activate()
    {
        if (_active++ > 0) return;
        int gen = ++_generation;
        try
        {
            foreach (var (selector, le) in new[]
            {
                (BluetoothDevice.GetDeviceSelectorFromPairingState(true), false),
                (BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), true),
            })
            {
                var w = DeviceInformation.CreateWatcher(selector);
                w.Added += (sender, info) =>
                {
                    string id = info.Id, name = info.Name;
                    // Kuyruk sırası korunur: bu silme, aşağıdaki eklemenin sonucundan önce işlenir.
                    _host.Post(() => _removedBeforeAdd.Remove(id));
                    _ = AddAsync(id, name, le, gen);
                };
                w.Removed += (sender, update) => _host.Post(() =>
                {
                    if (gen != _generation) return;
                    if (_entries.ContainsKey(update.Id)) Remove(update.Id);
                    else _removedBeforeAdd.Add(update.Id);
                });
                // İzleyici Updated işleyicisi olmadan güncellemeleri güvenilir bildirmez; ad değişebilir.
                w.Updated += (sender, update) =>
                {
                    string id = update.Id;
                    string? name = update.Properties.TryGetValue("System.ItemNameDisplay", out var v) ? v as string : null;
                    _host.Post(() =>
                    {
                        if (gen != _generation || !_entries.TryGetValue(id, out var e)) return;
                        if (!string.IsNullOrWhiteSpace(name)) e.Name = name;
                        Publish();
                    });
                };
                w.Start();
                _watchers.Add(w);
            }
        }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Deactivate()
    {
        if (_active == 0 || --_active > 0) return;
        _generation++;
        foreach (var w in _watchers)
        {
            try { if (w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) w.Stop(); }
            catch (Exception e) { _host.LogError(e); }
        }
        _watchers.Clear();
        _removedBeforeAdd.Clear();
        foreach (var id in _entries.Keys.ToList()) Remove(id, publish: false);
        Publish();
    }

    private async Task AddAsync(string id, string name, bool le, int gen)
    {
        try
        {
            Entry entry;
            if (le)
            {
                var d = await BluetoothLEDevice.FromIdAsync(id);
                if (d is null) return;
                entry = new Entry(id, Pick(d.Name, name), DeviceRules.KindFromAppearance(d.Appearance.RawValue), d,
                    () => d.ConnectionStatus == BluetoothConnectionStatus.Connected);
                Windows.Foundation.TypedEventHandler<BluetoothLEDevice, object> h = (_, _) => _host.Post(Publish);
                d.ConnectionStatusChanged += h;
                entry.Unsubscribe = () => d.ConnectionStatusChanged -= h;
            }
            else
            {
                var d = await BluetoothDevice.FromIdAsync(id);
                if (d is null) return;
                entry = new Entry(id, Pick(d.Name, name), DeviceRules.KindFromClassOfDevice(d.ClassOfDevice.RawValue), d,
                    () => d.ConnectionStatus == BluetoothConnectionStatus.Connected);
                Windows.Foundation.TypedEventHandler<BluetoothDevice, object> h = (_, _) => _host.Post(Publish);
                d.ConnectionStatusChanged += h;
                entry.Unsubscribe = () => d.ConnectionStatusChanged -= h;
            }
            _host.Post(() =>
            {
                if (_disposed || gen != _generation || _removedBeforeAdd.Remove(id))
                {
                    Release(entry);
                    return;
                }
                if (_entries.Remove(id, out var old)) Release(old);
                _entries[id] = entry;
                Publish();
            });
        }
        catch (Exception e) { _host.LogError(e); }
    }

    private static string Pick(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) ? a : !string.IsNullOrWhiteSpace(b) ? b : "Bluetooth cihazı";

    private void Remove(string id) => Remove(id, publish: true);

    private void Remove(string id, bool publish)
    {
        if (!_entries.Remove(id, out var e)) return;
        Release(e);
        if (publish) Publish();
    }

    private void Release(Entry e)
    {
        try
        {
            e.Unsubscribe?.Invoke();
            e.Device.Dispose();
        }
        catch (Exception ex) { _host.LogError(ex); }
    }

    private void Publish()
    {
        if (_disposed) return;
        var list = new List<BtDevice>();
        foreach (var e in _entries.Values)
        {
            bool connected = false;
            try { connected = e.Connected(); }
            catch (Exception ex) { _host.LogError(ex); }
            list.Add(new BtDevice(e.Id, e.Name, e.Kind, connected, null, CanToggle: false));
        }
        // Bağlı olanlar önce, sonra ada göre (macOS gibi).
        list.Sort((x, y) => x.Connected != y.Connected ? (x.Connected ? -1 : 1) : string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
        if (list.SequenceEqual(Devices)) return;
        Devices = list;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _active = Math.Min(_active, 1);
        Deactivate();
        _disposed = true;
        if (_radio != null) _radio.StateChanged -= OnRadioStateChanged;
    }
}
