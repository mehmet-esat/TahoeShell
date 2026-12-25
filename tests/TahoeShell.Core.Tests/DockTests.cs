using TahoeShell.Core.Dock;

namespace TahoeShell.Core.Tests;

public class DockTests
{
    [Fact]
    public void Magnify_is_max_at_cursor_and_one_outside_range()
    {
        Assert.Equal(1.75f, DockMagnify.Scale(0, 150, 1.75f), 3);
        Assert.Equal(1f, DockMagnify.Scale(150, 150, 1.75f), 3);
        Assert.Equal(1f, DockMagnify.Scale(400, 150, 1.75f), 3);
        float half = DockMagnify.Scale(75, 150, 1.75f);
        Assert.Equal(1.375f, half, 3); // kosinüs: yarı mesafede yarı büyüme
    }

    [Fact]
    public void Rest_layout_is_icons_gaps_and_padding()
    {
        var r = DockLayout.Arrange([false, false, true, false], mouseX: null, magnify: true);
        float expected = 2 * DockMetrics.PadX + 3 * DockMetrics.Icon + DockMetrics.Separator + 3 * DockMetrics.Gap;
        Assert.Equal(expected, r.Width, 3);
        Assert.Equal(DockMetrics.PadX, r.Slots[0].X, 3);
        Assert.All(r.Slots.Where((_, i) => i != 2), s => Assert.Equal(DockMetrics.Icon, s.Size, 3));
        Assert.Equal(DockMetrics.Separator, r.Slots[2].Size, 3);
    }

    [Fact]
    public void Hover_grows_icon_under_cursor_and_widens_dock()
    {
        var rest = DockLayout.Arrange([false, false, false], null, true);
        float center1 = rest.Slots[1].X + DockMetrics.Icon / 2;
        var hover = DockLayout.Arrange([false, false, false], center1, true);
        Assert.Equal(DockMetrics.Icon * DockMetrics.MaxScale, hover.Slots[1].Size, 2);
        Assert.True(hover.Slots[0].Size > DockMetrics.Icon);
        Assert.True(hover.Width > rest.Width);
        var off = DockLayout.Arrange([false, false, false], center1, magnify: false);
        Assert.Equal(rest.Width, off.Width, 3);
    }

    [Fact]
    public void Ids_are_lowercase_file_names_or_uris()
    {
        Assert.Equal("chrome.exe", DockItems.IdFor(@"C:\Program Files\Google\Chrome\Application\Chrome.exe"));
        Assert.Equal("discord.exe", DockItems.IdFor("Discord.exe"));
        Assert.Equal("ms-settings:", DockItems.IdFor("ms-settings:"));
        Assert.True(DockItems.IsUri("ms-settings:"));
        Assert.False(DockItems.IsUri(@"C:\x\a.exe"));
    }

    [Fact]
    public void Merge_puts_pinned_first_then_running_unpinned_in_order()
    {
        var items = DockItems.Merge(["explorer.exe", @"C:\Apps\Code.exe", "steam.exe"], ["notepad.exe", "code.exe", "notepad.exe", "zoom.exe"]);
        Assert.Equal(["explorer.exe", "code.exe", "steam.exe", "notepad.exe", "zoom.exe"], items.Select(i => i.Id));
        Assert.Equal([true, true, true, false, false], items.Select(i => i.Pinned));
        Assert.Equal([false, true, false, true, true], items.Select(i => i.Running));
    }

    [Fact]
    public void Pin_unpin_and_move()
    {
        List<string> p = ["a.exe", "b.exe", "c.exe"];
        Assert.Equal(["a.exe", "b.exe", "c.exe", "d.exe"], DockItems.Pin(p, "d.exe"));
        Assert.Equal(["a.exe", "b.exe", "c.exe"], DockItems.Pin(p, "B.EXE")); // zaten var
        Assert.Equal(["a.exe", "c.exe"], DockItems.Unpin(p, "b.exe"));
        Assert.Equal(["a.exe", "c.exe"], DockItems.Unpin([@"C:\x\a.exe", "b.exe", "c.exe"], "b.exe").Select(DockItems.IdFor));
        Assert.Equal(["b.exe", "c.exe", "a.exe"], DockItems.Move(p, "a.exe", 2));
        Assert.Equal(["c.exe", "a.exe", "b.exe"], DockItems.Move(p, "c.exe", 0));
        Assert.Equal(["a.exe", "b.exe", "c.exe"], DockItems.Move(p, "c.exe", 9)); // sona sıkıştırılır
        Assert.Equal(["a.exe", "d.exe", "b.exe", "c.exe"], DockItems.Move(p, "d.exe", 1)); // sabitlenmemiş: araya sabitlenir
    }

