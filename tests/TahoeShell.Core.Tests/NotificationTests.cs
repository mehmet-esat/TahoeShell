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
