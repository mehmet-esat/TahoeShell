using TahoeShell.Core.Stage;

namespace TahoeShell.Core.Tests;

public class StageRecordTests
{
    private static readonly MovedWindow A = new(0x1234, -8, 20, -8, 1540), B = new(0x5678, 100, 200, 100, -4400);

    [Fact]
    public void Roundtrip()
    {
        using var dir = new TempDir();
        var store = new StageRecordStore(dir.Path);
        store.Save([A, B]);
        Assert.Equal([A, B], new StageRecordStore(dir.Path).Load());
    }

    [Fact]
    public void Missing_file_loads_empty()
    {
        using var dir = new TempDir();
        Assert.Empty(new StageRecordStore(dir.Path).Load());
    }

    [Fact]
    public void Empty_save_deletes_file()
    {
        using var dir = new TempDir();
        var store = new StageRecordStore(dir.Path);
        store.Save([A]);
        store.Save([]);
        Assert.False(File.Exists(dir.File("stage.json")));
    }

    [Fact]
    public void Corrupt_file_loads_empty()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("stage.json"), "{ bozuk");
        Assert.Empty(new StageRecordStore(dir.Path).Load());
    }

    [Fact]
    public void Without_drops_closed_window() =>
        Assert.Equal([B], StageRecordStore.Without([A, B], A.Hwnd));

    [Fact]
    public void Restorable_only_when_still_at_offscreen_spot()
    {
        Assert.True(A.IsRestorable(-8, 1540));
        Assert.False(A.IsRestorable(300, 400)); // kullanıcı (Win+Shift+ok vb.) kendisi taşıdı
    }

    [Fact]
    public void Minimized_window_roundtrips_with_its_placement()
    {
        using var dir = new TempDir();
        var store = new StageRecordStore(dir.Path);
        var m = new MovedWindow(0x9abc, 300, 150, 300, 1590, Minimized: true, Maximized: true, 300, 122, 1500, 922);
        store.Save([m]);
        Assert.Equal([m], new StageRecordStore(dir.Path).Load());
    }

    [Fact]
    public void Old_record_without_placement_loads_as_not_minimized()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "stage.json"),
            """[{"Hwnd":4660,"Left":-8,"Top":20,"OffLeft":-8,"OffTop":1540}]""");
        var loaded = Assert.Single(new StageRecordStore(dir.Path).Load());
        Assert.Equal(A, loaded);
        Assert.False(loaded.Minimized);
    }
}
