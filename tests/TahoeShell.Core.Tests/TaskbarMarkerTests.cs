using TahoeShell.Core.Taskbar;

namespace TahoeShell.Core.Tests;

public class TaskbarMarkerTests : IDisposable
{
    private readonly TempDir _tmp = new();
    public void Dispose() => _tmp.Dispose();

    [Fact]
    public void Marker_absent_means_no_stale_state() =>
        Assert.False(new TaskbarMarker(_tmp.Path).TryReadStale(out _));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Marker_survives_crash_and_returns_original(bool wasAutoHide)
    {
        new TaskbarMarker(_tmp.Path).Write(new TaskbarOriginalState(wasAutoHide));
        // yeni süreç = yeni nesne
        Assert.True(new TaskbarMarker(_tmp.Path).TryReadStale(out var s));
        Assert.Equal(wasAutoHide, s.WasAutoHide);
    }

    [Fact]
    public void Marker_belongs_only_to_the_shell_that_wrote_it()
    {
        // Kapatıp hemen yeniden açınca eski bekçi, yeni kabuğun işaretini görüp görev çubuğunu geri getirmesin.
        new TaskbarMarker(_tmp.Path).Write(new TaskbarOriginalState(false, OwnerPid: 42));
        Assert.True(new TaskbarMarker(_tmp.Path).TryReadStale(out var s));
        Assert.True(s.BelongsTo(42));
        Assert.False(s.BelongsTo(7));
    }

    [Fact]
    public void Marker_without_owner_belongs_to_everyone()
    {
        File.WriteAllText(_tmp.File("taskbar-modified.json"), """{"WasAutoHide":false}"""); // eski sürümün işareti
        Assert.True(new TaskbarMarker(_tmp.Path).TryReadStale(out var s));
        Assert.True(s.BelongsTo(7)); // güvenli taraf: görev çubuğunu geri getir
    }

    [Fact]
    public void Clear_removes_marker()
    {
        var m = new TaskbarMarker(_tmp.Path);
        m.Write(new TaskbarOriginalState(false));
        m.Clear();
        Assert.False(m.TryReadStale(out _));
    }

    [Fact]
    public void Clear_without_marker_does_not_throw() =>
        new TaskbarMarker(_tmp.Path).Clear();

    [Fact]
    public void Unreadable_marker_assumes_not_autohide()
    {
        File.WriteAllText(_tmp.File("taskbar-modified.json"), "çöp");
        Assert.True(new TaskbarMarker(_tmp.Path).TryReadStale(out var s));
        Assert.False(s.WasAutoHide); // güvenli taraf: görev çubuğunu göster
    }
}
