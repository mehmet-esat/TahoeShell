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
        Monitors.Changed += RebuildChanged;
        // Explorer yeniden başlayınca AppBar kayıtları kaybolur: çubuklar yeniden kurulur ve yeniden kaydolur.
        host.TaskbarRecreated += RebuildAll;
        RebuildAll();
    }

    private void RebuildAll() => Rebuild(keepUnchanged: false);

    /// <summary>
    /// Yalnızca değişen monitörlerin çubukları yeniden kurulur: oyun 1. monitörün çözünürlüğünü değiştirince 2.
    /// monitörün çubuğu da yeniden kaydoluyordu; Explorer tam ekran kipindeyken ayrılan yeri uygulamadığı için o
    /// monitördeki pencereler menü çubuğunun altına uzanıyordu (gerçek oyunda tanı günlüğünde görüldü 2026-11-19).
    /// </summary>
    private void RebuildChanged() => Rebuild(keepUnchanged: true);

    /// <summary>
    /// Zamanlayıcı ve yayın mesajlarından çağrılır; istisna dışarı kaçmaz. Her çubuk ayrı kurulur:
    /// bir monitördeki hata diğerlerini bırakmaz.
    /// </summary>
    private void Rebuild(bool keepUnchanged)
    {
        Hosting.FsTrace.Write($"çubuklar yeniden kuruluyor (değişmeyenler kalır={keepUnchanged})");
        try { BarsRebuilding?.Invoke(); }
        catch (Exception e) { _host.LogError(e); }
        // Önce listeden çıkar, sonra kapat: pencere kapatılırken gönderilen iletiler (tepsi simgesi bildirimleri)
        // işlenir ve Bars'ı dolaşan kod kapatılmış çubuğa yazıp ObjectDisposedException atıyordu (error.log).
        var old = _bars.ToList();
        var kept = keepUnchanged ? old.Where(b => Monitors.Monitors.Contains(b.Monitor)).ToList() : [];
        _bars.Clear();
        foreach (var bar in old.Except(kept))
        {
            try { bar.Dispose(); }
            catch (Exception e) { _host.LogError(e); }
        }
        foreach (var monitor in Monitors.Monitors)
        {
            if (kept.FirstOrDefault(b => b.Monitor == monitor) is { } same) { _bars.Add(same); continue; }
            try { _bars.Add(new MenuBarWindow(_host, monitor, Foreground)); }
            catch (Exception e) { _host.LogError(e); }
        }
        try { BarsRebuilt?.Invoke(); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Dispose()
    {
        Monitors.Changed -= RebuildChanged;
        _host.TaskbarRecreated -= RebuildAll;
        foreach (var bar in _bars) bar.Dispose();
        _bars.Clear();
        Monitors.Dispose();
        Foreground.Dispose();
    }
}
