using TahoeShell.Core.Stage;

namespace TahoeShell.Core.Tests;

public class StageModelTests
{
    private const nint M1 = 1, M2 = 2;

    [Fact]
    public void First_activation_has_nothing_to_hide()
    {
        var s = new StageModel();
        Assert.Null(s.Activate(M1, "a"));
        Assert.Equal("a", s.StageApp(M1));
        Assert.Empty(s.Strip(M1));
    }

    [Fact]
    public void Switching_sends_previous_to_strip_front()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        Assert.Equal("b", s.Activate(M1, "c"));
        Assert.Equal(["b", "a"], s.Strip(M1));
    }

    [Fact]
    public void Activating_from_strip_swaps()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        Assert.Equal("b", s.Activate(M1, "a"));
        Assert.Equal("a", s.StageApp(M1));
        Assert.Equal(["b"], s.Strip(M1));
    }

    [Fact]
    public void Same_app_is_noop()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        Assert.Null(s.Activate(M1, "a"));
        Assert.Empty(s.Strip(M1));
    }

    [Fact]
    public void Remove_drops_from_strip_and_stage()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        s.Remove(M1, "a");
        Assert.Empty(s.Strip(M1));
        s.Remove(M1, "b");
        Assert.Null(s.StageApp(M1));
    }

    [Fact]
    public void Monitors_are_independent()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        Assert.Null(s.Activate(M2, "a"));
        Assert.Empty(s.Strip(M2));
        Assert.Equal(["a"], s.Strip(M1));
        Assert.Equal("b", s.StageApp(M1));
    }

    [Fact]
    public void Clear_forgets_everything()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        s.Clear();
        Assert.Null(s.StageApp(M1));
        Assert.Empty(s.Strip(M1));
    }

    [Fact]
    public void Vacate_sends_stage_app_to_front_of_strip()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Activate(M1, "b");
        Assert.Equal("b", s.Vacate(M1));
        Assert.Null(s.StageApp(M1));
        Assert.Equal(["b", "a"], s.Strip(M1));
    }

    [Fact]
    public void Vacate_with_empty_stage_does_nothing()
    {
        var s = new StageModel();
        Assert.Null(s.Vacate(M1));
        Assert.Empty(s.Strip(M1));
    }

    [Fact]
    public void Activate_after_vacate_returns_no_outgoing_app()
    {
        var s = new StageModel();
        s.Activate(M1, "a");
        s.Vacate(M1);
        Assert.Null(s.Activate(M1, "a"));
        Assert.Equal("a", s.StageApp(M1));
        Assert.Empty(s.Strip(M1));
    }
}
