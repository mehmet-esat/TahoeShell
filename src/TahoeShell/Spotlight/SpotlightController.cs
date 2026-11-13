using System.Runtime.InteropServices;
using TahoeShell.Dock;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace TahoeShell.Spotlight;

/// <summary>
/// Spotlight'ı açar/kapatır: Alt+Boşluk (macOS'taki Cmd+Boşluk'un Windows karşılığı; Windows'un pencere menüsü
/// kısayolunu devralır), menü çubuğundaki büyüteç ve dock'taki Uygulamalar öğesi. Fare hangi monitördeyse orada açılır.
/// Açıkken aynı yoldan tekrar çağırmak kapatır.
/// </summary>
internal sealed partial class SpotlightController : IDisposable
{
    private const uint VK_SPACE = 0x20;

    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly DockIcons _icons;
    private readonly AppCatalog _apps;
    private readonly FileIndex _files;
    private SpotlightWindow? _window;
    private MenuBarWindow? _highlightBar;

    public SpotlightController(ShellHost host, MenuBarManager bars, DockController dock)
    {
        _host = host;
        _bars = bars;
        _icons = dock.Icons;
        _apps = new AppCatalog(host, _icons);
        _files = new FileIndex(host);
        host.RegisterHotKey(HOT_KEY_MODIFIERS.MOD_ALT, VK_SPACE, () => Toggle(SpotlightMode.All, null));
        dock.AppsRequested += () => Toggle(SpotlightMode.Apps, null);
        host.CommandReceived += code =>
        {
            if (code == 1) Toggle(SpotlightMode.All, null);
            else if (code == 2) Toggle(SpotlightMode.Apps, null);
        };
        bars.BarsRebuilt += Subscribe;
        Subscribe();
    }

    private void Subscribe()
    {
        foreach (var bar in _bars.Bars)
        {
            bar.ItemClicked -= OnItemClicked;
            bar.ItemClicked += OnItemClicked;
        }
    }

    private void OnItemClicked(MenuBarWindow bar, string id, System.Drawing.Point anchor)
    {
        if (id == "spotlight") Toggle(SpotlightMode.All, bar);
    }

    public void Toggle(SpotlightMode mode, MenuBarWindow? bar)
    {
        if (_window is { IsClosed: false })
        {
            _window.Close(restoreFocus: true);
            return;
        }
        Menus.MenuWindow.CloseAll();
        Panels.PanelWindow.CloseAll(restoreFocus: false);
        var monitor = bar?.Monitor ?? MonitorUnderCursor();
        if (monitor is null) return;
        var previous = _bars.Foreground.Foreground;
        var w = new SpotlightWindow(_host, monitor, _apps, _files, _icons, mode, previous);
        if (w.IsClosed) return;
        _window = w;
        var hb = bar ?? _bars.Bars.FirstOrDefault(b => b.Monitor.Handle == monitor.Handle);
        hb?.SetHighlighted("spotlight");
        _highlightBar = hb;
        w.Closed += () =>
        {
            if (_window != w) return;
            _window = null;
            _highlightBar?.SetHighlighted(null);
            _highlightBar = null;
        };
    }

    private unsafe MonitorInfo? MonitorUnderCursor()
    {
        POINT pt;
        GetCursorPos(&pt);
        nint h = MonitorFromPoint(pt, 2);
        return _bars.Monitors.Monitors.FirstOrDefault(m => m.Handle == h)
            ?? _bars.Monitors.Monitors.FirstOrDefault(m => m.IsPrimary);
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static unsafe partial bool GetCursorPos(POINT* p);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromPoint(POINT pt, uint flags);

    public void Dispose()
    {
        _window?.Close(restoreFocus: false);
        _apps.Dispose();
    }
}
