#if DEBUG
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Panels;
using TahoeShell.Services;

namespace TahoeShell.Dev;

/// <summary>
/// Telefon panelini ya da bildirim merkezini, kabuğun kalanını (çubuk, dock, görev çubuğu) başlatmadan açar; çalışan
/// kabuğun yanında denenebilir. <c>TahoeShell.exe --phone panel|pair|cc|notifications|banners|banners-light|live</c>. Ayarlar ayrı bir geçici klasörde.
/// <c>banners</c> uydurma bildirimler ve bir arama gösterir; Windows'un bildirim ayarlarına dokunmaz;
/// <c>live</c> bağlı telefonunkileri gösterir.
/// </summary>
internal static class PhoneTrial
{
    public static int Run(string view, string dataDir)
    {
        using var host = new ShellHost(Path.Combine(Path.GetTempPath(), "TahoeShell.PhoneTrial"));
        using var services = new SystemServices(host);
        using var monitors = new MonitorManager(host);
        var monitor = monitors.Monitors.First(m => m.IsPrimary);
        if (view.StartsWith("banners", StringComparison.Ordinal))
        {
            if (view.StartsWith("banners-light", StringComparison.Ordinal)) host.UseTheme(Core.Theming.ThemeMode.Light);
            host.After(TimeSpan.FromMilliseconds(300), () => Banners(host, monitor, view));
            host.Run();
            return 0;
        }
        _ = services.Phone.Installed;
        if (view == "live")
        {
            Hud.BannerWindow? window = null;
            Hud.BannerWindow Window()
            {
                if (window != null) return window;
                var w = window = new Hud.BannerWindow(host, monitor, monitor.Bounds.Top + 40);
                w.Closed += () => window = null;
                return w;
            }
            services.Notifications.PhoneArrived += n => Window().Show(n, () => { });
            services.Notifications.Changed += () => window?.FillIcons(services.Notifications.Items);
            using var phone = new Hud.PhoneBanners(host, services.Phone, () => window, Window);
            host.Run();
            return 0;
        }
        _ = services.Notifications;
        host.After(TimeSpan.FromMilliseconds(1500), () =>
        {
            if (view == "pair") services.Phone.Pair();
            var place = new PanelPlacement(monitor, monitor.Bounds.Right - 100, monitor.Bounds.Top + 40, Windows.Win32.PInvoke.GetForegroundWindow());
            switch (view)
            {
                case "cc": new ControlCenter.ControlCenterWindow(host, place, services).ShowView(CcView.Phone); break;
                case "notifications": _ = new NotificationCenterWindow(host, place, services.Notifications); break;
                default: PanelWindow.Open(host, place, ctx => new PhonePanel(host, services.Phone, ctx)); break;
            }
        });
        host.Run();
        return 0;
    }

    /// <summary>"banners:klasör" ise simgeler oradan: 1.png, 2.png, 3.png.</summary>
    private static void Banners(ShellHost host, MonitorInfo monitor, string view)
    {
        string icons = view.Contains(':') ? view[(view.IndexOf(':') + 1)..] : "";
        byte[]? Icon(int n) => File.Exists(Path.Combine(icons, n + ".png")) ? File.ReadAllBytes(Path.Combine(icons, n + ".png")) : null;
        var window = new Hud.BannerWindow(host, monitor, monitor.Bounds.Top + 40);
        void Show(string app, string title, string text, int icon, bool urgent = false) =>
            window.Show(new NotificationItem(0, app, null, title, text, DateTimeOffset.Now, Icon(icon)) { PhoneKey = app, Urgent = urgent }, () => { });
        Show("Sağlık", "Hareket hedefi tamamlandı", "Hareket halkanı kapattın, üstelik henüz öğlen bile olmadı. Böyle devam et.", 1);
        host.After(TimeSpan.FromMilliseconds(500), () => Show("Takvim", "Ekip toplantısı", "Bugün 10.00", 2, urgent: true));
        host.After(TimeSpan.FromMilliseconds(1000), () => Show("Mesajlar", "Ayşe Yılmaz", "Akşam geliyor musun?", 3));
        host.After(TimeSpan.FromMilliseconds(1500), () => Show("Mesajlar", "Ayşe Yılmaz", "Yer ayırtıyorum.", 3));
        void Call(string name, string text) => window.Show(
            new Core.Phone.PhoneCall("c", "Telefon", name, text, true, true),
            _ => host.After(TimeSpan.FromMilliseconds(400), () => window.EndCall("c")));
        host.After(TimeSpan.FromMilliseconds(2000), () => Call("0555 010 01 90", "Gelen arama"));
        host.After(TimeSpan.FromMilliseconds(3000), () => Call("Mehmet Demir", "0555 010 01 90")); // ad sonradan gelir
        host.After(TimeSpan.FromSeconds(8), () => window.EndCall("c"));
        host.After(TimeSpan.FromSeconds(10), () => Environment.Exit(0));
    }
}
#endif
