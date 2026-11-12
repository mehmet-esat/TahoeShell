namespace TahoeShell.Core.Menus;

/// <summary>
/// Açılır menüde klavye/fare seçimi. Ayırıcı, başlık ve devre dışı öğeler atlanır; uçlarda sarar.
/// Başlangıçta hiçbir öğe seçili değildir (<see cref="Selected"/> = -1).
/// </summary>
public sealed class MenuNavigator(IReadOnlyList<MenuItem> items)
{
    public int Selected { get; private set; } = -1;

    public void Down() => Step(+1);

    public void Up() => Step(-1);

    public void Home()
    {
        Selected = -1;
        Step(+1);
    }

    public void End()
    {
        Selected = items.Count;
        Step(-1);
        if (Selected == items.Count) Selected = -1;
    }

    /// <summary>Fare bir satırın üstüne geldi; seçilebilir değilse seçim değişmez.</summary>
    public void HoverAt(int index)
    {
        if (index >= 0 && index < items.Count && items[index].IsSelectable) Selected = index;
    }

    /// <summary>Seçili öğeyi çalıştırır; seçili öğe yoksa false.</summary>
    public bool Activate()
    {
        if (Selected < 0 || Selected >= items.Count || !items[Selected].IsSelectable) return false;
        items[Selected].Invoke?.Invoke();
        return true;
    }

    private void Step(int dir)
    {
        int n = items.Count;
        if (n == 0) return;
        int start = Selected;
        int i = Selected;
        for (int k = 0; k < n + 1; k++)
        {
            i += dir;
            if (i >= n) i = 0;
            else if (i < 0) i = n - 1;
            if (items[i].IsSelectable)
            {
                Selected = i;
                return;
            }
        }
        Selected = start is >= 0 && start < n ? start : -1;
    }
}
