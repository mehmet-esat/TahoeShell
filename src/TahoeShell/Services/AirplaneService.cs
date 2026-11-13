using TahoeShell.Core.Devices;
using TahoeShell.Hosting;
using TahoeShell.Interop;
using Windows.Devices.Radios;

namespace TahoeShell.Services;

/// <summary>
/// Uçak modu. Önce Windows'un kendi uçak modu (RadioManagementAPI) kullanılır; bu bilgisayarda radyolar zaten
/// kapalıyken "tüm radyolar kapalı" kuralı uçak modunu yanlışlıkla açık gösterirdi. API yoksa ya da başarısızsa
/// spec 7.4'teki yedek: tüm radyolar kapatılır, kapatırken önce açık olanlar geri açılır.
/// Durum değişikliği radyo bildirimleriyle gelir; <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed class AirplaneService : IDisposable
{
    /// <summary>Uçak modu değişimi sürerken ikinci işlem başlamasın; panel kapatılıp açılsa da (ya da kutu ile ayrıntı arasında) ortak.</summary>
    public Core.Panels.BusyGate Gate { get; } = new();

    private readonly ShellHost _host;
    private readonly IRadioManager? _manager;
    private readonly List<Radio> _radios = [];
    private HashSet<RadioKind>? _wasOn;
    private bool _disposed;

    public bool IsOn { get; private set; }
    public event Action? Changed;

    public AirplaneService(ShellHost host)
    {
        _host = host;
        try { _manager = RadioManager.Create(); }
        catch (Exception e) { host.LogError(e); }
        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            // Liste arka planda kurulur, UI iş parçacığında atanır (Refresh onu UI'da okur).
            var found = new List<Radio>();
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed)
                foreach (var r in await Radio.GetRadiosAsync()) found.Add(r);
            _host.Post(() =>
            {
                if (_disposed) return;
                foreach (var r in found)
                {
                    _radios.Add(r);
                    r.StateChanged += OnRadioChanged;
                }
            });
        }
        catch (Exception e) { _host.LogError(e); }
        _host.Post(Refresh);
    }

    private void OnRadioChanged(Radio sender, object args) => _host.Post(Refresh);

    private bool? ReadSystem()
    {
        if (_manager is null) return null;
        try { return _manager.GetSystemRadioState(out int enabled, out _, out _) == 0 ? enabled == 0 : null; }
        catch (Exception) { return null; }
    }

    public void Refresh()
    {
        if (_disposed) return;
        bool on = ReadSystem() ?? DeviceRules.AirplaneOn(_radios.Select(r => r.State == RadioState.On).ToList());
        if (on == IsOn) return;
        IsOn = on;
        Changed?.Invoke();
    }

    public async Task SetAsync(bool on)
    {
        bool done = false;
        if (_manager != null)
        {
            try { done = _manager.SetSystemRadioState(on ? 0 : 1) == 0; }
            catch (Exception e) { _host.LogError(e); }
        }
        if (!done) await SetRadiosAsync(on);
        // Windows değişikliği gecikmeli uygular (spike: 1,5 sn sonra okundu) ve radyolar zaten kapalıysa hiçbir radyo
        // bildirimi gelmez: istenen duruma ulaşana kadar birkaç kez oku.
        foreach (int delay in (int[])[250, 500, 1000, 2000])
        {
            await Task.Delay(delay);
            if (ReadSystem() == on) break;
        }
        _host.Post(Refresh);
    }

    private async Task SetRadiosAsync(bool on)
    {
        try
        {
            if (on)
            {
                _wasOn = _radios.Where(r => r.State == RadioState.On).Select(r => r.Kind).ToHashSet();
                foreach (var r in _radios) await r.SetStateAsync(RadioState.Off);
            }
            else
            {
                foreach (var r in _radios)
                    if (_wasOn is null || _wasOn.Contains(r.Kind)) await r.SetStateAsync(RadioState.On);
                _wasOn = null;
            }
        }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var r in _radios) r.StateChanged -= OnRadioChanged;
    }
}
