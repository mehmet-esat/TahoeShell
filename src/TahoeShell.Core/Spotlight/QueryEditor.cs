namespace TahoeShell.Core.Spotlight;

/// <summary>
/// Tek satırlık arama kutusunun metni, imleci ve seçimi. Seçim <see cref="Anchor"/> ile <see cref="Caret"/> arasıdır;
/// ikisi eşitse seçim yoktur. Sözcük atlama (Ctrl+ok) boşluklara göredir.
/// </summary>
public sealed class QueryEditor
{
    public const int MaxLength = 200;

    public string Text { get; private set; } = "";
    public int Caret { get; private set; }
    public int Anchor { get; private set; }

    public bool HasSelection => Caret != Anchor;
    public int SelStart => Math.Min(Caret, Anchor);
    public int SelEnd => Math.Max(Caret, Anchor);
    public string SelectedText => Text[SelStart..SelEnd];

    /// <summary>Metni tümden değiştirir, imleç sona gider.</summary>
    public void SetText(string text)
    {
        Text = text.Length > MaxLength ? text[..MaxLength] : text;
        Caret = Anchor = Text.Length;
    }

    public void SelectAll()
    {
        Anchor = 0;
        Caret = Text.Length;
    }

    /// <summary>Seçimi (varsa) yazılanla değiştirir; satır sonları boşluk olur.</summary>
    public void Insert(string s)
    {
        s = s.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        string rest = Text[..SelStart] + Text[SelEnd..];
        int room = MaxLength - rest.Length;
        if (room <= 0 && s.Length > 0) return;
        if (s.Length > room) s = s[..room];
        int at = SelStart;
        Text = rest[..at] + s + rest[at..];
        Caret = Anchor = at + s.Length;
    }

    public void Backspace(bool word)
    {
        if (HasSelection) { DeleteSelection(); return; }
        if (Caret == 0) return;
        int from = word ? WordLeft(Caret) : Caret - 1;
        Text = Text[..from] + Text[Caret..];
        Caret = Anchor = from;
    }

    public void Delete(bool word)
    {
        if (HasSelection) { DeleteSelection(); return; }
        if (Caret == Text.Length) return;
        int to = word ? WordRight(Caret) : Caret + 1;
        Text = Text[..Caret] + Text[to..];
        Anchor = Caret;
    }

    /// <summary>Sola/sağa (dir = -1/+1) bir karakter ya da sözcük; shift seçimi genişletir.</summary>
    public void Move(int dir, bool word, bool extend)
    {
        int target;
        if (!extend && HasSelection && !word) target = dir < 0 ? SelStart : SelEnd; // macOS: seçim varken ok kenara gider
        else if (dir < 0) target = word ? WordLeft(Caret) : Math.Max(0, Caret - 1);
        else target = word ? WordRight(Caret) : Math.Min(Text.Length, Caret + 1);
        MoveTo(target, extend);
    }

    public void Home(bool extend) => MoveTo(0, extend);
    public void End(bool extend) => MoveTo(Text.Length, extend);

    public void MoveTo(int index, bool extend)
    {
        Caret = Math.Clamp(index, 0, Text.Length);
        if (!extend) Anchor = Caret;
    }

    private void DeleteSelection()
    {
        int at = SelStart;
        Text = Text[..at] + Text[SelEnd..];
        Caret = Anchor = at;
    }

    private int WordLeft(int i)
    {
        while (i > 0 && Text[i - 1] == ' ') i--;
        while (i > 0 && Text[i - 1] != ' ') i--;
        return i;
    }

    private int WordRight(int i)
    {
        while (i < Text.Length && Text[i] == ' ') i++;
        while (i < Text.Length && Text[i] != ' ') i++;
        return i;
    }
}
