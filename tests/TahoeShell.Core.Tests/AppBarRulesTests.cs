using TahoeShell.Core.MenuBar;

namespace TahoeShell.Core.Tests;

public class AppBarRulesTests
{
    private static readonly Rect Mon = new(0, 0, 2560, 1440);

    [Fact]
    public void Top_bar_applied_when_work_area_starts_below_it() =>
        Assert.True(AppBarRules.IsApplied(Mon, new Rect(0, 28, 2560, 1368), 28, bottom: false));

    [Fact]
    public void Dock_applied_when_work_area_ends_above_it() =>
        Assert.True(AppBarRules.IsApplied(Mon, new Rect(0, 28, 2560, 1368), 72, bottom: true));

    [Fact]
    public void Stage_strip_applied_when_work_area_starts_right_of_it() =>
        Assert.True(AppBarRules.IsApplied(Mon, new Rect(238, 28, 2560, 1368), 238, AppBarEdge.Left));

    [Fact]
    public void Stage_strip_not_applied_when_work_area_starts_at_monitor_edge() =>
        Assert.False(AppBarRules.IsApplied(Mon, new Rect(0, 28, 2560, 1368), 238, AppBarEdge.Left));

    [Fact]
    public void Edge_overload_matches_top_and_bottom_rules()
    {
        var work = new Rect(0, 28, 2560, 1368);
        Assert.True(AppBarRules.IsApplied(Mon, work, 28, AppBarEdge.Top));
        Assert.True(AppBarRules.IsApplied(Mon, work, 72, AppBarEdge.Bottom));
        Assert.False(AppBarRules.IsApplied(Mon, work, 80, AppBarEdge.Bottom));
    }

    [Fact]
    public void Stuck_after_fullscreen_is_not_applied()
    {
        // Oyundan Alt+Tab sonrası görülen durum: çubuk ve dock kayıtlı ama çalışma alanı tüm monitör.
        var work = new Rect(0, 0, 2560, 1440);
        Assert.False(AppBarRules.IsApplied(Mon, work, 28, bottom: false));
        Assert.False(AppBarRules.IsApplied(Mon, work, 72, bottom: true));
    }

    [Fact]
    public void Extra_space_from_other_bars_still_counts_as_applied()
    {
        // Explorer'ın görev çubuğu da altta yer ayırıyorsa çalışma alanı daha da küçüktür.
        Assert.True(AppBarRules.IsApplied(Mon, new Rect(0, 28, 2560, 1320), 72, bottom: true));
    }

    [Fact]
    public void Second_monitor_with_offset()
    {
        var mon = new Rect(-595, -2160, 1965, -720);
        Assert.True(AppBarRules.IsApplied(mon, new Rect(-595, -2132, 1965, -720), 28, bottom: false));
        Assert.False(AppBarRules.IsApplied(mon, mon, 28, bottom: false));
    }
}

public class ReservationRepairTests
{
    [Fact]
    public void Applied_reservation_needs_nothing()
    {
        var r = new ReservationRepair();
        Assert.Equal(RepairStep.None, r.Observe(applied: true, nowMs: 0));
        Assert.Equal(RepairStep.None, r.Observe(applied: true, nowMs: 60_000));
    }

    [Fact]
    public void First_miss_is_reported_then_repaired_after_a_delay()
    {
        // 2026-12-16: 4K monitör bir an kopup gelince yeniden yapılan kayıt çalışma alanına yansımadı; aynı kaydın
        // bir süre sonra silinip yeniden yapılması (tam ekrana girip çıkınca) hemen yansıdı.
        var r = new ReservationRepair();
        Assert.Equal(RepairStep.FirstMiss, r.Observe(false, 10_000));
        Assert.Equal(RepairStep.None, r.Observe(false, 11_000));
        Assert.Equal(RepairStep.Repair, r.Observe(false, 11_500));
    }

    [Fact]
    public void Repairs_back_off_and_stop_after_three()
    {
        // Explorer tam ekran kipindeyken (oyun) yeniden kayıt işe yaramıyor; sonsuz deneme ABN_POSCHANGED fırtınası
        // ve görev çubuğu yanıp sönmesi başlatıyordu (2026-11-19).
        var r = new ReservationRepair();
        r.Observe(false, 0);
        Assert.Equal(RepairStep.Repair, r.Observe(false, 1_500));
        Assert.Equal(RepairStep.None, r.Observe(false, 6_000));
        Assert.Equal(RepairStep.Repair, r.Observe(false, 6_500));
        Assert.Equal(RepairStep.None, r.Observe(false, 21_000));
        Assert.Equal(RepairStep.Repair, r.Observe(false, 21_500));
        Assert.Equal(RepairStep.None, r.Observe(false, 600_000));
    }

    [Fact]
    public void Recovery_resets_the_budget()
    {
        var r = new ReservationRepair();
        r.Observe(false, 0);
        r.Observe(false, 1_500);
        Assert.Equal(RepairStep.Recovered, r.Observe(true, 2_000));
        Assert.Equal(RepairStep.None, r.Observe(true, 3_000));
        Assert.Equal(RepairStep.FirstMiss, r.Observe(false, 50_000));
        Assert.Equal(RepairStep.Repair, r.Observe(false, 51_500));
    }

    [Fact]
    public void Reset_forgets_a_pending_miss()
    {
        // Çubuk gizlenip (tam ekran) kaydı silinince bekleyen onarım sayılmaz.
        var r = new ReservationRepair();
        r.Observe(false, 0);
        r.Reset();
        Assert.Equal(RepairStep.FirstMiss, r.Observe(false, 5_000));
    }
}
