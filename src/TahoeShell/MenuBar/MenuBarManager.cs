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

    /// <summary>Çubuklar yıkılmak üzere (açık menüler önce kapanmalı).</summary>
    public event Action? BarsRebuilding;

    /// <summary>Çubuklar yeniden kuruldu (monitör düzeni değişti, Explorer yeniden başladı).</summary>
    public event Action? BarsRebuilt;

    public IReadOnlyList<MenuBarWindow> Bars => _bars;

    public MenuBarManager(ShellHost host)
    {
        _host = host;
        Monitors = new MonitorManager(host);
        Foreground = new ForegroundTracker(host.LogError);
        Monitors.Changed += Rebuild;
        // Explorer yeniden başlayınca AppBar kayıtları kaybolur: çubuklar yeniden kurulur ve yeniden kaydolur.
        host.TaskbarRecreated += Rebuild;
        Rebuild();
    }

    /// <summary>
    /// Zamanlayıcı ve yayın mesajlarından çağrılır; istisna dışarı kaçmaz. Her çubuk ayrı kurulur:
    /// bir monitördeki hata diğerlerini bırakmaz.
    /// </summary>
    private void Rebuild()
    {
        try { BarsRebuilding?.Invoke(); }
        catch (Exception e) { _host.LogError(e); }
        foreach (var bar in _bars)
        {
            try { bar.Dispose(); }
            catch (Exception e) { _host.LogError(e); }
        }
        _bars.Clear();
        foreach (var monitor in Monitors.Monitors)
        {
            try { _bars.Add(new MenuBarWindow(_host, monitor, Foreground)); }
            catch (Exception e) { _host.LogError(e); }
        }
        try { BarsRebuilt?.Invoke(); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Dispose()
    {
        Monitors.Changed -= Rebuild;
        _host.TaskbarRecreated -= Rebuild;
        foreach (var bar in _bars) bar.Dispose();
        _bars.Clear();
        Monitors.Dispose();
        Foreground.Dispose();
    }
}
