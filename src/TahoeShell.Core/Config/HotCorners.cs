using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Config;

public enum HotCorner { TopLeft, TopRight, BottomLeft, BottomRight }

public enum HotCornerAction { None, MissionControl, Apps, Notifications, Spotlight, Lock }

/// <summary>Etkin köşeler (macOS Sistem Ayarları › Masaüstü ve Dock › Etkin Köşeler).</summary>
public static class HotCorners
{
    public static IReadOnlyList<HotCorner> All { get; } = [HotCorner.TopLeft, HotCorner.TopRight, HotCorner.BottomLeft, HotCorner.BottomRight];

    public static IReadOnlyList<HotCornerAction> Actions { get; } =
        [HotCornerAction.None, HotCornerAction.MissionControl, HotCornerAction.Apps, HotCornerAction.Notifications, HotCornerAction.Spotlight, HotCornerAction.Lock];

    /// <summary>Varsayılan: sol alt Mission Control, sağ üst bildirim merkezi (sol üstte Apple menüsü olduğu için boş).</summary>
    public static Dictionary<string, string> Defaults() => new()
    {
        [nameof(HotCorner.BottomLeft)] = nameof(HotCornerAction.MissionControl),
        [nameof(HotCorner.TopRight)] = nameof(HotCornerAction.Notifications),
    };

    /// <summary>İmleç monitörün bir köşe pikselinde mi (yalnızca tam köşe; 1 px pay).</summary>
    public static HotCorner? Hit(int x, int y, Rect monitor)
    {
        bool left = x <= monitor.Left, right = x >= monitor.Right - 1;
        bool top = y <= monitor.Top, bottom = y >= monitor.Bottom - 1;
        if (top && left) return HotCorner.TopLeft;
        if (top && right) return HotCorner.TopRight;
        if (bottom && left) return HotCorner.BottomLeft;
        if (bottom && right) return HotCorner.BottomRight;
        return null;
    }

    public static HotCornerAction Get(ShellConfig cfg, HotCorner corner) =>
        cfg.HotCorners.TryGetValue(corner.ToString(), out var v) && Enum.TryParse<HotCornerAction>(v, out var a) ? a : HotCornerAction.None;

    public static void Set(ShellConfig cfg, HotCorner corner, HotCornerAction action)
    {
        if (action == HotCornerAction.None) cfg.HotCorners.Remove(corner.ToString());
        else cfg.HotCorners[corner.ToString()] = action.ToString();
    }

    public static string Label(HotCorner c) => c switch
    {
        HotCorner.TopLeft => "Sol Üst Köşe",
        HotCorner.TopRight => "Sağ Üst Köşe",
        HotCorner.BottomLeft => "Sol Alt Köşe",
        _ => "Sağ Alt Köşe",
    };

    public static string Label(HotCornerAction a) => a switch
    {
        HotCornerAction.MissionControl => "Mission Control",
        HotCornerAction.Apps => "Uygulamalar",
        HotCornerAction.Notifications => "Bildirim Merkezi",
        HotCornerAction.Spotlight => "Spotlight",
        HotCornerAction.Lock => "Ekranı Kilitle",
        _ => "—",
    };
}
