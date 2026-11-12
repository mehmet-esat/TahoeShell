using TahoeShell.Core.Menus;

namespace TahoeShell.Core.Tests;

public class MenuNavigatorTests
{
    private static List<MenuItem> Items(List<string> log) =>
    [
        new("Açık pencereler", IsHeader: true),
        new("Bir", () => log.Add("Bir")),
        MenuItem.Separator,
        new("Kapalı", () => log.Add("Kapalı"), IsEnabled: false),
        new("İki", () => log.Add("İki")),
        new("Üç", () => log.Add("Üç")),
    ];

    [Fact]
    public void Starts_with_nothing_selected() =>
        Assert.Equal(-1, new MenuNavigator(Items([])).Selected);

    [Fact]
    public void Down_skips_header_separator_and_disabled()
    {
        var n = new MenuNavigator(Items([]));
        n.Down(); Assert.Equal(1, n.Selected);
        n.Down(); Assert.Equal(4, n.Selected);
        n.Down(); Assert.Equal(5, n.Selected);
    }

    [Fact]
    public void Up_from_none_selects_last()
    {
        var n = new MenuNavigator(Items([]));
        n.Up();
        Assert.Equal(5, n.Selected);
    }

    [Fact]
    public void Wraps_at_ends()
    {
        var n = new MenuNavigator(Items([]));
        n.End(); n.Down(); Assert.Equal(1, n.Selected);
        n.Up(); Assert.Equal(5, n.Selected);
    }

    [Fact]
    public void Home_and_end()
    {
        var n = new MenuNavigator(Items([]));
        n.End(); Assert.Equal(5, n.Selected);
        n.Home(); Assert.Equal(1, n.Selected);
    }

    [Fact]
    public void Activate_invokes_selected()
    {
        var log = new List<string>();
        var n = new MenuNavigator(Items(log));
        n.Down(); n.Down();
        Assert.True(n.Activate());
        Assert.Equal(["İki"], log);
    }

    [Fact]
    public void Activate_with_none_selected_returns_false() =>
        Assert.False(new MenuNavigator(Items([])).Activate());

    [Fact]
    public void Hover_on_separator_or_disabled_keeps_selection()
    {
        var n = new MenuNavigator(Items([]));
        n.HoverAt(4); Assert.Equal(4, n.Selected);
        n.HoverAt(2); Assert.Equal(4, n.Selected);
        n.HoverAt(3); Assert.Equal(4, n.Selected);
        n.HoverAt(99); Assert.Equal(4, n.Selected);
    }

    [Fact]
    public void Menu_with_no_selectable_items_never_selects()
    {
        var n = new MenuNavigator([MenuItem.Separator, new("Başlık", IsHeader: true)]);
        n.Down(); n.Up(); n.Home(); n.End();
        Assert.Equal(-1, n.Selected);
        Assert.False(n.Activate());
    }
}
