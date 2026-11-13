using TahoeShell.Core.Tray;
using TahoeShell.Hosting;
using TahoeShell.Services;

namespace TahoeShell.MenuBar;

/// <summary>
/// Tepsi simgelerini etkin monitörün çubuğuna dağıtır (spec: yalnızca etkin çubukta), fare olaylarını uygulamaya
/// iletir, "»" ile gizli simgeleri açar (20 sn sonra kapanır) ve üzerine gelince ipucu baloncuğunu gösterir.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private const int TooltipDelayMs = 600, CollapseMs = 20_000;

    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly TrayService _tray;
    private readonly Windows.System.DispatcherQueueTimer _tipTimer, _collapseTimer;
    private bool _expanded;
    private MenuBarWindow? _active;
    private (MenuBarWindow Bar, string Key)? _tipFor;
    private TrayTooltip? _tooltip;

    public TrayController(ShellHost host, MenuBarManager bars, TrayService tray)
    {
        _host = host;
        _bars = bars;
        _tray = tray;
        var q = Windows.System.DispatcherQueue.GetForCurrentThread();
        _tipTimer = q.CreateTimer();
        _tipTimer.Interval = TimeSpan.FromMilliseconds(TooltipDelayMs);
        _tipTimer.IsRepeating = false;
        _tipTimer.Tick += (_, _) => Guard(ShowTooltip);
        _collapseTimer = q.CreateTimer();
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(CollapseMs);
        _collapseTimer.IsRepeating = false;
        _collapseTimer.Tick += (_, _) => Guard(() => { _expanded = false; Apply(force: true); });

        tray.Changed += OnTrayChanged;
        bars.BarsRebuilding += OnBarsRebuilding;
        bars.BarsRebuilt += Subscribe;
        bars.Foreground.Moved += OnForegroundMoved;
        bars.Foreground.Changed += OnForegroundMoved;
        Subscribe();
    }

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { _host.LogError(e); }
    }

    private void Subscribe()
    {
        _active = null;
        foreach (var bar in _bars.Bars)
        {
            bar.TrayMouse -= OnTrayMouse;
            bar.HoverChanged -= OnHoverChanged;
            bar.ItemClicked -= OnItemClicked;
            bar.TrayMouse += OnTrayMouse;
            bar.HoverChanged += OnHoverChanged;
            bar.ItemClicked += OnItemClicked;
        }
        Apply(force: true);
    }

    private void OnBarsRebuilding()
    {
        HideTooltip();
        _active = null;
    }

    private void OnTrayChanged() => Apply(force: true);

    private void OnForegroundMoved() => Apply(force: false);

    /// <param name="force">false: yalnızca etkin çubuk değiştiyse yeniden dağıt.</param>
    private void Apply(bool force)
    {
        var active = _bars.Bars.FirstOrDefault(b => b.IsActive);
        if (!force && active == _active) return;
        _active = active;
        var (shown, more) = TrayLayout.Arrange(_tray.Icons, _expanded);
        var items = shown.Select(i => (i.Key, i.Icon)).ToList();
        if (!more) _expanded = false;
        foreach (var bar in _bars.Bars)
        {
            if (bar == active) bar.SetTray(items, more, _expanded);
            else bar.SetTray([], false, false);
        }
        if (_tipFor is { } t && (t.Bar != active || !items.Any(i => i.Key == t.Key))) HideTooltip();
    }

    private void OnItemClicked(MenuBarWindow bar, string id, System.Drawing.Point anchor)
    {
        if (id != MenuBarWindow.TrayMoreId) return;
        _expanded = !_expanded;
        if (_expanded) _collapseTimer.Start();
        else _collapseTimer.Stop();
        HideTooltip();
        Apply(force: true);
    }

    private void OnTrayMouse(MenuBarWindow bar, string key, uint msg, System.Drawing.Point anchor)
    {
        HideTooltip();
        var icon = _tray.Icons.FirstOrDefault(i => i.Key == key);
        if (icon is null) return;
        if (_expanded) _collapseTimer.Start(); // kullanılırken kapanmasın (süre baştan)
        _tray.SendMouse(icon, msg, anchor);
    }

    private void OnHoverChanged(MenuBarWindow bar, string? id)
    {
        if (id is not null && id.StartsWith(MenuBarWindow.TrayPrefix))
        {
            var key = id[MenuBarWindow.TrayPrefix.Length..];
            if (_tipFor is { } t && t.Bar == bar && t.Key == key) return;
            HideTooltip();
            _tipFor = (bar, key);
            _tipTimer.Start();
            return;
        }
        HideTooltip();
    }

    private void ShowTooltip()
    {
        if (_tipFor is not { } t || _tooltip is not null) return;
        var icon = _tray.Icons.FirstOrDefault(i => i.Key == t.Key);
        // Sürüm 4 uygulamaları NIF_SHOWTIP vermediyse kendi açılır penceresini gösterir.
        if (icon is null || icon.Tip.Length == 0 || (icon.Version >= 4 && !icon.ShowTip)) return;
        if (!t.Bar.TryGetItemCenterBottom(MenuBarWindow.TrayPrefix + t.Key, out var anchor)) return;
        var m = t.Bar.Monitor.Bounds;
        _tooltip = new TrayTooltip(_host, icon.Tip, anchor,
            new Windows.Win32.Foundation.RECT { left = m.Left, top = m.Top, right = m.Right, bottom = m.Bottom });
    }

    private void HideTooltip()
    {
        _tipTimer.Stop();
        _tipFor = null;
        _tooltip?.Dispose();
        _tooltip = null;
    }

    public void Dispose()
    {
        HideTooltip();
        _collapseTimer.Stop();
        _tray.Changed -= OnTrayChanged;
        _bars.BarsRebuilding -= OnBarsRebuilding;
        _bars.BarsRebuilt -= Subscribe;
        _bars.Foreground.Moved -= OnForegroundMoved;
        _bars.Foreground.Changed -= OnForegroundMoved;
        foreach (var bar in _bars.Bars)
        {
            bar.TrayMouse -= OnTrayMouse;
            bar.HoverChanged -= OnHoverChanged;
            bar.ItemClicked -= OnItemClicked;
            bar.SetTray([], false, false);
        }
    }
}
