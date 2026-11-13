using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using TahoeShell.Core.Audio;
using TahoeShell.Hosting;
using TahoeShell.Interop;

namespace TahoeShell.Services;

internal sealed record AudioDevice(string Id, string Name, AudioKind Kind);

/// <summary>
/// Varsayılan ses çıkışı: düzey, sessiz, etkin çıkış cihazları ve varsayılanı değiştirme (Core Audio + IPolicyConfig).
/// Ses ya da cihaz bildirimleri herhangi bir iş parçacığından gelir; durum UI iş parçacığında güncellenir ve
/// <see cref="Changed"/> orada çağrılır. Varsayılan cihaz değişince ses arayüzü yeni cihaza yeniden bağlanır.
/// </summary>
[GeneratedComClass]
internal sealed partial class AudioService : IDisposable, IAudioEndpointVolumeCallback, IMMNotificationClient
{
    private readonly ShellHost _host;
    private readonly IMMDeviceEnumerator _enumerator;
    private IAudioEndpointVolume? _volume;
    private IPolicyConfig? _policy;
    private bool _disposed;

    public float Volume { get; private set; }
    public bool Muted { get; private set; }
    public string? DefaultId { get; private set; }
    public IReadOnlyList<AudioDevice> Outputs { get; private set; } = [];

    /// <summary>Çıkış cihazı değiştirilebilir mi (1c spike: IPolicyConfig bu bilgisayarda çalışıyor).</summary>
    public bool CanSwitch { get; private set; } = true;
    private int _switchFailures;

    public event Action? Changed;

    public AudioService(ShellHost host)
    {
        _host = host;
        _enumerator = CoreAudio.CreateEnumerator();
        RefreshDevices();
        BindDefault();
        try { _enumerator.RegisterEndpointNotificationCallback(this); }
        catch (Exception e) { host.LogError(e); }
    }

    private void BindDefault()
    {
        if (_volume != null)
        {
            try { _volume.UnregisterControlChangeNotify(this); } catch (Exception) { } // eski cihaz gitmiş olabilir
            ReleaseCom(_volume); // sonlandırıcıyı beklemeden: eski cihazın ses arayüzü hemen bırakılsın
            _volume = null;
        }
        try
        {
            _enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Console, out var device);
            device.GetId(out string id);
            DefaultId = id;
            _volume = CoreAudio.ActivateVolume(device);
            _volume.RegisterControlChangeNotify(this);
            ReadVolume();
        }
        catch (COMException e) when ((uint)e.HResult == 0x80070490) // ERROR_NOT_FOUND: hiç çıkış cihazı yok
        {
            DefaultId = null;
            Volume = 0;
            Muted = false;
        }
        catch (Exception e)
        {
            _host.LogError(e);
        }
    }

    private static void ReleaseCom(object? o)
    {
        if (o is ComObject co) co.FinalRelease();
    }

    private void ReadVolume()
    {
        if (_volume is null) return;
        try
        {
            _volume.GetMasterVolumeLevelScalar(out float level);
            _volume.GetMute(out int mute);
            Volume = level;
            Muted = mute != 0;
        }
        catch (Exception e) { _host.LogError(e); }
    }

    private void RefreshDevices()
    {
        var raw = new List<(string Id, string Desc, string Friendly, AudioKind Kind)>();
        try
        {
            _enumerator.EnumAudioEndpoints(EDataFlow.Render, CoreAudio.DeviceStateActive, out var collection);
            collection.GetCount(out uint n);
            for (uint i = 0; i < n; i++)
            {
                collection.Item(i, out var d);
                d.GetId(out string id);
                d.OpenPropertyStore(0, out var store);
                string friendly = CoreAudio.ReadString(store, PropertyKey.FriendlyName) ?? id;
                string desc = CoreAudio.ReadString(store, PropertyKey.DeviceDesc) ?? friendly;
                var kind = AudioRules.Kind(CoreAudio.ReadUInt(store, PropertyKey.FormFactor) ?? 0);
                raw.Add((id, desc, friendly, kind));
            }
        }
        catch (Exception e) { _host.LogError(e); }
        var names = AudioRules.DisplayNames(raw.Select(r => (r.Desc, r.Friendly)).ToList());
        Outputs = raw.Select((r, i) => new AudioDevice(r.Id, names[i], r.Kind)).ToList();
    }

    public void SetVolume(float level)
    {
        if (_volume is null) return;
        try
        {
            _volume.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 1), Guid.Empty);
            if (Muted && level > 0) _volume.SetMute(0, Guid.Empty); // macOS gibi: sesi açmak sessizi kaldırır
            Volume = level;
        }
        catch (Exception e) { _host.LogError(e); }
    }

    public void ToggleMute()
    {
        if (_volume is null) return;
        try { _volume.SetMute(Muted ? 0 : 1, Guid.Empty); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void SetDefault(string id)
    {
        try
        {
            _policy ??= CoreAudio.CreatePolicyConfig();
            _policy.SetDefaultEndpoint(id, ERole.Console);
            _policy.SetDefaultEndpoint(id, ERole.Multimedia);
            _switchFailures = 0;
        }
        catch (Exception e)
        {
            _host.LogError(e);
            // Tek hata (cihaz o an çıkarılıyordu vb.) oturum boyu kapatmasın; üst üste üçüncüde satırlar ses ayarlarını açar.
            if (++_switchFailures < 3) return;
            CanSwitch = false;
            Changed?.Invoke();
        }
    }

    private void Post(Action update) => _host.Post(() =>
    {
        if (_disposed) return;
        update();
        Changed?.Invoke();
    });

    // ---- Bildirimler (COM iş parçacığı) ----

    void IAudioEndpointVolumeCallback.OnNotify(nint notifyData) => Post(ReadVolume);

    void IMMNotificationClient.OnDeviceStateChanged(string id, uint newState) => Post(RefreshDevices);
    void IMMNotificationClient.OnDeviceAdded(string id) => Post(RefreshDevices);
    void IMMNotificationClient.OnDeviceRemoved(string id) => Post(RefreshDevices);

    void IMMNotificationClient.OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? id)
    {
        if (flow == EDataFlow.Render && role == ERole.Console)
            Post(() => { BindDefault(); RefreshDevices(); });
    }

    void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch (Exception) { }
        try { _volume?.UnregisterControlChangeNotify(this); } catch (Exception) { }
    }
}
