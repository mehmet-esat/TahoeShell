using TahoeShell.Core.Notifications;

namespace TahoeShell.Core.Tests;

public class NotificationTests
{
    private static readonly DateTime Now = new(2026, 11, 14, 10, 30, 0);

    [Fact]
    public void Ago_formats_relative_times()
    {
        Assert.Equal("şimdi", NotificationRules.Ago(Now, Now.AddSeconds(-20)));
        Assert.Equal("5 dk", NotificationRules.Ago(Now, Now.AddMinutes(-5)));
        Assert.Equal("2 sa", NotificationRules.Ago(Now, Now.AddHours(-2)));
        Assert.Equal("dün", NotificationRules.Ago(Now, Now.AddDays(-1)));
        Assert.Equal("10 Kas", NotificationRules.Ago(Now, new DateTime(2026, 11, 10, 9, 0, 0)));
        Assert.Equal("3 Ara 2025", NotificationRules.Ago(Now, new DateTime(2025, 12, 3)));
    }

    [Fact]
    public void Month_grid_starts_on_monday()
    {
        // Kasım 2026: 1'i Pazar → ilk satırın son hücresi.
        var g = CalendarRules.MonthGrid(2026, 11);
        Assert.Equal([0, 0, 0, 0, 0, 0, 1], g[0]);
        Assert.Equal(30, g[^1].Max());
        Assert.Equal(6, g.Length);
        Assert.Equal(30, g.SelectMany(r => r).Count(d => d > 0));
        // Şubat 2027: 1'i Pazartesi, 28 gün → tam 4 satır.
        Assert.Equal(4, CalendarRules.MonthGrid(2027, 2).Length);
        Assert.Equal("Kasım", CalendarRules.MonthName(2026, 11));
    }
}

public class BannerMarkerTests
{
    [Fact]
    public void Roundtrip_and_clear()
    {
        using var dir = new TempDir();
        var m = new TahoeShell.Core.Notifications.BannerMarker(dir.Path);
        Assert.Empty(m.Read());
        m.Write([new("Claude_pzs8sxrjxfjjc!Claude", null), new("com.squirrel.Discord.Discord", 1)]);
        var r = m.Read();
        Assert.Equal(2, r.Count);
        Assert.Null(r[0].Original);
        Assert.Equal(1, r[1].Original);
        m.Clear();
        Assert.Empty(m.Read());
    }

    [Theory]
    [InlineData(0.5f, true, 0.5625f)]
    [InlineData(0.5f, false, 0.4375f)]
    [InlineData(0.51f, true, 0.5625f)]
    [InlineData(1f, true, 1f)]
    [InlineData(0.02f, false, 0f)]
    public void Volume_key_steps_by_sixteenths(float cur, bool up, float expected) =>
        Assert.Equal(expected, TahoeShell.Core.Audio.AudioRules.Key(cur, up), 4);
}
