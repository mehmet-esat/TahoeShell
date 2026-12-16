using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.Stage;
using TahoeShell.Dock;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using CoreRect = TahoeShell.Core.MenuBar.Rect;

namespace TahoeShell.Stage;

/// <summary>
/// Sahne Yöneticisi (macOS Tahoe): her monitörde öndeki uygulama sahnede kalır, aynı monitördeki diğer uygulamaların
/// pencereleri ekran dışına taşınır ve solda şeritte canlı küçük resim olarak durur. Öne gelen her uygulama (şerit,
/// dock, Spotlight, Windows Alt+Tab, yeni açılan) sahneye gelir; önceki şeride iner. Denetim merkezindeki daire ya da
/// <c>TahoeShell.exe --stage</c> açar/kapatır; ayar saklanır. Taşınan pencereler stage.json'a yazılır: kapatınca,
/// kabuk kapanınca ya da çökünce (bekçi) eski yerlerine döner. Tam ekran önde iken hiçbir şeye dokunulmaz.
/// </summary>
internal sealed unsafe class StageManagerController : IDisposable
{
    public const int Command = 14;

    private static StageManagerController? _instance;
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly DockController _dock;
    private readonly StageModel _model = new();
    private readonly StageRecordStore _store;
    private List<MovedWindow> _moved = [];
    private readonly Dictionary<nint, StageStripWindow> _strips = [];
    private readonly Windows.System.DispatcherQueueTimer _settle, _poll, _watch;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private StageTransition? _transition;
    /// <summary>Ekran dışından kendiliğinden geri gelen pencereler: kaç kez yeniden saklandı.</summary>
    private readonly Dictionary<nint, int> _escapes = [];
    private bool _enabled, _disposed;
    private readonly HWINEVENTHOOK _minimizeHook;
    private readonly Windows.System.DispatcherQueueTimer _minimizeSettle;
    private readonly HashSet<nint> _minimizing = [];
    /// <summary>
    /// Küçültmeden sonra Windows'un öne getirdiği ekran dışındaki pencere: sahneye getirilmez (2026-12-16: şeritteki
    /// Claude ile Chrome sırayla birbirini geri açıyordu). Ön plan başka pencereye geçince silinir.
    /// </summary>
    private nint _skipForeground;
    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;

    public StageManagerController(ShellHost host, MenuBarManager bars, DockController dock)
    {
        _instance = this;
        _host = host;
        _bars = bars;
        _dock = dock;
        _store = new StageRecordStore(host.DataDirectory);
        var q = Windows.System.DispatcherQueue.GetForCurrentThread();
        _settle = q.CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(120);
        _settle.IsRepeating = false;
        _settle.Tick += (_, _) => Guard(OnForegroundSettled);
        // Küçültme bitince (Windows'un animasyonu ve sonraki pencereyi öne getirmesi) ele alınır: hemen açılan pencere
        // öne geçiyordu (2026-12-16).
        _minimizeSettle = q.CreateTimer();
        _minimizeSettle.Interval = TimeSpan.FromMilliseconds(300);
        _minimizeSettle.IsRepeating = false;
        _minimizeSettle.Tick += (_, _) => Guard(OnMinimizeSettled);
        _poll = q.CreateTimer();
        _poll.Interval = TimeSpan.FromSeconds(1);
        _poll.Tick += (_, _) => Guard(EverySecond);
        _watch = q.CreateTimer();
        _watch.Interval = TimeSpan.FromMilliseconds(50);
        _watch.Tick += (_, _) => Guard(Watch);
        host.CommandReceived += OnCommand;
        bars.Foreground.Changed += OnForegroundChanged;
        dock.Tracker.Changed += OnAppsChanged;
        bars.Monitors.Changed += OnMonitorsChanged;
        _minimizeHook = PInvoke.SetWinEventHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZESTART, HMODULE.Null,
            &OnMinimizeEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (host.Config.StageManager) host.After(TimeSpan.FromSeconds(1), () => Guard(Enable));
    }

    public bool Enabled => _enabled;

    /// <summary>Mission Control bu pencereleri göstermez (ekran dışında).</summary>
    public static bool IsHidden(nint hwnd) => _instance?._moved.Any(m => m.Hwnd == hwnd) == true;

    private void OnCommand(int code)
    {
        if (code == Command) Guard(Toggle);
    }

    public void Toggle()
    {
        if (_enabled) Disable(); else Enable();
        _host.Config.StageManager = _enabled;
        try { _host.ConfigStore.Save(_host.Config); }
        catch (Exception e) { _host.LogError(e); }
    }

