using TahoeShell.Core.Devices;

namespace TahoeShell.Core.Tests;

public class DeviceRulesTests
{
    [Theory]
    [InlineData(0x240404u, BtKind.Headphones)]
    [InlineData(0x002540u, BtKind.Keyboard)]
    [InlineData(0x002580u, BtKind.Mouse)]
    [InlineData(0x5A020Cu, BtKind.Phone)]
    [InlineData(0u, BtKind.Other)]
    public void Bt_kind_from_cod(uint cod, BtKind k) => Assert.Equal(k, DeviceRules.KindFromClassOfDevice(cod));

    [Theory]
    [InlineData((ushort)0x03C1, BtKind.Keyboard)]
    [InlineData((ushort)0x03C2, BtKind.Mouse)]
    [InlineData((ushort)0x0941, BtKind.Other)]
    public void Bt_kind_from_appearance(ushort a, BtKind k) => Assert.Equal(k, DeviceRules.KindFromAppearance(a));

    [Fact]
    public void Bt_subtitle()
    {
        Assert.Equal("Bağlı · %80", DeviceRules.BtSubtitle(true, 80));
        Assert.Equal("Bağlı", DeviceRules.BtSubtitle(true, null));
        Assert.Equal("Bağlı değil", DeviceRules.BtSubtitle(false, 50));
    }

    [Fact]
    public void Airplane_rule()
    {
        Assert.True(DeviceRules.AirplaneOn([false, false]));
        Assert.False(DeviceRules.AirplaneOn([false, true]));
        Assert.False(DeviceRules.AirplaneOn([]));
    }

    [Fact]
    public void Now_playing_text()
    {
        Assert.Equal(("Çalan bir şey yok", ""), DeviceRules.NowPlaying(null, null, null, false));
        Assert.Equal(("Şarkı", "Sanatçı"), DeviceRules.NowPlaying("Şarkı", "Sanatçı", "Spotify", true));
        Assert.Equal(("Video", "Chrome"), DeviceRules.NowPlaying("Video", "", "Chrome", true));
        Assert.Equal(("Chrome", ""), DeviceRules.NowPlaying("", null, "Chrome", true));
    }

    [Theory]
    [InlineData("Chrome", "Chrome")]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("308046B0AF4A39CB", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Media_app_name(string? aumid, string? expected) => Assert.Equal(expected, DeviceRules.MediaAppName(aumid));

    [Fact]
    public void Brightness_mapping()
    {
        Assert.Equal(50u, DeviceRules.ToMonitor(0.5f, 0, 100));
        Assert.Equal(60u, DeviceRules.ToMonitor(0.5f, 20, 100));
        Assert.Equal(0.5f, DeviceRules.FromMonitors([(50, 0, 100), (60, 20, 100)]), 3);
        Assert.Equal(0f, DeviceRules.FromMonitors([]));
    }

    [Fact]
    public void Worker_applies_first_then_latest()
    {
        var gate = new ManualResetEventSlim();
        var started = new ManualResetEventSlim();
        var applied = new List<int>();
        using var done = new CountdownEvent(2);
        using var w = new CoalescingWorker<int>(v =>
        {
            if (v == 1) { started.Set(); gate.Wait(); }
            lock (applied) applied.Add(v);
            done.Signal();
        }, _ => { });
        w.Push(1);
        Assert.True(started.Wait(2000));
        for (int i = 2; i <= 100; i++) w.Push(i);
        gate.Set();
        Assert.True(done.Wait(2000));
        Thread.Sleep(50);
        lock (applied) Assert.Equal([1, 100], applied);
    }

    [Fact]
    public void Worker_survives_action_exception()
    {
        var ok = new ManualResetEventSlim();
        var failed = new ManualResetEventSlim();
        int errors = 0;
        using var w = new CoalescingWorker<int>(v =>
        {
            if (v == 1) throw new IOException();
            ok.Set();
        }, _ => { Interlocked.Increment(ref errors); failed.Set(); });
        w.Push(1);
        Assert.True(failed.Wait(2000));
        w.Push(2);
        Assert.True(ok.Wait(2000));
        Assert.Equal(1, errors);
    }
}
