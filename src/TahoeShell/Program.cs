using System.Diagnostics;
using TahoeShell.Core.Taskbar;
using TahoeShell.Hosting;
using TahoeShell.Taskbar;

namespace TahoeShell;

internal static class Program
{
    private static readonly string DataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TahoeShell");

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--watchdog", var pidText] && int.TryParse(pidText, out int pid))
            return Watchdog(pid);
#if DEBUG
        // Deneme kipleri sistem durumunu değiştirir (ses çıkışı, parlaklık...): yayın exe'sinde yok.
        if (args is ["--spike1c", var spikeMode])
            return Dev.Spike1c.Run(spikeMode, DataDir);
        if (args is ["--spike1b2", ..] spikeArgs)
            return Dev.Spike1b2.Run(spikeArgs.Length > 1 ? spikeArgs[1] : null, DataDir);
#endif

        if (args is [("--spotlight" or "--apps" or "--notifications"
                or "--mission" or "--cc" or "--network" or "--volume" or "--volume-up" or "--volume-down" or "--banner-test" or "--stage" or "--appbar-reset") and var command])
            return SendCommand(command switch
            {
                "--apps" => 2, "--notifications" => 3,
                "--mission" => 7, "--cc" => 8, "--network" => 9, "--volume" => 10, "--volume-up" => 11, "--volume-down" => 12, "--banner-test" => 13, "--stage" => Stage.StageManagerController.Command, "--appbar-reset" => 15, _ => 1,
            });

        // Mağaza uygulamasının (Claude) içinden açıldıysa ayarlar paketin gizli kopyasına yazılırdı: dışarıda yeniden aç.
        if (Startup.PackageEscape.RelaunchIfRedirected(DataDir)) return 0;

        // Tek kopya: ikinci kopya hiçbir şeye dokunmadan çıkar (özgün görev çubuğu durumu bozulmasın).
        using var single = new Mutex(initiallyOwned: true, @"Local\TahoeShell.Single", out bool isFirst);
        if (!isFirst) return 0;
        Hosting.FsTrace.Init(DataDir);

        var marker = new TaskbarMarker(DataDir);
        var taskbar = new TaskbarController();

        // Önceki süreç çöktüyse önce görev çubuğunu geri getir.
        if (marker.TryReadStale(out var stale)) taskbar.RestoreAll(stale.WasAutoHide);

        TaskbarOriginalState original = taskbar.ReadCurrent() with { OwnerPid = Environment.ProcessId };
        marker.Write(original);
        RestoreStageWindows(); // önceki kabuk da bekçisi de öldüyse ekran dışında pencere kalmasın
        StartWatchdog();
        taskbar.HideAll();

        int restored = 0;
        void Restore()
        {
            if (Interlocked.Exchange(ref restored, 1) != 0) return;
            taskbar.RestoreAll(original.WasAutoHide);
            marker.Clear();
            Hud.BannerSuppressor.RestoreFromMarker(DataDir); // Windows bildirim balonları geri
        }
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Restore();

