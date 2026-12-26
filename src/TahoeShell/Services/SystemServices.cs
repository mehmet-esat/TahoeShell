using TahoeShell.Hosting;

namespace TahoeShell.Services;

/// <summary>
/// Sistem servislerinin kabı. Her servis ilk kullanıldığında kurulur ve kabuk kapanana kadar kalır
/// (ağ servisi menü çubuğu simgesi için hemen kurulur). Kurulum hatası kabuğu kapatmaz: günlüğe yazılır,
/// servis null kalır ve ilgili kontrol gizlenir.
/// </summary>
internal sealed class SystemServices : IDisposable
{
    private readonly ShellHost host;
    private AudioService? _audio;

    public SystemServices(ShellHost host)
    {
        this.host = host;
        try { Network = new NetworkService(host); }
        catch (Exception e) { host.LogError(e); }
        // Parlaklık açılışta bir kez okunur: denetim merkezi ilk açılışta Ekran kutusuyla birlikte açılsın.
        try
        {
            Brightness = new BrightnessService(host);
            Brightness.Refresh();
        }
        catch (Exception e) { host.LogError(e); }
    }

    public BrightnessService? Brightness { get; }

    private BluetoothService? _bluetooth;
    private bool _bluetoothFailed;

    public BluetoothService? Bluetooth
    {
        get
        {
            if (_bluetooth is null && !_bluetoothFailed)
            {
                try { _bluetooth = new BluetoothService(host); }
                catch (Exception e) { _bluetoothFailed = true; host.LogError(e); }
            }
            return _bluetooth;
        }
    }

    private PhoneService? _phone;

    /// <summary>Offer ile bağlı telefon.</summary>
    public PhoneService Phone => _phone ??= new PhoneService(host);

    private MediaService? _media;

    /// <summary>Windows bildirimleri (bildirim merkezi açılınca okunur).</summary>
    public NotificationService Notifications => _notifications ??= new NotificationService(host, Phone);
    private NotificationService? _notifications;

    public MediaService Media => _media ??= new MediaService(host);

    public NetworkService? Network { get; }

    private bool _audioFailed;

    public AudioService? Audio
    {
        get
        {
            if (_audio is null && !_audioFailed)
            {
                try { _audio = new AudioService(host); }
                catch (Exception e) { _audioFailed = true; host.LogError(e); }
            }
            return _audio;
        }
    }

    private AirplaneService? _airplane;
    private bool _airplaneFailed;

    public AirplaneService? Airplane
    {
        get
        {
            if (_airplane is null && !_airplaneFailed)
            {
                try { _airplane = new AirplaneService(host); }
                catch (Exception e) { _airplaneFailed = true; host.LogError(e); }
            }
            return _airplane;
        }
    }

    public void Dispose()
    {
        _phone?.Dispose();
        _bluetooth?.Dispose();
        _media?.Dispose();
        Brightness?.Dispose();
        _airplane?.Dispose();
        _audio?.Dispose();
        Network?.Dispose();
    }
}
