using TahoeShell.Hosting;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace TahoeShell.MenuBar;

/// <summary>Bir monitörün üstündeki şeffaf menü çubuğu (spec 7.3).</summary>
internal class MenuBarWindow : SurfaceWindow
{
    public const float HeightDip = 28;
    private const uint AppBarCallback = PInvoke.WM_USER + 1;

    protected AppBar AppBar { get; }
    public MonitorInfo Monitor { get; }

    public MenuBarWindow(ShellHost host, MonitorInfo monitor)
        : base(host, new RECT
        {
            left = monitor.Bounds.Left, top = monitor.Bounds.Top, right = monitor.Bounds.Right,
            bottom = monitor.Bounds.Top + (int)MathF.Round(HeightDip * monitor.Scale),
        })
    {
        Monitor = monitor;
        AppBar = new AppBar(Handle, AppBarCallback);
        AppBar.PositionChanged += SetBounds;
        SetBounds(AppBar.Reserve(monitor.Bounds, HeightPx));
        Show();
    }

    protected int HeightPx => (int)MathF.Round(HeightDip * Scale);

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        if (msg == AppBarCallback)
        {
            handled = true;
            AppBar.HandleCallback(w, l);
            return 0;
        }
        handled = false;
        return 0;
    }

    protected override void OnDpiChanged(float scale)
    {
        if (AppBar.IsRegistered) SetBounds(AppBar.Reserve(Monitor.Bounds, HeightPx));
    }

    public override void Dispose()
    {
        AppBar.Dispose();
        base.Dispose();
    }
}
