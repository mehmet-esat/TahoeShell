using System.Runtime.InteropServices;
using TahoeShell.Core.Config;
using TahoeShell.Core.Theming;
using TahoeShell.Interop;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Hosting;

/// <summary>
/// Sürecin tek UI iş parçacığı: DispatcherQueue, Compositor, çizim cihazı, ayarlar ve sistem
/// bildirimlerini dinleyen gizli pencere.
/// </summary>
internal sealed unsafe class ShellHost : IWindowTarget, IDisposable
{
    private const int ExitHotkeyId = 1;
    private const uint VK_Q = 0x51;
    private const nuint PBT_APMRESUMEAUTOMATIC = 0x12;
    private const uint SPI_SETLOGICALDPIOVERRIDE = 0x009F;
    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint WM_TIMECHANGE = 0x001E;

    private readonly HWND _messageWindow;
    private readonly uint _taskbarCreatedMsg;
    private readonly uint _commandMsg;

    /// <summary>İkinci bir kopyanın komutu (<c>TahoeShell.exe --spotlight</c> gibi); değer komut kodudur.</summary>
    public event Action<int>? CommandReceived;
    public const string CommandMessageName = "TahoeShell.Command", HostClassName = "TahoeShell.Host";

    /// <summary>Kabuğun kendi içinden komut tetikler (ör. denetim merkezindeki Stage Manager → Mission Control).</summary>
    public void RaiseCommand(int code) => Post(() => CommandReceived?.Invoke(code));
    private bool _exiting;

    public Compositor Compositor { get; }
    public DrawingDevice Drawing { get; }
    public ShellConfig Config { get; }
    public ConfigStore ConfigStore { get; }
    public string DataDirectory { get; }
    public ThemeMode Theme { get; private set; }
    public bool TransparencyEnabled { get; private set; }

    public event Action? ThemeChanged;

#if DEBUG
    /// <summary>Deneme pencereleri Windows'un temasını değiştirmeden öbür temada açılabilsin.</summary>
    internal void UseTheme(ThemeMode theme) => Theme = theme;
#endif
    public event Action? TransparencyChanged;
    public event Action? TaskbarRecreated;

    private long _suppressTaskbarCreatedUntil;

    /// <summary>Kabuk TaskbarCreated yayınlayacak (tepsi devralma): bu süre içinde gelen yayın Explorer'ın değil bizim.</summary>
    public void SuppressTaskbarCreated(int ms) => _suppressTaskbarCreatedUntil = Environment.TickCount64 + ms;
    /// <summary>Ekran düzeni, çözünürlük ya da ölçek değişmiş olabilir.</summary>
    public event Action? DisplayChanged;
    /// <summary>Sistem saati ya da saat dilimi değişti, veya uykudan dönüldü: saat hemen yenilenmeli.</summary>
    public event Action? ClockChanged;
    /// <summary>Duvar kağıdı (ya da slayt gösterisi resmi) değişti.</summary>
    public event Action? WallpaperChanged;
    /// <summary>Oturum kapanıyor ya da çıkış istendi; görev çubuğu hemen geri yüklenmeli.</summary>
    public event Action? Exiting;

