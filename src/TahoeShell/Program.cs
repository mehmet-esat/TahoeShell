using TahoeShell.Core.Taskbar;
using TahoeShell.Hosting;
using TahoeShell.Taskbar;

namespace TahoeShell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--spike")
        {
            if (args.Length > 1) Spike.SpikeWindow.Mode = args[1];
            if (args.Length > 2) { Spike.SpikeWindow.Vivid = true; Spike.SpikeWindow.Saturation = float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture); }
            if (args.Length > 3) Spike.SpikeWindow.Brightness = float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
            return Spike.SpikeWindow.Run();
        }

        // Tek kopya: ikinci kopya hiçbir şeye dokunmadan çıkar (özgün görev çubuğu durumu bozulmasın).
        using var single = new Mutex(initiallyOwned: true, @"Local\TahoeShell.Single", out bool isFirst);
        if (!isFirst) return 0;

        string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TahoeShell");
        var marker = new TaskbarMarker(dataDir);
        var taskbar = new TaskbarController();

        // Önceki süreç çöktüyse önce görev çubuğunu geri getir.
        if (marker.TryReadStale(out _)) taskbar.RestoreAll();

        TaskbarOriginalState original = taskbar.ReadCurrent();
        marker.Write(original);
        taskbar.HideAll();

        int restored = 0;
        void Restore()
        {
            if (Interlocked.Exchange(ref restored, 1) != 0) return;
            taskbar.RestoreAll();
            marker.Clear();
        }
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Restore();

        try
        {
            using var host = new ShellHost(dataDir);
            host.TaskbarRecreated += taskbar.HideAll;
            host.Exiting += Restore;
            host.Run();
        }
        finally
        {
            Restore();
        }
        return 0;
    }
}
