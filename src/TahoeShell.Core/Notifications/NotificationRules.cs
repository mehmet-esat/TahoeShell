using System.Globalization;

namespace TahoeShell.Core.Notifications;

public static class NotificationRules
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Bildirim kartındaki göreli zaman: "şimdi", "5 dk", "2 sa", "dün", "12 Kas".</summary>
    public static string Ago(DateTime now, DateTime t)
    {
        var d = now - t;
        if (d < TimeSpan.FromMinutes(1)) return "şimdi";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} dk";
        if (t.Date == now.Date) return $"{(int)d.TotalHours} sa";
        if (t.Date == now.Date.AddDays(-1)) return "dün";
        return t.ToString(t.Year == now.Year ? "d MMM" : "d MMM yyyy", Tr);
    }
}

public static class CalendarRules
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Hafta Pazartesi başlar (Türkiye); kısa gün adları.</summary>
    public static IReadOnlyList<string> WeekdayInitials { get; } = ["Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz"];

    /// <summary>Ayın günleri haftalara bölünmüş; ay dışındaki hücreler 0.</summary>
    public static int[][] MonthGrid(int year, int month)
    {
        var first = new DateTime(year, month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7; // Pazartesi = 0
        int days = DateTime.DaysInMonth(year, month);
        int rows = (offset + days + 6) / 7;
        var grid = new int[rows][];
        for (int r = 0; r < rows; r++)
        {
            grid[r] = new int[7];
            for (int c = 0; c < 7; c++)
            {
                int day = r * 7 + c - offset + 1;
                grid[r][c] = day >= 1 && day <= days ? day : 0;
            }
        }
        return grid;
    }

    public static string MonthName(int year, int month) => new DateTime(year, month, 1).ToString("MMMM", Tr);
}
