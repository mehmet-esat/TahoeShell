using TahoeShell.Hosting;
using TahoeShell.Monitors;

namespace TahoeShell.MenuBar;

/// <summary>Her monitöre bir menü çubuğu; monitör düzeni değişince hepsini yeniden kurar.</summary>
internal sealed class MenuBarManager : IDisposable
{
    private readonly ShellHost _host;
    private readonly List<MenuBarWindow> _bars = [];

    public MonitorManager Monitors { get; }
    public ForegroundTracker Foreground { get; }

    /// <summary>Çubuklar yeniden kuruldu (monitör düzeni değişti).</summary>
    public event Action? BarsRebuilt;

    public IReadOnlyList<MenuBarWindow> Bars => _bars;

    public MenuBarManager(ShellHost host)
    {
        _host = host;
        Monitors = new MonitorManager(host);
        Foreground = new ForegroundTracker();
        Monitors.Changed += Rebuild;
        Rebuild();
    }

    private void Rebuild()
    {
        foreach (var bar in _bars) bar.Dispose();
        _bars.Clear();
        foreach (var monitor in Monitors.Monitors) _bars.Add(new MenuBarWindow(_host, monitor, Foreground));
        BarsRebuilt?.Invoke();
    }

    public void Dispose()
    {
        Monitors.Changed -= Rebuild;
        foreach (var bar in _bars) bar.Dispose();
        _bars.Clear();
        Monitors.Dispose();
        Foreground.Dispose();
    }
}
