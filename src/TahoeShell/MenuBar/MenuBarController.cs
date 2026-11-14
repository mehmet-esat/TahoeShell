using TahoeShell.Core.Menus;
using TahoeShell.Hosting;
using TahoeShell.Menus;
using Windows.Win32.Foundation;

namespace TahoeShell.MenuBar;

/// <summary>
/// Menü çubuğu tıklamalarını açılır menülere bağlar: başlığa tıklayınca menü açılır, aynı başlığa tekrar
/// tıklayınca kapanır; menü açıkken başka başlığın üstüne gelince ya da ←/→ ile o menüye geçilir.
/// </summary>
internal sealed class MenuBarController : IDisposable
{
    private static readonly string[] TitleOrder = ["logo", "app", .. MenuBarWindow.MenuTitles];

    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private MenuBarWindow? _openBar;
    private string? _openId;
    private HWND _target;

    public MenuBarController(ShellHost host, MenuBarManager bars)
    {
        _host = host;
        _bars = bars;
        bars.BarsRebuilding += MenuWindow.CloseAll; // menüler, ait oldukları çubuk yıkılmadan kapanır
        bars.BarsRebuilt += Subscribe;
        MenuWindow.NavigateSibling += OnNavigateSibling;
        Subscribe();
    }

    private void Subscribe()
    {
        MenuWindow.CloseAll();
        foreach (var bar in _bars.Bars)
        {
            bar.ItemClicked -= OnItemClicked;
            bar.ItemHovered -= OnItemHovered;
            bar.ItemClicked += OnItemClicked;
            bar.ItemHovered += OnItemHovered;
        }
    }

    private void OnItemClicked(MenuBarWindow bar, string id, System.Drawing.Point anchor)
    {
        if (MenuWindow.IsOpen && _openBar == bar && _openId == id)
        {
            MenuWindow.CloseAll();
            return;
        }
        if (!MenuWindow.IsOpen) _target = _bars.Foreground.Foreground; // menüden önceki ön plan penceresi
        Open(bar, id, anchor);
    }

    private void OnItemHovered(MenuBarWindow bar, string id)
    {
        if (!MenuWindow.IsOpen || (_openBar == bar && _openId == id)) return;
        if (Array.IndexOf(TitleOrder, id) < 0) return;
        if (bar.TryGetItemAnchor(id, out var anchor)) Open(bar, id, anchor);
    }

    private void OnNavigateSibling(int dir)
    {
        if (_openBar is null || _openId is null) return;
        int i = Array.IndexOf(TitleOrder, _openId);
        for (int k = 0; k < TitleOrder.Length; k++)
        {
            i = (i + dir + TitleOrder.Length) % TitleOrder.Length;
            if (_openBar.TryGetItemAnchor(TitleOrder[i], out var anchor))
            {
                Open(_openBar, TitleOrder[i], anchor);
                return;
            }
        }
    }

    private void Open(MenuBarWindow bar, string id, System.Drawing.Point anchor)
    {
        var items = MenuCommands.For(id, _host, _bars.Foreground.AppDisplayName, _target, Confirm(bar, anchor),
            next => MenuWindow.Show(_host, next, anchor, bar.Monitor, _target));
        if (items is null) return; // ağ, ses, denetim merkezi: PanelController; saat: 2. aşama
        Panels.PanelWindow.CloseAll(restoreFocus: false); // panel ile menü aynı anda açık olmaz
        _openBar?.SetHighlighted(null);
        _openBar = bar;
        _openId = id;
        bar.SetHighlighted(id);
        MenuWindow.Show(_host, items, anchor, bar.Monitor, _target, onClosed: () => OnClosed(bar, id));
    }

    private void OnClosed(MenuBarWindow bar, string id)
    {
        if (_openBar != bar || _openId != id) return; // başka menüye geçildi
        bar.SetHighlighted(null);
        _openBar = null;
        _openId = null;
    }

    private MenuCommands.Confirm Confirm(MenuBarWindow bar, System.Drawing.Point anchor) => (question, confirmText, action) =>
    {
        IReadOnlyList<MenuItem> items =
        [
            new(question, IsHeader: true),
            MenuItem.Separator,
            new(confirmText, action),
            new("Vazgeç", () => { }),
        ];
        MenuWindow.Show(_host, items, anchor, bar.Monitor, _target);
    };

    public void Dispose()
    {
        MenuWindow.NavigateSibling -= OnNavigateSibling;
        _bars.BarsRebuilt -= Subscribe;
        _bars.BarsRebuilding -= MenuWindow.CloseAll;
        MenuWindow.CloseAll();
    }
}