    public ShellHost(string dataDirectory)
    {
        DataDirectory = dataDirectory;
        ConfigStore = new ConfigStore(dataDirectory);
        Config = ConfigStore.Load();

        ComInterop.CreateDispatcherQueueForCurrentThread();
        _dispatcher = Windows.System.DispatcherQueue.GetForCurrentThread();
        Compositor = new Compositor();
        Drawing = new DrawingDevice(Compositor);

        Theme = SystemSettingsWatcher.ReadTheme();
        TransparencyEnabled = SystemSettingsWatcher.ReadTransparency();

        // Yayın mesajlarını (WM_SETTINGCHANGE, TaskbarCreated) almak için gizli üst düzey pencere;
        // HWND_MESSAGE pencereleri yayın almaz.
        _messageWindow = WindowRouter.Create(HostClassName, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0);
        WindowRouter.Register(_messageWindow, this);
        _taskbarCreatedMsg = PInvoke.RegisterWindowMessage("TaskbarCreated");
        _commandMsg = PInvoke.RegisterWindowMessage(CommandMessageName);
        // Kabuk yükseltilmiş çalışmıyor; yine de düşük bütünlüklü süreçlerden komut gelebilsin.
        PInvoke.ChangeWindowMessageFilterEx(_messageWindow, _commandMsg, WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW, null);

        // Geçici çıkış yolu (logo menüsü 1b'de gelene kadar): Ctrl+Alt+Shift+Q
        PInvoke.RegisterHotKey(_messageWindow, ExitHotkeyId,
            HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, VK_Q);

        WindowRouter.OnError = e =>
        {
            LogError(e);
            Exit();
        };
    }

    private readonly Dictionary<int, Action> _hotkeys = [];
    private int _nextHotkeyId = 100;

    private static readonly TimeSpan HotkeyRetry = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Genel kısayol tuşu (Spotlight: Alt+Boşluk). Tuş doluysa günlüğe yazılır ve boşalana kadar yeniden denenir:
    /// kabuk açılırken dolu olan Alt+Boşluk sonradan boşalıyor, tek denemede Spotlight kısayolsuz kalıyordu.
    /// </summary>
    public void RegisterHotKey(HOT_KEY_MODIFIERS mods, uint vk, Action action)
    {
        int id = _nextHotkeyId++;
        _hotkeys[id] = action;
        if (TryRegisterHotKey(id, mods, vk)) return;
        LogError(new InvalidOperationException(
            $"Kısayol alınamadı (değiştirici {mods}, tuş 0x{vk:X}, Win32 {Marshal.GetLastWin32Error()}); boşalana kadar denenecek."));
        RetryHotKey(id, mods, vk);
    }

    private bool TryRegisterHotKey(int id, HOT_KEY_MODIFIERS mods, uint vk) =>
        PInvoke.RegisterHotKey(_messageWindow, id, mods | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vk);

    private void RetryHotKey(int id, HOT_KEY_MODIFIERS mods, uint vk) => After(HotkeyRetry, () =>
    {
        if (TryRegisterHotKey(id, mods, vk)) FsTrace.Write($"kısayol sonradan alındı ({mods}, 0x{vk:X})");
        else RetryHotKey(id, mods, vk);
    });

