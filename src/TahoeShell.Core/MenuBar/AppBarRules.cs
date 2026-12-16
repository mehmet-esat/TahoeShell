namespace TahoeShell.Core.MenuBar;

public static class AppBarRules
{
    /// <summary>
    /// Ayrılan yer monitörün çalışma alanına yansımış mı. Explorer kimi zaman ayrılan yeri kaydeder ama çalışma
    /// alanına uygulamaz (oyundan Alt+Tab sonrası, kabuk açılışı): pencereler menü çubuğunun ve dock'un altına uzanır.
    /// </summary>
    public static bool IsApplied(Rect monitor, Rect work, int heightPx, bool bottom) =>
        IsApplied(monitor, work, heightPx, bottom ? AppBarEdge.Bottom : AppBarEdge.Top);

    /// <param name="sizePx">Kenara dik ölçü: üst/alt çubukta yükseklik, sol şeritte genişlik.</param>
    public static bool IsApplied(Rect monitor, Rect work, int sizePx, AppBarEdge edge) => edge switch
    {
        AppBarEdge.Bottom => work.Bottom <= monitor.Bottom - sizePx,
        AppBarEdge.Left => work.Left >= monitor.Left + sizePx,
        _ => work.Top >= monitor.Top + sizePx,
    };
}

/// <summary>Yer ayrılan kenar: menü çubuğu üst, dock alt, sahne yöneticisi şeridi sol.</summary>
public enum AppBarEdge { Top, Bottom, Left }

public enum RepairStep { None, FirstMiss, Repair, Recovered }

/// <summary>
/// Çalışma alanına yansımayan AppBar kaydını ne zaman silip yeniden yapacağımız. Explorer, ekran kopup gelirken
/// yapılan kaydı kabul edip uygulamıyor; birkaç saniye sonra yapılan yeni kayıt yansıyor. Explorer tam ekran
/// kipindeyken (oyun) yeniden kayıt işe yaramadığından denemeler seyrekleşir ve üçte durur; yer yansıyınca sıfırlanır.
/// </summary>
public sealed class ReservationRepair
{
    private static readonly long[] DelaysMs = [1_500, 5_000, 15_000];
    private long _since = -1;
    private int _tries;

    public RepairStep Observe(bool applied, long nowMs)
    {
        if (applied)
        {
            bool was = _since >= 0;
            Reset();
            return was ? RepairStep.Recovered : RepairStep.None;
        }
        if (_since < 0) { _since = nowMs; return RepairStep.FirstMiss; }
        if (_tries >= DelaysMs.Length || nowMs - _since < DelaysMs[_tries]) return RepairStep.None;
        _tries++;
        _since = nowMs;
        return RepairStep.Repair;
    }

    /// <summary>Kayıt bilerek silindi (tam ekran, otomatik gizle): bekleyen onarım unutulur.</summary>
    public void Reset()
    {
        _since = -1;
        _tries = 0;
    }
}