    // ---- Aç / kapat ----

    private void Enable()
    {
        if (_enabled || _disposed) return;
        _enabled = true;
        FsTrace.Write("sahne yöneticisi açık");
        Distribute();
        _poll.Start();
        _watch.Start();
    }

    private void Disable()
    {
        if (!_enabled) return;
        _enabled = false;
        _poll.Stop();
        _watch.Stop();
        _settle.Stop();
        _transition?.Finish();
        RestoreEverything();
        FsTrace.Write("sahne yöneticisi kapalı");
    }

    /// <summary>Her monitörde Z sırasında en üstteki uygulama sahnede kalır, diğerleri (en son kullanılan önce) şeride.</summary>
    private void Distribute()
    {
        if (!_enabled || _disposed) return; // tam ekran yüzünden ertelenmişken kapatıldıysa
        if (FullscreenProbe.ForegroundIsFullscreen()) { _host.After(TimeSpan.FromSeconds(2), () => Guard(Distribute)); return; }
        var owner = Owners();
        foreach (var m in _bars.Monitors.Monitors)
        {
            var apps = new List<string>();
            foreach (var h in WindowTracker.TopLevelZOrder())
            {
                if (!owner.TryGetValue(h, out var g) || WindowTracker.IsIconic(h) || IsHidden(h) || MonitorOf(h) != m) continue;
                if (!apps.Contains(g.Id)) apps.Add(g.Id);
            }
            for (int i = apps.Count - 1; i >= 0; i--) _model.Activate(m.Handle, apps[i]);
            foreach (var id in _model.Strip(m.Handle)) HideApp(id, m);
        }
        SaveRecords();
        RefreshStrips();
    }

    private void RestoreEverything()
    {
        WindowMover.RestoreAll(_moved);
        _moved = [];
        SaveRecords();
        _model.Clear();
        foreach (var s in _strips.Values) s.Dispose();
        _strips.Clear();
        _escapes.Clear();
    }

    // ---- Ön plan ----

    private void OnForegroundChanged()
    {
        if (_skipForeground != 0 && (nint)_bars.Foreground.Foreground.Value != _skipForeground) _skipForeground = 0;
        if (_enabled && _transition is null) _settle.Start();
    }

    private void OnForegroundSettled()
    {
        if (!_enabled || _transition != null || _minimizing.Count > 0) return; // küçültme bitince yeniden
        if (FullscreenProbe.ForegroundIsFullscreen()) return;
        nint h = (nint)_bars.Foreground.Foreground.Value;
        if (h == _skipForeground && IsHidden(h)) return;
        if (!Owners().TryGetValue(h, out var g)) return; // geçici, sahipli ya da kabuğun penceresi; masaüstü
        var m = MonitorOf(h);
        if (m is null) return;
        Switch(m, g.Id, activate: 0);
    }

    /// <summary>
    /// <paramref name="incoming"/> uygulaması <paramref name="m"/> monitöründe sahneye gelir. Önceki sahne uygulaması
    /// hemen ekran dışına taşınır, ikisinin küçük resimleri katmanda yer değiştirir, sonra gelen pencereler yerine konur.
    /// </summary>
    private void Switch(MonitorInfo m, string incoming, nint activate)
    {
        var strip = _strips.GetValueOrDefault(m.Handle);
        RECT? fromSlot = strip?.SlotScreenRect(incoming);
        var incomingMoved = _moved.Where(x => Belongs(x.Hwnd, incoming) && MonitorOf((nint)x.Hwnd) == m).ToList();
        string? outgoing = _model.Activate(m.Handle, incoming);
        if (outgoing is null && incomingMoved.Count == 0) return;
        FsTrace.Write($"sahne {m.DeviceName}: {outgoing ?? "-"} → {incoming}");

        var moves = new List<(nint, RECT, RECT)>();
        var outgoingWindows = new List<(nint H, RECT From)>();
        var hide = new List<(nint H, int X, int Y)>();
        if (outgoing != null)
        {
            foreach (var h in WindowsOf(outgoing, m))
                if (!IsHidden(h) && !WindowTracker.IsIconic(h) && WindowMover.TryGetRect(h, out var r))
                    outgoingWindows.Add((h, WindowFrame.Shrink(ToRect(r), WindowFrame.InsetsOf(h))));
            // Önce kayıt, taşıma katman ekrana geldikten sonra: arada bir kare boş sahne görünüyordu.
            hide = PlanHide(outgoing, m);
        }
        RefreshStrips(hide: outgoing is null ? null : (m.Handle, outgoing));
        strip = _strips.GetValueOrDefault(m.Handle);
        if (strip?.SlotScreenRect(outgoing ?? "") is { } toSlot)
            foreach (var (h, from) in outgoingWindows) moves.Add((h, from, toSlot));
        if (fromSlot is { } slot)
            foreach (var x in incomingMoved)
                if (WindowMover.TryGetRect((nint)x.Hwnd, out var r))
                    moves.Add(((nint)x.Hwnd, slot, StageRect(x, r, m)));
        SaveRecords();

        void Done()
        {
            _transition = null;
            foreach (var x in incomingMoved) RestoreOne(x, m);
            SaveRecords();
            _strips.GetValueOrDefault(m.Handle)?.SetHidden(null);
            if (activate != 0 && WindowMover.Exists(activate)) Foreground.TryActivate((HWND)activate);
            if (_enabled) _settle.Start(); // geçiş sırasında başka bir uygulama öne geldiyse
        }

        if (moves.Count == 0) { ApplyHide(hide); Done(); return; }
        _transition = new StageTransition(_host, StageTransition.LayerRect(m.Bounds, WorkArea(m)), moves, Done);
        ApplyHide(hide);
    }

