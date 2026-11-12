using TahoeShell.Core.Config;

namespace TahoeShell.Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly TempDir _tmp = new();
    public void Dispose() => _tmp.Dispose();

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.True(c.Magnification);
        Assert.False(c.AutoHideDock);
        Assert.Null(c.LogoImagePath);
        Assert.Equal(["explorer.exe", "chrome.exe", "discord.exe", "steam.exe", "code.exe", "ms-settings:"], c.PinnedApps);
    }

    [Fact]
    public void Roundtrip_preserves_values()
    {
        var store = new ConfigStore(_tmp.Path);
        var c = store.Load();
        c.PinnedApps = ["code.exe", "explorer.exe"];
        c.Magnification = false;
        c.AutoHideDock = true;
        c.LogoImagePath = @"C:\logo.png";
        store.Save(c);

        var back = new ConfigStore(_tmp.Path).Load();
        Assert.Equal(["code.exe", "explorer.exe"], back.PinnedApps);
        Assert.False(back.Magnification);
        Assert.True(back.AutoHideDock);
        Assert.Equal(@"C:\logo.png", back.LogoImagePath);
    }

    [Fact]
    public void Save_creates_directory_and_leaves_no_temp_file()
    {
        var dir = System.IO.Path.Combine(_tmp.Path, "alt");
        new ConfigStore(dir).Save(new ShellConfig());
        Assert.True(File.Exists(System.IO.Path.Combine(dir, "config.json")));
        Assert.False(File.Exists(System.IO.Path.Combine(dir, "config.json.tmp")));
    }

    [Fact]
    public void Corrupt_file_gives_defaults_and_keeps_backup()
    {
        File.WriteAllText(_tmp.File("config.json"), "{ yarım");
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.True(c.Magnification);
        Assert.Equal("{ yarım", File.ReadAllText(_tmp.File("config.json.bak")));
    }

    [Fact]
    public void Locked_file_gives_defaults_instead_of_throwing()
    {
        File.WriteAllText(_tmp.File("config.json"), """{ "Magnification": false }""");
        using var lockHandle = new FileStream(_tmp.File("config.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.True(c.Magnification);
    }

    [Fact]
    public void Truncated_file_gives_defaults_and_keeps_backup()
    {
        File.WriteAllText(_tmp.File("config.json"), """{ "PinnedApps": ["code.exe", """);
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.Equal("explorer.exe", c.PinnedApps[0]);
        Assert.True(File.Exists(_tmp.File("config.json.bak")));
    }

    [Fact]
    public void Corrupt_file_with_locked_backup_still_gives_defaults()
    {
        File.WriteAllText(_tmp.File("config.json"), "{ yarım");
        File.WriteAllText(_tmp.File("config.json.bak"), "eski");
        using var lockHandle = new FileStream(_tmp.File("config.json.bak"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.True(c.Magnification);
    }

    [Fact]
    public void Null_list_in_file_falls_back_to_defaults()
    {
        File.WriteAllText(_tmp.File("config.json"), """{ "PinnedApps": null, "Magnification": false }""");
        var c = new ConfigStore(_tmp.Path).Load();
        Assert.False(c.Magnification);
        Assert.Equal("explorer.exe", c.PinnedApps[0]);
    }
}
