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
        return 0;
    }
}
