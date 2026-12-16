namespace TahoeShell.Core.MenuBar;

public static class AppBarRules
{
    /// <summary>
    /// Ayrılan yer monitörün çalışma alanına yansımış mı. Explorer kimi zaman ayrılan yeri kaydeder ama çalışma
    /// alanına uygulamaz (oyundan Alt+Tab sonrası, kabuk açılışı): pencereler menü çubuğunun ve dock'un altına uzanır.
    /// </summary>
    public static bool IsApplied(Rect monitor, Rect work, int heightPx, bool bottom) =>
        bottom ? work.Bottom <= monitor.Bottom - heightPx : work.Top >= monitor.Top + heightPx;

    /// <summary>
    /// Ayrılan yeri ekranın içine doğru <paramref name="px"/> kaydırır (alt çubuk yukarı, üst çubuk aşağı). Onarımda
    /// kullanılır: takılı durumda Explorer çubuğun hep aynı olan isteğini kaydetmiyor, farklı bir yeri kaydediyor
    /// (2026-12-16 denemeleri). Pencereler çubuktan 1-3 px uzakta biter; ayrılan yer yine yeterli sayılır.
    /// </summary>
    public static Rect Nudge(Rect r, bool bottom, int px) =>
        bottom ? r with { Top = r.Top - px, Bottom = r.Bottom - px } : r with { Top = r.Top + px, Bottom = r.Bottom + px };
}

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
