#if DEBUG
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Panels;
using TahoeShell.Services;

namespace TahoeShell.Dev;

/// <summary>
/// Telefon panelini ya da bildirim merkezini, kabuğun kalanını (çubuk, dock, görev çubuğu) başlatmadan açar; çalışan
/// kabuğun yanında denenebilir. <c>TahoeShell.exe --phone panel|pair|cc|notifications</c>. Ayarlar ayrı bir geçici klasörde.
/// </summary>
internal static class PhoneTrial
{
    public static int Run(string view, string dataDir)
    {
        using var host = new ShellHost(Path.Combine(Path.GetTempPath(), "TahoeShell.PhoneTrial"));
        using var services = new SystemServices(host);
        using var monitors = new MonitorManager(host);
        var monitor = monitors.Monitors.First(m => m.IsPrimary);
        _ = services.Phone.Installed;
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
}
#endif
