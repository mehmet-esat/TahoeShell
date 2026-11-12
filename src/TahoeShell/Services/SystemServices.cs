using TahoeShell.Hosting;

namespace TahoeShell.Services;

/// <summary>
/// Sistem servislerinin kabı. Her servis ilk kullanıldığında kurulur ve kabuk kapanana kadar kalır
/// (ağ servisi menü çubuğu simgesi için hemen kurulur). Kurulum hatası kabuğu kapatmaz: günlüğe yazılır,
/// servis null kalır ve ilgili kontrol gizlenir.
/// </summary>
internal sealed class SystemServices(ShellHost host) : IDisposable
{
    private AudioService? _audio;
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

    public void Dispose()
    {
        _audio?.Dispose();
    }
}
