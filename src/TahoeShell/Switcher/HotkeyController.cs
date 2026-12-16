using TahoeShell.Hosting;

namespace TahoeShell.Switcher;

/// <summary>
/// Klavye kancasının tuşlarını arayüz iş parçacığına taşır: tek başına Windows tuşu (Tahoe Uygulamalar) ve ses tuşları.
/// Alt+Tab Windows'un kendisinde (kullanıcı isteği 2026-12-16; kendi uygulama değiştiricimiz kaldırıldı).
/// </summary>
internal sealed class HotkeyController : IDisposable
{
    /// <summary>Windows tuşu tek başına basıldı (Başlat yerine Tahoe Uygulamalar açılır).</summary>
    public event Action? LauncherRequested;

    /// <summary>Klavyedeki ses tuşu: +1, -1, 0 (sessiz).</summary>
    public event Action<int>? VolumeKey;

    public HotkeyController(ShellHost host)
    {
        KeyboardHook.Start(key => host.Post(() => OnKey(key)));
        // Deneme/otomasyon: --volume-up, --volume-down
        host.CommandReceived += code =>
        {
            if (code == 11) OnKey(SwitchKey.VolumeUp);
            else if (code == 12) OnKey(SwitchKey.VolumeDown);
        };
    }

    private void OnKey(SwitchKey key)
    {
        switch (key)
        {
            case SwitchKey.Launcher: LauncherRequested?.Invoke(); break;
            case SwitchKey.VolumeUp: VolumeKey?.Invoke(1); break;
            case SwitchKey.VolumeDown: VolumeKey?.Invoke(-1); break;
            case SwitchKey.VolumeMute: VolumeKey?.Invoke(0); break;
        }
    }

    public void Dispose() => KeyboardHook.Stop();
}
