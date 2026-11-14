using TahoeShell.Core.Dock;

namespace TahoeShell.Core.Tests;

public class StackTests
{
    private static readonly DateTime Now = new(2026, 11, 14, 15, 0, 0);

    [Fact]
    public void Newest_first_without_partial_or_hidden()
    {
        var all = new[]
        {
            new StackRules.Entry("a", "eski.pdf", Now.AddDays(-3), false),
            new StackRules.Entry("b", "yeni.zip", Now.AddMinutes(-2), false),
            new StackRules.Entry("c", "iniyor.zip.crdownload", Now, false),
            new StackRules.Entry("d", "desktop.ini", Now, false),
            new StackRules.Entry("e", "Klasör", Now.AddHours(-1), true),
        };
        Assert.Equal(["yeni.zip", "Klasör", "eski.pdf"], StackRules.Newest(all).Select(e => e.Name));
        Assert.Single(StackRules.Newest(all, 1));
    }

    [Theory]
    [InlineData(0, "şimdi")]
    [InlineData(5, "5 dk")]
    [InlineData(180, "3 sa")]
    [InlineData(60 * 16, "dün")]
    [InlineData(60 * 24 * 4, "4 gün")]
    [InlineData(60 * 24 * 30, "15.10.2026")]
    public void Ago(int minutes, string expected) => Assert.Equal(expected, StackRules.Ago(Now.AddMinutes(-minutes), Now));

    [Fact]
    public void Shorten_keeps_extension()
    {
        string s = StackRules.Shorten(new string('x', 60) + ".pdf", 20);
        Assert.Equal(20, s.Length);
        Assert.EndsWith("….pdf", s);
    }
}