        try
        {
            using var host = new ShellHost(DataDir);
            // Geri yüklemeden sonra kuyrukta bekleyen bir TaskbarCreated görev çubuğunu yeniden gizlemesin.
            host.TaskbarRecreated += () => { if (Volatile.Read(ref restored) == 0) taskbar.HideAll(); };
            host.Exiting += Restore;
            using var menuBars = new MenuBar.MenuBarManager(host);
            using var menus = new MenuBar.MenuBarController(host, menuBars);
            using var services = new Services.SystemServices(host);
            using var panels = new Panels.PanelController(host, menuBars, services);
            using var tray = CreateTray(host);
            using var trayUi = tray != null ? new MenuBar.TrayController(host, menuBars, tray) : null;
            using var dock = new Dock.DockController(host, menuBars, DataDir);
            using var spotlight = new Spotlight.SpotlightController(host, menuBars, dock);
            using var hotkeys = new Switcher.HotkeyController(host);
            hotkeys.LauncherRequested += () => spotlight.Toggle(Spotlight.SpotlightMode.Apps, null);
            using var volumeHud = new Hud.VolumeHudController(host, menuBars, services);
            using var banners = new Hud.BannerController(host, menuBars, services.Notifications, DataDir);
            hotkeys.VolumeKey += volumeHud.OnKey;
            using var mission = new Expose.MissionControlController(host, menuBars, dock);
            using var stage = new Stage.StageManagerController(host, menuBars, dock);
            using var hotCorners = new MenuBar.HotCornerController(host, menuBars);
            using var gallery = args.Contains("--gallery") ? new Dev.GalleryWindow(host) : null;
            host.Run();
        }
        finally
        {
            Restore();
        }
        return 0;
    }

    /// <summary>
    /// Bekçi sürecini başlatır. Ana süreç ani bir çökmeyle (fail-fast, erişim ihlali, zorla sonlandırma)
    /// ölürse finally/UnhandledException çalışmaz; bekçi görev çubuğunu hemen geri getirir.
    /// </summary>
    private static void StartWatchdog()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--watchdog {Environment.ProcessId}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }
        catch (Exception) { } // bekçi yoksa da kabuk çalışır; sonraki açılıştaki işaret kontrolü yedek olarak kalır
    }

    /// <summary>Ana süreç bitene kadar bekler; işaret hâlâ duruyorsa (temiz çıkış olmadı) görev çubuğunu geri getirir.</summary>
    private static int Watchdog(int parentPid)
    {
        try
        {
            using var parent = Process.GetProcessById(parentPid);
            parent.WaitForExit();
        }
        catch (ArgumentException) { } // süreç zaten bitmiş

        // Kabuk çöktüyse kapattığı Windows bildirim balonlarını geri aç (temiz çıkışta işaret zaten silinmiştir).
        Hud.BannerSuppressor.RestoreFromMarker(DataDir);
        var marker = new TaskbarMarker(DataDir);
        // Kabuk kapatılıp hemen yeniden açıldıysa işaret artık yeni kabuğundur: ona dokunma, yoksa görev çubuğu
        // yeni kabuk çalışırken geri gelirdi.
        if (marker.TryReadStale(out var state) && state.BelongsTo(parentPid))
        {
            new TaskbarController().RestoreAll(state.WasAutoHide);
            marker.Clear();
            Services.TrayService.BroadcastTaskbarCreated(); // tepsi penceremiz öldü: simgeler Explorer'a geri eklensin
            RestoreStageWindows(); // Sahne Yöneticisi'nin ekran dışına taşıdığı pencereler
        }
        return 0;
    }

    /// <summary>Sahne Yöneticisi'nin kaydındaki pencereleri eski yerine koyar (çökme sonrası); kaydı siler.</summary>
    private static void RestoreStageWindows()
    {
        try
        {
            var store = new Core.Stage.StageRecordStore(DataDir);
            Stage.WindowMover.RestoreAll(store.Load());
            store.Save([]);
        }
        catch (Exception) { } // geri koyma kabuğu/bekçiyi durdurmamalı
    }

    /// <summary>Çalışan kabuğa komut gönderir (kısayol tuşu yerine; ör. başka bir araçtan Spotlight'ı açmak).</summary>
    private static int SendCommand(int code)
    {
        var host = Windows.Win32.PInvoke.FindWindow(ShellHost.HostClassName, null);
        if (host.IsNull) return 1;
        Windows.Win32.PInvoke.AllowSetForegroundWindow(unchecked((uint)-1)); // ASFW_ANY: kabuk Spotlight'a odak verebilsin
        uint msg = Windows.Win32.PInvoke.RegisterWindowMessage(ShellHost.CommandMessageName);
        return Windows.Win32.PInvoke.PostMessage(host, msg, (nuint)code, 0) ? 0 : 1;
    }

    /// <summary>Tepsi devralma başarısız olursa kabuk tepsisiz çalışır (simgeler Explorer'da kalır).</summary>
    private static Services.TrayService? CreateTray(Hosting.ShellHost host)
    {
        try { return new Services.TrayService(host); }
        catch (Exception e)
        {
            host.LogError(e);
            return null;
        }
    }
}
