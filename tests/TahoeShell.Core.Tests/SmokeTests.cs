namespace TahoeShell.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void ThemeMode_exists() =>
        Assert.True(typeof(TahoeShell.Core.Theming.ThemeMode).IsEnum);
}
