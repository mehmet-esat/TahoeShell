using TahoeShell.Core.Notifications;

namespace TahoeShell.Core.Tests;

public class BannerStackTests
{
    private readonly BannerStack _stack = new();

    [Fact]
    public void Newest_is_on_top_and_the_oldest_makes_room()
    {
        Assert.Empty(_stack.Add("a"));
        _stack.Add("b");
        _stack.Add("c");

        Assert.Equal(["a"], _stack.Add("d"));
        Assert.Equal(["d", "c", "b"], _stack.Slots.Select(s => s.Group));
    }

    [Fact]
    public void Same_app_piles_up_in_one_place()
    {
        _stack.Add("a");
        _stack.Add("b");
        _stack.Add("a");

        Assert.Equal([new BannerSlot("a", 2, false), new BannerSlot("b", 1, false)], _stack.Slots);
    }

    [Fact]
    public void A_call_stays_on_top_and_takes_no_place()
    {
        _stack.Add("call", sticky: true);
        foreach (string g in new[] { "a", "b", "c", "d" }) _stack.Add(g);
        _stack.Add("call", sticky: true);

        Assert.Equal(["call", "d", "c", "b"], _stack.Slots.Select(s => s.Group));
        Assert.Equal(1, _stack.Slots[0].Count);
        Assert.True(_stack.Remove("call"));
        Assert.False(_stack.Remove("call"));
    }

    [Theory]
    [InlineData("irem demir", "İD")]
    [InlineData("Ayşe", "A")]
    [InlineData("Ali Can (iş) Kaya", "AK")]
    [InlineData("+90 555 010 01 90", null)]
    [InlineData("", null)]
    public void Initials_of_the_caller(string name, string? expected) => Assert.Equal(expected, CallerRules.Initials(name));
}
