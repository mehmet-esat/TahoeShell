namespace TahoeShell.Core.Menus;

/// <summary>Açılır menüdeki bir satır.</summary>
public sealed record MenuItem(
    string Text,
    Action? Invoke = null,
    bool IsSeparator = false,
    bool IsEnabled = true,
    bool IsChecked = false,
    string? Shortcut = null,
    bool IsHeader = false)
{
    public static MenuItem Separator { get; } = new(string.Empty, IsSeparator: true);

    /// <summary>Seçilebilir mi (ayırıcı, başlık ve devre dışı öğeler değildir).</summary>
    public bool IsSelectable => !IsSeparator && !IsHeader && IsEnabled;
}
