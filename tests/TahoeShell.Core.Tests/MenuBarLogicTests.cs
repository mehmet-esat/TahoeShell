using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Tests;

public class MenuBarLogicTests
{
    [Fact]
    public void Clock_matches_taslak() =>
        Assert.Equal("Per 12 Kas 00:33", ClockFormat.Format(new DateTime(2026, 11, 12, 0, 33, 0)));

    [Fact]
    public void Clock_uses_turkish_names_regardless_of_thread_culture()
    {
        var old = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Assert.Equal("Cmt 1 Ağu 09:05", ClockFormat.Format(new DateTime(2026, 8, 1, 9, 5, 0)));
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(0.9, TextTone.Dark)]
    [InlineData(0.6, TextTone.Dark)]
    [InlineData(0.59, TextTone.Light)]
    [InlineData(0.05, TextTone.Light)]
    public void Tone_threshold(double lum, TextTone expected) => Assert.Equal(expected, TextToneRule.For(lum));

    [Fact]
    public void Unreadable_wallpaper_defaults_to_white() =>
        Assert.Equal(TextTone.Light, TextToneRule.ForOrDefault(null));

    [Fact]
    public void Luminance_of_white_black_and_mid_gray()
    {
        Assert.Equal(1.0, TextToneRule.RelativeLuminance([255, 255, 255, 255]), 3);
        Assert.Equal(0.0, TextToneRule.RelativeLuminance([0, 0, 0, 255]), 3);
        Assert.Equal(0.2159, TextToneRule.RelativeLuminance([128, 128, 128, 255]), 3); // sRGB 128 → doğrusal 0,2159
    }

    [Fact]
    public void Luminance_averages_pixels_bgra_order()
    {
        // 1 saf mavi (BGRA: 255,0,0) + 1 saf kırmızı (0,0,255)
        double l = TextToneRule.RelativeLuminance([255, 0, 0, 255, 0, 0, 255, 255]);
        Assert.Equal((0.0722 + 0.2126) / 2, l, 4);
    }

    [Fact]
    public void Layout_hides_rightmost_menus_first_and_never_logo_or_app()
    {
        var left = new BarItem[] { new("logo", 15), new("app", 60), new("Dosya", 40), new("Düzen", 40), new("Yardım", 45) };
        var right = new BarItem[] { new("clock", 110) };
        var r = MenuBarLayout.Arrange(left, right, 330);
        Assert.Contains("Yardım", r.Hidden);
        Assert.Contains("Düzen", r.Hidden);
        Assert.DoesNotContain("Dosya", r.Hidden);
        Assert.DoesNotContain("logo", r.Hidden);
        Assert.DoesNotContain("app", r.Hidden);
    }

    [Fact]
    public void Layout_positions_left_and_right_items()
    {
        var r = MenuBarLayout.Arrange([new("logo", 15), new("app", 60)], [new("a", 20), new("clock", 110)], 1000);
        Assert.Equal(16, r.X["logo"], 3);
        Assert.Equal(16 + 15 + 17, r.X["app"], 3);
        Assert.Equal(1000 - 16 - 110, r.X["clock"], 3);
        Assert.Equal(1000 - 16 - 110 - 15 - 20, r.X["a"], 3);
        Assert.Empty(r.Hidden);
    }

    [Theory]
    [InlineData(@"C:\Windows\explorer.exe", null, "Gezgin")]
    [InlineData(@"C:\Windows\EXPLORER.EXE", "Windows Gezgini", "Gezgin")]
    [InlineData(@"C:\x\chrome.exe", "Google Chrome", "Google Chrome")]
    [InlineData(@"C:\x\steam.exe", "", "Steam")]
    [InlineData(@"C:\x\steam.exe", "   ", "Steam")]
    [InlineData(@"C:\x\ıslak.exe", null, "Islak")]
    [InlineData(@"C:\x\iyi.exe", null, "İyi")]
    public void App_name(string path, string? desc, string expected) =>
        Assert.Equal(expected, AppName.Display(path, desc));

    [Theory]
    [InlineData("Ayarlar", "Ayarlar")]
    [InlineData("", "Uygulama")]
    [InlineData(null, "Uygulama")]
    [InlineData("Belge1 - Fotoğraflar", "Fotoğraflar")]
    [InlineData("Çok uzun bir Mağaza uygulaması başlığı burada devam ediyor", "Çok uzun bir Mağaza uygulaması…")]
    public void Uwp_frame_host_uses_window_title(string? title, string expected) =>
        Assert.Equal(expected, AppName.Display(@"C:\Windows\System32\ApplicationFrameHost.exe", "Application Frame Host", title));