    // ---- Küçültme ----

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnMinimizeEvent(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _instance is not { } self) return;
        nint h = (nint)hwnd.Value;
        self.Guard(() =>
        {
            if (!self._enabled) return;
            self._minimizing.Add(h);
            self._minimizeSettle.Stop();
            self._minimizeSettle.Start();
        });
    }

    private void OnMinimizeSettled()
    {
        var pending = _minimizing.ToList();
        _minimizing.Clear();
        foreach (var h in pending) OnMinimized(h);
        if (!_enabled) return;
        // Görünmeyen pencereye klavye gitmesin: masaüstü öne gelir (olmazsa pencere yine de sahneye getirilmez).
        nint fg = (nint)_bars.Foreground.Foreground.Value;
        if (IsHidden(fg))
        {
            _skipForeground = fg;
            var desktop = PInvoke.FindWindow("Progman", null);
            if (!desktop.IsNull) Foreground.TryActivate(desktop);
        }
        _settle.Start();
    }

    /// <summary>
    /// Mac'teki gibi küçültülen pencere Dock'a değil şeride iner: sahnedeki uygulamanın son görünür penceresi
    /// küçültülünce pencere ekran dışında yeniden açılır (canlı resmi çizilsin), uygulama şeridin başına geçer, resmi
    /// şeritte görünür (Windows küçültmeyi zaten canlandırdı). Uygulamanın sahnede başka penceresi varsa sıradan
    /// küçültme (şerit uygulama başına). Ardından Windows'un öne getirdiği pencerenin uygulaması sahneye gelir.
    /// </summary>
    private void OnMinimized(nint h)
    {
        if (!_enabled || _transition != null || !WindowTracker.IsIconic(h)) return; // bu arada geri açıldıysa
        if (!Owners().TryGetValue(h, out var g) || IsHidden(h) || MonitorOf(h) is not { } m) return;
        if (_model.StageApp(m.Handle) != g.Id) return;
        if (WindowsOf(g.Id, m).Any(x => x != h && !WindowTracker.IsIconic(x) && !IsHidden(x))) return;
        var monitors = _bars.Monitors.Monitors;
        var rects = monitors.Select(x => x.Bounds).ToList();
        int home = monitors.ToList().IndexOf(m);
        if (WindowMover.UnminimizeOffscreen(h, r => StageGeometry.OffscreenSpot(r, rects, home)) is not { } rec) return;
        _moved.Add(rec);
        _model.Vacate(m.Handle);
        SaveRecords();
        FsTrace.Write($"sahne {m.DeviceName}: {g.Id} küçültüldü → şerit ({rec.Left},{rec.Top} → {rec.OffLeft},{rec.OffTop})");
        RefreshStrips();
    }

    /// <summary>
    /// Pencerenin sahnedeki görünen çerçevesi: eski köşesi ve şimdiki boyutu; büyütülmüşse (ya da büyütülmüş açılacaksa)
    /// çalışma alanı.
    /// </summary>
    private static RECT StageRect(MovedWindow x, CoreRect current, MonitorInfo m)
    {
        nint h = (nint)x.Hwnd;
        if (x.Minimized ? x.Maximized : WindowMover.IsMaximized(h)) return ToRect(WorkArea(m));
        var win = new RECT { left = x.Left, top = x.Top, right = x.Left + current.Width, bottom = x.Top + current.Height };
        return WindowFrame.Shrink(win, WindowFrame.InsetsOf(h));
    }

    private void OnStripClicked(MonitorInfo m, string appId)
    {
        if (!_enabled || _transition != null) return;
        // Öne getirilecek pencere: o monitördeki en üstteki (ekran dışındakiler Z sırasını korur).
        nint top = WindowsOf(appId, m).FirstOrDefault();
        Switch(m, appId, activate: top);
    }

    // ---- Pencereler ----

    private void HideApp(string appId, MonitorInfo m) => ApplyHide(PlanHide(appId, m));

    /// <summary>Uygulamanın sahnedeki pencerelerini kaydeder ve ekran dışı yerlerini döner (taşımaz).</summary>
    private List<(nint H, int X, int Y)> PlanHide(string appId, MonitorInfo m)
    {
        var monitors = _bars.Monitors.Monitors;
        var rects = monitors.Select(x => x.Bounds).ToList();
        int home = monitors.ToList().IndexOf(m);
        var plan = new List<(nint, int, int)>();
        foreach (var h in WindowsOf(appId, m))
        {
            if (IsHidden(h) || WindowTracker.IsIconic(h) || !WindowMover.TryGetRect(h, out var r)) continue;
            if (StageGeometry.OffscreenSpot(r, rects, home) is not { } spot) continue;
            _moved.Add(new MovedWindow(h, r.Left, r.Top, spot.X, spot.Y));
            plan.Add((h, spot.X, spot.Y));
        }
        return plan;
    }

    private void ApplyHide(List<(nint H, int X, int Y)> plan)
    {
        foreach (var (h, x, y) in plan)
            if (!WindowMover.MoveTo(h, x, y)) _moved = StageRecordStore.Without(_moved, h); // yönetici penceresi: görünür kalır
    }

    private void RestoreOne(MovedWindow x, MonitorInfo? m = null)
    {
        WindowMover.RestoreToStage(x);
        _moved = StageRecordStore.Without(_moved, x.Hwnd);
        _escapes.Remove((nint)x.Hwnd);
        // Pencere ekran dışındayken çalışma alanı değiştiyse (dock başka monitöre geçti, önceki sürümde şerit yer
        // ayırıyordu) büyütülmüş pencere eski boyutunda kalıyor (ölçüldü): sahneye dönünce çalışma alanına sığdırılır.
        nint h = (nint)x.Hwnd;
        if (WindowMover.Exists(h) && WindowMover.IsMaximized(h) && (m ?? MonitorOf(h)) is { } mon)
        {
            var win = WindowFrame.Grow(ToRect(WorkArea(mon)), WindowFrame.InsetsOf(h));
            WindowMover.SetRect(h, win.left, win.top, win.right - win.left, win.bottom - win.top);
        }
    }

    private void SaveRecords()
    {
        try { _store.Save(_moved); }
        catch (Exception e) { _host.LogError(e); }
    }

    /// <summary>Pencere → uygulama grubu (dock'un saydığı uygulama pencereleri).</summary>
    private Dictionary<nint, WindowTracker.AppGroup> Owners()
    {
        var d = new Dictionary<nint, WindowTracker.AppGroup>();
        foreach (var g in _dock.Tracker.Groups)
            foreach (var h in g.Windows) d[h] = g;
        return d;
    }

    private bool Belongs(long hwnd, string appId) =>
        _dock.Tracker.Groups.FirstOrDefault(g => g.Id == appId) is { } g && g.Windows.Contains((nint)hwnd);

    /// <summary>Uygulamanın bu monitördeki pencereleri, Z sırasında üstten alta.</summary>
    private List<nint> WindowsOf(string appId, MonitorInfo m)
    {
        if (_dock.Tracker.Groups.FirstOrDefault(g => g.Id == appId) is not { } g) return [];
        var z = WindowTracker.TopLevelZOrder();
        return g.Windows.Where(h => MonitorOf(h) == m).OrderBy(h => { int i = z.IndexOf(h); return i < 0 ? int.MaxValue : i; }).ToList();
    }

    /// <summary>Pencerenin monitörü; ekran dışındaysa taşınmadan önceki yerine göre.</summary>
    private MonitorInfo? MonitorOf(nint h)
    {
        var monitors = _bars.Monitors.Monitors;
        if (monitors.Count == 0) return null;
        if (_moved.FirstOrDefault(x => x.Hwnd == h) is { Hwnd: not 0 } rec && WindowMover.TryGetRect(h, out var r))
        {
            var original = new CoreRect(rec.Left, rec.Top, rec.Left + r.Width, rec.Top + r.Height);
            return monitors[StageGeometry.NearestMonitor(original, monitors.Select(x => x.Bounds).ToList())];
        }
        nint mon = (nint)PInvoke.MonitorFromWindow((HWND)h, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        return monitors.FirstOrDefault(x => x.Handle == mon);
    }

    // ---- Şeritler ----

    private void RefreshStrips((nint Monitor, string App)? hide = null)
    {
        foreach (var m in _bars.Monitors.Monitors)
        {
            var apps = new List<StripApp>();
            foreach (var id in _model.Strip(m.Handle))
            {
                if (apps.Count >= StageModel.MaxStrip) break;
                var g = _dock.Tracker.Groups.FirstOrDefault(x => x.Id == id);
                var wins = WindowsOf(id, m).Where(IsHidden).ToList();
                if (g is null || wins.Count == 0) continue;
                apps.Add(new StripApp(id, g.ExePath, wins));
            }
            if (!_strips.TryGetValue(m.Handle, out var strip))
            {
                if (apps.Count == 0) continue;
                var mi = m;
                strip = new StageStripWindow(_host, m, _dock.Icons, id => Guard(() => OnStripClicked(mi, id)));
                _strips[m.Handle] = strip;
            }
            strip.SetApps(apps, WorkArea(m));
            if (hide is { } hd && hd.Monitor == m.Handle) strip.SetHidden(hd.App);
        }
    }

    private static CoreRect WorkArea(MonitorInfo m)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo((HMONITOR)m.Handle, ref mi)) return m.Bounds;
        return new CoreRect(mi.rcWork.left, mi.rcWork.top, mi.rcWork.right, mi.rcWork.bottom);
    }

    // ---- Değişiklikler ----

    private void OnAppsChanged()
    {
        if (!_enabled) return;
        Guard(() =>
        {
            int before = _moved.Count;
            // Kapanan pencereler kayıttan düşer. Gizlenen (tepsiye küçülen) pencerenin kaydı kalır: yeniden
            // göründüğünde şeritte uygulaması yoksa eski yerine konur, yoksa ekran dışında görünmez kalırdı.
            _moved = _moved.Where(x => WindowMover.Exists((nint)x.Hwnd)).ToList();
            var owners = Owners();
            foreach (var x in _moved.ToList())
            {
                if (!owners.TryGetValue((nint)x.Hwnd, out var g) || MonitorOf((nint)x.Hwnd) is not { } wm) continue;
                if (_transition is null && !_model.Strip(wm.Handle).Contains(g.Id)) RestoreOne(x); // geçişte gelen pencereler bekler
            }
            foreach (var m in _bars.Monitors.Monitors)
            {
                foreach (var id in _model.Strip(m.Handle).ToList())
                    if (!WindowsOf(id, m).Any(IsHidden)) _model.Remove(m.Handle, id);
                if (_model.StageApp(m.Handle) is { } stage && WindowsOf(stage, m).Count == 0) _model.Remove(m.Handle, stage);
            }
            if (_moved.Count != before) SaveRecords();
            if (_transition is null)
            {
                RefreshStrips();
                // Yeni açılan pencere listeye ön plan olayından sonra girer (150 ms birleştirme): yeniden değerlendir.
                _settle.Start();
            }
        });
    }

    private void OnMonitorsChanged()
    {
        if (!_enabled) return;
        Guard(() =>
        {
            _transition?.Finish();
            RestoreEverything();
            _host.After(TimeSpan.FromSeconds(2), () => Guard(() => { if (_enabled) Distribute(); }));
        });
    }

    // ---- Denetim ----

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(POINT* p);

    /// <summary>
    /// macOS'taki gibi: şerit, sahnedeki bir pencere küçük resimlerine değmiyorsa açık; değiyorsa sola kayıp gizlenir,
    /// fare sol kenarda bekleyince pencerenin üstünde açılır, fare şeritten ayrılınca yine gizlenir. Tam ekranda kapalı.
    /// </summary>
    private void Watch()
    {
        if (_strips.Count == 0 || _transition is not null) return; // geçişte şerit olduğu gibi kalır
        POINT pt;
        bool havePoint = GetCursorPos(&pt);
        long now = _clock.ElapsedMilliseconds;
        foreach (var strip in _strips.Values)
        {
            var m = strip.Monitor;
            bool fullscreen = _bars.Bars.FirstOrDefault(b => b.Monitor.Handle == m.Handle)?.IsFullscreenHidden == true;
            if (!strip.HasApps || fullscreen) { strip.Reveal.Reset(); strip.SetVisible(false); continue; }
            if (!Covered(strip)) { strip.Reveal.Reset(); strip.SetVisible(true); continue; }
            var r = strip.RestBounds;
            bool inBand = havePoint && pt.Y >= r.top && pt.Y < r.bottom;
            bool atEdge = inBand && pt.X >= m.Bounds.Left && pt.X <= m.Bounds.Left + 1;
            bool over = inBand && strip.IsVisible && pt.X >= r.left && pt.X < r.right;
            strip.SetVisible(strip.Reveal.Update(now, atEdge, over));
        }
    }

    /// <summary>Sahnedeki (ekranda, küçültülmemiş) bir uygulama penceresinin görünen çerçevesi küçük resimlere değiyor mu.</summary>
    private bool Covered(StageStripWindow strip)
    {
        if (strip.ContentScreenRect is not { } c) return false;
        foreach (var g in _dock.Tracker.Groups)
            foreach (var h in g.Windows)
            {
                if (IsHidden(h) || !PInvoke.IsWindowVisible((HWND)h) || WindowTracker.IsIconic(h) || !WindowMover.TryGetRect(h, out var r)) continue;
                var f = WindowFrame.Shrink(ToRect(r), WindowFrame.InsetsOf(h));
                if (f.left < c.right && f.right > c.left && f.top < c.bottom && f.bottom > c.top) return true;
            }
        return false;
    }

    private void EverySecond()
    {
        if (_transition is not null) return;
        CheckHidden();
        // Çalışma alanı sonradan değişebilir (dock tam ekrandan sonra geç yer alır): şerit boyu güncellensin.
        // Değişmeyen yuvalar yeniden kurulmaz.
        RefreshStrips();
    }

    /// <summary>
    /// Ekran dışındaki pencere kendiliğinden ekrana döndüyse (uygulama ya da Windows taşıdı; 2026-12-16'da Claude
    /// penceresi ana monitörde büyütülmüş göründü) yeniden saklanır; üçüncüsünde bırakılır, uygulama şeritten düşer.
    /// </summary>
    private void CheckHidden()
    {
        var monitors = _bars.Monitors.Monitors;
        bool dropped = false;
        foreach (var x in _moved.ToList())
        {
            nint h = (nint)x.Hwnd;
            if (!WindowMover.TryGetRect(h, out var r) || WindowTracker.IsIconic(h)) continue;
            if (r.Left == x.OffLeft && r.Top == x.OffTop) continue;
            if (!monitors.Any(mon => r.Left < mon.Bounds.Right && r.Right > mon.Bounds.Left && r.Top < mon.Bounds.Bottom && r.Bottom > mon.Bounds.Top)) continue;
            int n = _escapes[h] = _escapes.GetValueOrDefault(h) + 1;
            if (n <= 2 && WindowMover.MoveTo(h, x.OffLeft, x.OffTop))
            {
                FsTrace.Write($"sahne: ekran dışındaki pencere geri gelmiş ({r.Left},{r.Top}), yeniden saklandı");
                continue;
            }
            FsTrace.Write($"sahne: pencere ekran dışında durmuyor ({r.Left},{r.Top}), bırakıldı");
            _moved = StageRecordStore.Without(_moved, x.Hwnd);
            _escapes.Remove(h);
            dropped = true;
        }
        foreach (var h in _escapes.Keys.ToList()) if (!_moved.Any(x => x.Hwnd == h)) _escapes.Remove(h);
        if (dropped) { SaveRecords(); OnAppsChanged(); }
    }

    private static RECT ToRect(CoreRect r) => new() { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom };

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _host.CommandReceived -= OnCommand;
        _bars.Foreground.Changed -= OnForegroundChanged;
        _dock.Tracker.Changed -= OnAppsChanged;
        _bars.Monitors.Changed -= OnMonitorsChanged;
        if (!_minimizeHook.IsNull) PInvoke.UnhookWinEvent(_minimizeHook);
        _poll.Stop();
        _watch.Stop();
        _settle.Stop();
        _minimizeSettle.Stop();
        _transition?.Finish();
        if (_enabled) RestoreEverything(); // ayar açık kalır: sonraki açılışta yeniden dağıtılır
        if (_instance == this) _instance = null;
    }
}
