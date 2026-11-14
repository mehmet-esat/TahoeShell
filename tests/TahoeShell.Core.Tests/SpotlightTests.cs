using TahoeShell.Core.Spotlight;

namespace TahoeShell.Core.Tests;

public class SpotlightTests
{
    [Theory]
    [InlineData("Görev Yöneticisi", "gorev yoneticisi")]
    [InlineData("İNTERNET", "internet")]
    [InlineData("Işık", "isik")]
    [InlineData("Çağrı Şükrü", "cagri sukru")]
    [InlineData("Café", "cafe")]
    public void Fold_strips_turkish_and_accents(string input, string expected) =>
        Assert.Equal(expected, SearchRules.Fold(input));

    [Fact]
    public void Score_orders_exact_prefix_word_initials_contains_fuzzy()
    {
        int exact = SearchRules.Score("chrome", "Chrome");
        int prefix = SearchRules.Score("chr", "Chrome");
        int word = SearchRules.Score("code", "Visual Studio Code");
        int initials = SearchRules.Score("vsc", "Visual Studio Code");
        int contains = SearchRules.Score("rom", "Chrome");
        int fuzzy = SearchRules.Score("crm", "Chrome");
        Assert.True(exact > prefix && prefix > word && word > initials && initials > contains && contains > fuzzy && fuzzy > 0);
        Assert.Equal(0, SearchRules.Score("xyz", "Chrome"));
        Assert.Equal(0, SearchRules.Score("  ", "Chrome"));
    }

    [Fact]
    public void Score_matches_turkish_without_diacritics_and_multiword()
    {
        Assert.True(SearchRules.Score("gorev", "Görev Yöneticisi") >= SearchRules.Prefix - 99);
        Assert.True(SearchRules.Score("vis code", "Visual Studio Code") > 0);
        Assert.True(SearchRules.Score("duvar", "Arka plan", ["duvar kağıdı"]) == SearchRules.Keyword);
    }

    [Fact]
    public void Shorter_name_wins_same_prefix_and_usage_boosts()
    {
        Assert.True(SearchRules.Score("not", "Not Defteri") > SearchRules.Score("not", "Notepad++ Plugin Manager Tool"));
        Assert.True(SearchRules.Rank(700, 5) > SearchRules.Rank(700, 0));
        Assert.Equal(0, SearchRules.Rank(0, 50));
        Assert.Equal(900, SearchRules.Rank(700, 100)); // en fazla +200
    }

    [Theory]
    [InlineData("2+2", 4)]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2^10", 1024)]
    [InlineData("-5+2", -3)]
    [InlineData("1,5*2", 3)]
    [InlineData("1.5*2", 3)]
    [InlineData("1.234,5+0,5", 1235)]
    [InlineData("50%", 0.5)]
    [InlineData("200*15%", 30)]
    [InlineData("10/4", 2.5)]
    [InlineData("3×4÷2", 6)]
    public void Calculator_evaluates(string expr, double expected)
    {
        Assert.True(Calculator.TryEvaluate(expr, out double v));
        Assert.Equal(expected, v, 9);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("chrome")]
    [InlineData("2+")]
    [InlineData("1/0")]
    [InlineData("(2+3")]
    [InlineData("7zip")]
    public void Calculator_rejects_non_expressions(string expr) => Assert.False(Calculator.TryEvaluate(expr, out _));

    [Fact]
    public void Calculator_formats_turkish()
    {
        Assert.Equal("1.234,5", Calculator.Format(1234.5));
        Assert.Equal("0,3333333333", Calculator.Format(1.0 / 3));
        Assert.Equal("4", Calculator.Format(4));
    }

    [Fact]
    public void Settings_catalog_is_searchable()
    {
        Assert.Contains(SettingsCatalog.All, p => SearchRules.Score("bluetooth", p.Title, p.Keywords) > 0);
        Assert.Contains(SettingsCatalog.All, p => SearchRules.Score("duvar", p.Title, p.Keywords) > 0);
        Assert.All(SettingsCatalog.All, p => Assert.StartsWith("ms-settings:", p.Uri));
    }

    [Fact]
    public void LnkReader_rejects_garbage_and_reads_real_start_menu_links()
    {
        Assert.Null(LnkReader.Parse(new byte[10]));
        Assert.Null(LnkReader.Parse(new byte[200]));
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
        if (!Directory.Exists(dir)) return;
        var targets = Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories).Take(200)
            .Select(LnkReader.ReadTarget).Where(t => t != null).ToList();
        if (targets.Count == 0) return; // bu makinede kısayol yok
        Assert.Contains(targets, t => t!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(t));
    }
}

public class AppVisibilityTests
{
    private const string Win = @"C:\Windows";

    [Theory]
    [InlineData(@"C:\Windows\System32\cleanmgr.exe", "Windows Tools", true)]
    [InlineData(@"C:\Windows\System32\charmap.exe", "", true)]
    [InlineData(@"C:\Program Files (x86)\Windows Kits\10\x.exe", "Windows Kits/Debugging Tools", true)]
    [InlineData(@"C:\Program Files\Arduino IDE\Arduino IDE.exe", "", false)]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\Blitz\Blitz.exe", "Blitz", false)]
    [InlineData(null, "Accessibility", true)]
    [InlineData(null, "", false)]
    [InlineData(@"C:\WindowsApps\x.exe", "", false)] // "C:\Windows" önekine takılmamalı
    [InlineData(@"C:\Windows\system32\Taskmgr.exe", "System Tools", false)] // Görev Yöneticisi görünür
    public void Shortcut_noise(string? target, string folder, bool noise) =>
        Assert.Equal(noise, AppVisibility.IsNoiseShortcut(target, folder, Win));

    [Fact]
    public void Package_noise()
    {
        Assert.False(AppVisibility.IsNoisePackage("windows.immersivecontrolpanel_cw5n1h2txyewy", systemSigned: true));
        Assert.True(AppVisibility.IsNoisePackage("Microsoft.Windows.ShellExperienceHost_cw5n1h2txyewy", systemSigned: true));
        Assert.True(AppVisibility.IsNoisePackage("Microsoft.Getstarted_8wekyb3d8bbwe", systemSigned: false));
        Assert.False(AppVisibility.IsNoisePackage("Claude_pzs8sxrjxfjjc", systemSigned: false));
        Assert.False(AppVisibility.IsNoisePackage("Microsoft.WindowsCalculator_8wekyb3d8bbwe", systemSigned: false));
    }
}