    [Fact]
    public void Description_that_is_just_a_file_name_is_ignored() =>
        Assert.Equal("Notepad", AppName.Display(@"C:\Program Files\WindowsApps\Microsoft.WindowsNotepad\Notepad\Notepad.exe", "Notepad.exe"));

    [Fact]
    public void Window_title_is_ignored_for_normal_apps() =>
        Assert.Equal("Google Chrome", AppName.Display(@"C:\x\chrome.exe", "Google Chrome", "GitHub — Chrome"));

    [Fact]
    public void Maximized_window_covering_monitor_is_not_fullscreen()
    {
        // Çubuk yer bırakınca büyütülmüş pencereler monitörü kaplar; tam ekran sanılırsa çubuk hiç geri gelmez.
        var mon = new Rect(0, 0, 2560, 1440);
        Assert.False(FullscreenRule.IsFullscreen(new(-8, -8, 2568, 1448), mon, false, isMaximized: true));
        // Büyütülmüşken F11 (Electron/Chrome): büyütülmüş bayrağı kalır ama tam monitör boyutu → tam ekran.
        Assert.True(FullscreenRule.IsFullscreen(new(0, 0, 2560, 1440), mon, false, isMaximized: true));
    }

    [Fact]
    public void Fullscreen_rule()
    {
        var mon = new Rect(0, 0, 2560, 1440);
        Assert.True(FullscreenRule.IsFullscreen(new(0, 0, 2560, 1440), mon, false));
        Assert.True(FullscreenRule.IsFullscreen(new(-8, -8, 2568, 1448), mon, false)); // kenarlık taşması
        Assert.False(FullscreenRule.IsFullscreen(new(0, 0, 2560, 1440), mon, true));   // masaüstü
        Assert.False(FullscreenRule.IsFullscreen(new(0, 28, 2560, 1440), mon, false)); // büyütülmüş
        // Monitörü kaplayan ama kenarlıklı (boyutlandırılabilir), büyütülmemiş uygulama penceresi tam ekran değil.
        Assert.False(FullscreenRule.IsFullscreen(new(-8, 0, 2568, 1448), mon, false, isMaximized: false, isResizable: true));
        Assert.True(FullscreenRule.IsFullscreen(new(0, 0, 2560, 1440), mon, false, isMaximized: false, isResizable: false));
    }

    [Fact]
    public void Fullscreen_decision_by_window_kind()
    {
        var mon = new Rect(0, 0, 2560, 1440);
        var full = new Rect(0, 0, 2560, 1440);
        // Kendi pencerelerimiz (Spotlight, Mission Control): karar yok, durum korunur.
        Assert.Null(FullscreenRule.Decide(WindowKind.Own, full, mon, false, visible: true, minimized: false));
        // Masaüstü (WorkerW/Progman, duvar kağıdı programları) monitörü kaplasa da tam ekran değil.
        Assert.False(FullscreenRule.Decide(WindowKind.Desktop, full, mon, false, visible: true, minimized: false));
        // Explorer'ın ekranı kaplayan katmanı (Windows Alt+Tab, Görev Görünümü) oyunun üstüne gelince çubuk açılmasın.
        Assert.Null(FullscreenRule.Decide(WindowKind.Shell, full, mon, false, visible: true, minimized: false));
        // Ama büyütülmüş Gezgin penceresi tam ekran değildir: çubuk geri gelmeli.
        Assert.False(FullscreenRule.Decide(WindowKind.Shell, new(-8, -8, 2568, 1448), mon, true, visible: true, minimized: false));
        Assert.True(FullscreenRule.Decide(WindowKind.App, full, mon, false, visible: true, minimized: false));
        Assert.False(FullscreenRule.Decide(WindowKind.App, full, mon, false, visible: false, minimized: false));
        Assert.False(FullscreenRule.Decide(WindowKind.App, full, mon, false, visible: true, minimized: true));
        Assert.False(FullscreenRule.Decide(WindowKind.App, new(-8, -8, 2568, 1448), mon, true, visible: true, minimized: false));
    }
}