    public void Run()
    {
        while (true)
        {
            int result = PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0);
            if (result == 0) break; // WM_QUIT
            if (result == -1) // geçersiz parametre: döngü dönmeye devam ederse CPU'yu yakar
            {
                LogError(new InvalidOperationException($"GetMessage başarısız (Win32 {Marshal.GetLastWin32Error()})"));
                break;
            }
            PInvoke.TranslateMessage(msg);
            PInvoke.DispatchMessage(msg);
        }
    }

    /// <summary>Temiz kapanış: <see cref="Exiting"/> çağrılır, mesaj döngüsü biter.</summary>
    public void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        Exiting?.Invoke();
        PInvoke.PostQuitMessage(0);
    }

    private readonly Windows.System.DispatcherQueue _dispatcher;

    /// <summary>
    /// İşi UI iş parçacığında çalıştırır (WinRT/COM tamamlanmaları ve bildirimleri buradan geçer).
    /// Hata kabuğu kapatmaz, günlüğe yazılır. Kapanış sırasında kuyruğa alınamazsa sessizce bırakılır.
    /// </summary>
    public void Post(Action action) => _dispatcher.TryEnqueue(() =>
    {
        try { action(); }
        catch (Exception e) { LogError(e); }
    });

    private readonly HashSet<Windows.System.DispatcherQueueTimer> _oneShots = [];

    /// <summary>
    /// İşi <paramref name="delay"/> sonra UI iş parçacığında bir kez çalıştırır. Zamanlayıcı tetiklenene kadar burada
    /// tutulur: yalnızca yerel değişkende tutulan zamanlayıcı çöp toplayıcıyla gidince hiç tetiklenmiyordu (kapanan
    /// Spotlight penceresi ekranın ortasında görünmez ama "görünür" kalıyor, tam ekran algılamayı kör ediyordu).
    /// </summary>
    public void After(TimeSpan delay, Action action)
    {
        var t = _dispatcher.CreateTimer();
        t.Interval = delay;
        t.IsRepeating = false;
        _oneShots.Add(t);
        t.Tick += (s, _) =>
        {
            _oneShots.Remove(s);
            try { action(); }
            catch (Exception e) { LogError(e); }
        };
        t.Start();
    }

    public void LogError(Exception e)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.AppendAllText(Path.Combine(DataDirectory, "error.log"), $"[{DateTime.Now:O}] {e}{Environment.NewLine}");
        }
        catch (Exception) { } // günlük yazılamasa da çökme yolu açılmamalı (görev çubuğu geri gelmeli)
    }

    public nint WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = false;
        if (msg == _commandMsg)
        {
            handled = true;
            try { CommandReceived?.Invoke((int)w.Value); }
            catch (Exception e) { LogError(e); }
            return 0;
        }
        if (msg == _taskbarCreatedMsg)
        {
            if (Environment.TickCount64 < _suppressTaskbarCreatedUntil) return 0; // kabuğun kendi yayını (tepsi)
            TaskbarRecreated?.Invoke();
            return 0;
        }
        switch (msg)
        {
            case PInvoke.WM_HOTKEY when (int)w.Value == ExitHotkeyId:
                handled = true;
                Exit();
                return 0;

            case PInvoke.WM_HOTKEY when _hotkeys.TryGetValue((int)w.Value, out var hotkeyAction):
                handled = true;
                try { hotkeyAction(); }
                catch (Exception e) { LogError(e); }
                return 0;

            case PInvoke.WM_DISPLAYCHANGE:
                Drawing.CheckDeviceLost();
                DisplayChanged?.Invoke();
                return 0;

            case PInvoke.WM_POWERBROADCAST when w.Value == PBT_APMRESUMEAUTOMATIC:
                Drawing.CheckDeviceLost();
                DisplayChanged?.Invoke();
                ClockChanged?.Invoke();
                return 0;

            case WM_TIMECHANGE:
                TimeZoneInfo.ClearCachedData(); // saat dilimi değiştiyse DateTime.Now yeni dilimi görsün
                ClockChanged?.Invoke();
                return 0;

            case PInvoke.WM_ENDSESSION when w.Value != 0:
                Exiting?.Invoke();
                return 0;

            case PInvoke.WM_SETTINGCHANGE when l.Value != 0
                && Marshal.PtrToStringUni(l.Value) == "ImmersiveColorSet":
                RefreshSystemSettings();
                return 0;

            case PInvoke.WM_SETTINGCHANGE when (uint)w.Value == SPI_SETDESKWALLPAPER:
                WallpaperChanged?.Invoke();
                return 0;

            case PInvoke.WM_SETTINGCHANGE when (uint)w.Value == SPI_SETLOGICALDPIOVERRIDE:
                DisplayChanged?.Invoke(); // ölçek değişti
                return 0;
        }
        return 0;
    }

    private void RefreshSystemSettings()
    {
        var theme = SystemSettingsWatcher.ReadTheme();
        if (theme != Theme)
        {
            Theme = theme;
            ThemeChanged?.Invoke();
        }
        bool transparency = SystemSettingsWatcher.ReadTransparency();
        if (transparency != TransparencyEnabled)
        {
            TransparencyEnabled = transparency;
            TransparencyChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        PInvoke.UnregisterHotKey(_messageWindow, ExitHotkeyId);
        WindowRouter.Unregister(_messageWindow);
        PInvoke.DestroyWindow(_messageWindow);
        Drawing.Dispose();
    }
}
