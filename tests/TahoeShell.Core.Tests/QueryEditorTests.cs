using TahoeShell.Core.Spotlight;

namespace TahoeShell.Core.Tests;

public class QueryEditorTests
{
    private static QueryEditor With(string text) { var e = new QueryEditor(); e.SetText(text); return e; }

    [Fact]
    public void Select_all_then_type_replaces()
    {
        var e = With("merhaba dünya");
        e.SelectAll();
        e.Insert("x");
        Assert.Equal("x", e.Text);
        Assert.Equal(1, e.Caret);
    }

    [Fact]
    public void Insert_in_middle()
    {
        var e = With("abcd");
        e.Move(-1, false, false);
        e.Move(-1, false, false);
        e.Insert("X");
        Assert.Equal("abXcd", e.Text);
        Assert.Equal(3, e.Caret);
    }

    [Fact]
    public void Shift_left_selects_and_backspace_deletes_selection()
    {
        var e = With("abcd");
        e.Move(-1, false, true);
        e.Move(-1, false, true);
        Assert.Equal("cd", e.SelectedText);
        e.Backspace(false);
        Assert.Equal("ab", e.Text);
    }

    [Fact]
    public void Arrow_without_shift_collapses_selection_to_edge()
    {
        var e = With("abcd");
        e.SelectAll();
        e.Move(-1, false, false);
        Assert.False(e.HasSelection);
        Assert.Equal(0, e.Caret);
    }

    [Fact]
    public void Word_moves_and_ctrl_backspace()
    {
        var e = With("bir iki  üç");
        e.Move(-1, true, false);
        Assert.Equal(9, e.Caret);
        e.Move(-1, true, false);
        Assert.Equal(4, e.Caret);
        e.End(false);
        e.Backspace(true);
        Assert.Equal("bir iki  ", e.Text);
    }

    [Fact]
    public void Delete_forward_and_home()
    {
        var e = With("abc");
        e.Home(false);
        e.Delete(false);
        Assert.Equal("bc", e.Text);
        Assert.Equal(0, e.Caret);
    }

    [Fact]
    public void Paste_flattens_newlines_and_respects_max()
    {
        var e = With(new string('a', QueryEditor.MaxLength - 2));
        e.Insert("x\r\nyz");
        Assert.Equal(QueryEditor.MaxLength, e.Text.Length);
        Assert.EndsWith("x ", e.Text);
    }
}
