namespace TahoeShell.Core.Panels;

/// <summary>Menü çubuğundaki ağ, ses ve denetim merkezi panelleri.</summary>
public enum PanelKind { Network, Volume, ControlCenter, Notifications, Phone }

/// <summary>Denetim merkezinin o an gösterdiği görünüm.</summary>
public enum CcView { Main, Network, Bluetooth, Output, Phone }

public static class PanelRules
{
    /// <summary>Bir çubuk öğesine tıklanınca açık olacak panel: aynısı açıksa kapanır (null), değilse tıklanan açılır.</summary>
    public static PanelKind? Next(PanelKind? open, PanelKind clicked) => open == clicked ? null : clicked;
}

/// <summary>Denetim merkezi görünümü: ayrıntıdan geri dönüş, ana görünümde Esc kapatır.</summary>
public sealed class CcState
{
    public CcView View { get; private set; } = CcView.Main;

    public void Show(CcView view) => View = view;

    /// <summary>Ayrıntıdaysa ana görünüme döner ve true; ana görünümdeyse false (çağıran paneli kapatır).</summary>
    public bool Back()
    {
        if (View == CcView.Main) return false;
        View = CcView.Main;
        return true;
    }
}

/// <summary>Süren bir işlem bitene kadar aynı öğeye yeni tıklamaları yok sayar.</summary>
public sealed class BusyGate
{
    public bool IsBusy { get; private set; }

    public bool TryEnter()
    {
        if (IsBusy) return false;
        IsBusy = true;
        return true;
    }

    public void Exit() => IsBusy = false;
}