    [Fact]
    public void Icon_name_candidates()
    {
        Assert.Equal(["chrome.png", "chrome.ico"], DockIconNames.Candidates("chrome.exe"));
        Assert.Equal(["ms-settings.png", "ms-settings.ico", "systemsettings.png", "systemsettings.ico"], DockIconNames.Candidates("ms-settings:"));
        Assert.EndsWith(@"ImmersiveControlPanel\SystemSettings.exe", DockIconNames.UriIconSource("ms-settings:"));
        Assert.Null(DockIconNames.UriIconSource("chrome.exe"));
    }

    [Theory]
    [InlineData(true, false, false, false, false, false, 5, "Chrome_WidgetWin_1", true)]
    [InlineData(false, false, false, false, false, false, 5, "X", false)]   // görünmez
    [InlineData(true, true, false, false, false, false, 5, "X", false)]     // sahipli (iletişim kutusu)
    [InlineData(true, true, false, true, false, false, 5, "X", true)]       // sahipli ama WS_EX_APPWINDOW
    [InlineData(true, false, true, false, false, false, 5, "X", false)]     // araç penceresi
    [InlineData(true, false, false, false, true, false, 5, "X", false)]     // gizlenmiş (cloaked)
    [InlineData(true, false, false, false, false, true, 5, "X", false)]     // WS_EX_NOACTIVATE
    [InlineData(true, false, false, false, false, false, 0, "X", false)]    // başlıksız
    [InlineData(true, false, false, false, false, false, 5, "Progman", false)]
    public void App_window_rule(bool visible, bool owned, bool tool, bool appWindow, bool cloaked, bool noActivate, int title, string cls, bool expected) =>
        Assert.Equal(expected, AppWindowRule.IsAppWindow(visible, owned, tool, appWindow, cloaked, noActivate, title, cls));

    [Fact]
    public void Edge_dwell_moves_after_400ms_on_other_monitor_only()
    {
        var d = new DockEdgeDwell();
        Assert.Null(d.Update(monitor: 2, atBottomEdge: true, nowMs: 0, dockMonitor: 1));
        Assert.Null(d.Update(2, true, 300, 1));
        Assert.Equal(2, d.Update(2, true, 450, 1));
        Assert.Null(d.Update(2, true, 900, 2));            // zaten orada
        Assert.Null(d.Update(1, true, 1000, 2));
        Assert.Null(d.Update(1, false, 1200, 2));           // kenardan ayrıldı: sayaç sıfırlandı
        Assert.Null(d.Update(1, true, 1300, 2));
        Assert.Equal(1, d.Update(1, true, 1750, 2));
    }
}

public class KnownAppsTests
{
    [Fact]
    public void Helper_processes_map_to_their_app()
    {
        Assert.Equal("steam.exe", KnownApps.CanonicalId("steamwebhelper.exe"));
        Assert.Equal("chrome.exe", KnownApps.CanonicalId("chrome.exe"));
    }

    [Fact]
    public void Discord_launches_through_updater_with_icon()
    {
        var d = KnownApps.For("discord.exe")!;
        Assert.EndsWith(@"Discord\Update.exe", d.LaunchPath);
        Assert.Equal("--processStart Discord.exe", d.LaunchArgs);
        Assert.EndsWith(@"Discord\app.ico", d.IconPath);
        Assert.DoesNotContain('%', d.LaunchPath);
    }

    [Fact]
    public void Default_pins_have_candidate_paths()
    {
        foreach (var id in new[] { "explorer.exe", "chrome.exe", "steam.exe", "code.exe" })
            Assert.NotEmpty(KnownApps.For(id)!.Paths);
        Assert.Null(KnownApps.For("notepad.exe"));
    }

    [Theory]
    [InlineData(@"C:\Program Files\WindowsApps\Claude_20.3155.1.0_x64__pzs8sxrjxfjjc\app\claude.exe", "Claude_pzs8sxrjxfjjc", @"app\claude.exe")]
    [InlineData(@"D:\windowsapps\TradingView.Desktop_3.5.1.8500_x64__n534cwy3pjxzj\TradingView.exe", "TradingView.Desktop_n534cwy3pjxzj", "TradingView.exe")]
    public void Store_path_splits_into_family_and_relative_exe(string path, string family, string relative)
    {
        // Sürüm numarası her güncellemede değişir: kalıcı olan aile adı ve paket içindeki yol.
        Assert.Equal(new StorePath(family, relative), StorePath.Parse(path));
    }

    [Theory]
    [InlineData(@"C:\Users\x\.local\bin\claude.exe")]
    [InlineData(@"C:\Users\x\AppData\Local\Microsoft\WindowsApps\python.exe")]
    [InlineData(@"C:\Program Files\WindowsApps\Claude_20.3155.1.0_x64__pzs8sxrjxfjjc")]
    [InlineData("claude.exe")]
    public void Other_paths_are_not_store_paths(string path) => Assert.Null(StorePath.Parse(path));
}
