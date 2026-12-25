using System.Diagnostics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Core.MenuBar;
using TahoeShell.Core.Menus;
using TahoeShell.Hosting;
using TahoeShell.Menus;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace TahoeShell.Dock;

/// <summary>
/// Tek dock'u yönetir (spec 7.5): öğeleri sabitlenmiş + çalışan uygulamalardan kurar, tıklamada başlatır ya da öne
/// getirir, sağ tık menülerini açar, sürükle-bırak ile sabitlemeyi düzenler; fare başka monitörün alt kenarında
/// beklerse dock'u oraya taşır, otomatik gizlemede alt kenara gelince çıkarır, tam ekranda gizler.
/// </summary>
internal sealed unsafe partial class DockController : IDisposable
{
    private const int PollMs = 150, TrashEveryTicks = 20;

    /// <summary>
    /// Windows ikonu beyaz squircle içinde mi (spec 7.6). Kullanıcı 2026-11-13'te kutusuz istedi: ikon tam boyutta, kutusuz.
    /// Olmazsa sıradaki deneme temaya uyan cam kutu.
    /// </summary>
    private const bool SquircleWindowsIcons = false;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetCursorPos(POINT* p);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromPoint(POINT p, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ShowWindow(nint h, int cmd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PostMessageW(nint h, uint msg, nint w, nint l);

    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly WindowTracker _tracker;
    private readonly DockIcons _icons;
    private readonly DockEdgeDwell _dwell = new();
    private readonly Windows.System.DispatcherQueueTimer _poll;
    private readonly Dictionary<string, string> _labels = [];
    private DockWindow? _window;
    private nint _monitorHandle;
    private bool _trashFull;
    private int _ticks;

    public DockController(ShellHost host, MenuBarManager bars, string dataDir)
    {
        _host = host;
        _bars = bars;
        _tracker = new WindowTracker(host);
        _icons = new DockIcons(host, dataDir);
        _trashFull = _icons.TrashFull();
        _tracker.Changed += Rebuild;
        _icons.Changed += Rebuild;
        bars.BarsRebuilt += OnBarsRebuilt;
        bars.Foreground.Changed += CheckFullscreenSoon;
        bars.Foreground.Moved += CheckFullscreenSoon;
        MenuBarWindow.FullscreenStateChanged += CheckFullscreenSoon;
        Recreate();

        _poll = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _poll.Interval = TimeSpan.FromMilliseconds(PollMs);
        _poll.Tick += (_, _) => Guard(Poll);
        _poll.Start();
    }

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { _host.LogError(e); }
    }

    private MonitorInfo? MonitorByHandle(nint h) => _bars.Monitors.Monitors.FirstOrDefault(m => m.Handle == h);

    /// <summary>Dock'u (yeniden) kurar: monitör düzeni değişti ya da dock başka monitöre taşınıyor.</summary>
    private void Recreate()
    {
        var monitor = MonitorByHandle(_monitorHandle)
            ?? _bars.Monitors.Monitors.FirstOrDefault(m => m.IsPrimary)
            ?? _bars.Monitors.Monitors.FirstOrDefault();
        if (monitor is null) return;
        _window?.Dispose();
        _monitorHandle = monitor.Handle;
        Hosting.FsTrace.Write($"dock kuruluyor @{monitor.Bounds.Left},{monitor.Bounds.Top}");
        var cfg = _host.Config;
        var w = new DockWindow(_host, monitor, cfg.Magnification, cfg.AutoHideDock);
        w.Clicked += e => Guard(() => OnClicked(e));
        w.ContextRequested += (e, p) => Guard(() => OnContext(e, p));
        // Sıra yalnızca sabitlenmişler arasında sayılır (Uygulamalar öğesi sabit listede değil, sayılmaz).
        w.Reordered += (id, i) => Guard(() => SavePinned(DockItems.Move(_host.Config.PinnedApps, id, i)));
        w.DraggedOut += id => Guard(() => SavePinned(DockItems.Unpin(_host.Config.PinnedApps, id)));
        _window = w;
        Rebuild();
        CheckFullscreenSoon();
    }

    // ---- Öğeler ----

    private void Rebuild()
    {
        if (_window is null) return;
        var cfg = _host.Config;
        var groups = _tracker.Groups;
        bool dirty = false;
        foreach (var g in groups)
        {
            if (!cfg.PinnedApps.Any(p => DockItems.IdFor(p) == g.Id)) continue;
            if (!Path.GetFileName(g.ExePath).Equals(g.Id, StringComparison.OrdinalIgnoreCase)) continue; // yardımcı süreç
            if (cfg.AppPaths.TryGetValue(g.Id, out var known) && string.Equals(known, g.ExePath, StringComparison.OrdinalIgnoreCase)) continue;
            cfg.AppPaths[g.Id] = g.ExePath;
            dirty = true;
        }
        if (dirty) Save();

        var entries = new List<DockEntry>();
        foreach (var app in DockItems.Merge(cfg.PinnedApps, groups.Select(g => g.Id).ToList()))
        {
            string? path = PathFor(app.Id);
            string? iconFrom = KnownApps.For(app.Id)?.IconPath is { } ip && File.Exists(ip) ? ip : path ?? Group(app.Id)?.ExePath;
            var src = _icons.Resolve(app.Id, iconFrom);
            entries.Add(new DockEntry(DockKind.App, app.Id, src, SquircleWindowsIcons && src.NeedsSquircle, app.Running, app.Pinned, Label(app.Id, path)));
        }
        // Uygulamalar (Tahoe'daki gibi ikinci sırada, Finder'ın yanında); sabit, kaldırılamaz.
        entries.Insert(Math.Min(1, entries.Count),
            new DockEntry(DockKind.App, DockIconNames.AppsId, _icons.Resolve(DockIconNames.AppsId, null), false, false, false, "Uygulamalar"));
        entries.Add(new DockEntry(DockKind.Separator, "sep", default, false, false, false, ""));
        entries.Add(new DockEntry(DockKind.Stack, DockIconNames.DownloadsId, _icons.Resolve(DockIconNames.DownloadsId, null), false, false, false, "İndirilenler"));
        entries.Add(new DockEntry(DockKind.Trash, "trash", _icons.Trash(_trashFull), false, false, false, "Çöp Kutusu"));
        _window.SetItems(entries);
    }

    /// <summary>İndirilenler: en yeni dosyalar (tıklayınca açılır), sonra klasörü açma.</summary>
    private void StackItems(List<MenuItem> items)
    {
        string folder = DownloadsFolder();
        items.Add(new MenuItem("İndirilenler", IsHeader: true));
        items.Add(MenuItem.Separator);
        var now = DateTime.Now;
        IReadOnlyList<StackRules.Entry> newest = [];
        try
        {
            var di = new DirectoryInfo(folder);
            newest = StackRules.Newest(di.EnumerateFileSystemInfos()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .Select(f => new StackRules.Entry(f.FullName, f.Name, f.LastWriteTime, f is DirectoryInfo)));
        }
        catch (Exception ex) { _host.LogError(ex); }
        if (newest.Count == 0) items.Add(new MenuItem("Klasör boş", IsEnabled: false));
        foreach (var f in newest)
        {
            string path = f.Path;
            items.Add(new MenuItem(StackRules.Shorten(f.Name), () => Start(path, null), Shortcut: StackRules.Ago(f.Modified, now)));
        }
        items.Add(MenuItem.Separator);
        items.Add(new MenuItem("Gezgin'de Aç", () => Start("explorer.exe", $"\"{folder}\"")));
    }

    /// <summary>Kullanıcının İndirilenler klasörü (taşınmışsa yeni yeri; kayıt defterindeki bilinen klasör).</summary>
    private static string DownloadsFolder()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            if (k?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") is string v)
            {
                string p = Environment.ExpandEnvironmentVariables(v);
                if (Directory.Exists(p)) return p;
            }
        }
        catch { /* varsayılana düş */ }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    private WindowTracker.AppGroup? Group(string id) => _tracker.Groups.FirstOrDefault(g => g.Id == id);

    /// <summary>Uygulamanın exe yolu: çalışan pencerenin süreci, sabitlenmiş tam yol, görülmüş yol, bilinen yer, App Paths.</summary>
    private string? PathFor(string id)
    {
        if (Group(id) is { } g && Path.GetFileName(g.ExePath).Equals(id, StringComparison.OrdinalIgnoreCase)) return g.ExePath;
        var pinned = _host.Config.PinnedApps.FirstOrDefault(p => DockItems.IdFor(p) == id);
        if (pinned != null && Path.IsPathRooted(pinned) && File.Exists(pinned)) return pinned;
        if (_host.Config.AppPaths.TryGetValue(id, out var seen))
        {
            if (File.Exists(seen)) return seen;
            if (CurrentStorePath(seen) is { } updated)
            {
                _host.Config.AppPaths[id] = updated;
                Save();
                return updated;
            }
        }
        if (KnownApps.For(id)?.Paths.FirstOrDefault(File.Exists) is { } known) return known;
        if (DockItems.IsUri(id)) return null;
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + id);
                if (key?.GetValue(null) is string p && File.Exists(p.Trim('"'))) return p.Trim('"');
            }
            catch (Exception) { }
        }
        return null;
    }

    /// <summary>
    /// Güncellenen Mağaza uygulamasının yeni sürümdeki exe'si. Bulunmazsa başlatma çıplak exe adına düşüyordu:
    /// claude.exe PATH'teki terminal sürümünü açıyor, chatgpt.exe hiç açılmıyordu.
    /// </summary>
    private string? CurrentStorePath(string oldPath)
    {
        if (StorePath.Parse(oldPath) is not { } store) return null;
        try
        {
            foreach (var pkg in new Windows.Management.Deployment.PackageManager().FindPackagesForUser(string.Empty, store.FamilyName))
            {
                string path = Path.Combine(pkg.InstalledPath, store.Relative);
                if (File.Exists(path)) return path;
            }
        }
        catch (Exception e) { _host.LogError(e); }
        return null;
    }

    private string Label(string id, string? path)
    {
        if (_labels.TryGetValue(id, out var cached)) return cached;
        string label;
        if (id == "ms-settings:") label = "Ayarlar";
        else if (id == "explorer.exe") label = "Dosya Gezgini";
        else if (path != null)
        {
            string? desc = null;
            try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception) { }
            label = AppName.Display(path, desc);
        }
        else
        {
            string stem = Path.GetFileNameWithoutExtension(id);
            return stem.Length == 0 ? id : char.ToUpperInvariant(stem[0]) + stem[1..]; // yol bulununca yeniden hesaplanır
        }
        return _labels[id] = label;
    }

    private void Save()
    {
        try { _host.ConfigStore.Save(_host.Config); }
        catch (Exception e) { _host.LogError(e); }
    }

    private void SavePinned(List<string> pinned)
    {
        _host.Config.PinnedApps = pinned;
        Save();
        Rebuild();
    }

    // ---- Tıklama ----

    private void OnClicked(DockEntry e)
    {
        if (e.Kind == DockKind.Trash) { Start("explorer.exe", "shell:RecycleBinFolder"); return; }
        if (e.Id == DockIconNames.AppsId) { AppsRequested?.Invoke(); return; }
        if (Group(e.Id) is { } g) { Activate(g.Windows); return; }
        if (Launch(e.Id)) _window?.Bounce(e.Id);
    }

    private static void Activate(IReadOnlyList<nint> windows)
    {
        // EnumWindows sırası üstten alta: alttan başlayıp en üsttekini en son öne al.
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            nint h = windows[i];
            if (WindowTracker.IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
            Foreground.TryActivate((HWND)h);
        }
    }

    private bool Launch(string id)
    {
        if (DockItems.IsUri(id)) return Start(id, null);
        if (KnownApps.For(id) is { LaunchPath: { } lp } k && File.Exists(lp)) return Start(lp, k.LaunchArgs);
        string? path = PathFor(id);
        if (path != null) return Start(path, null);
        return Start(id, null); // App Paths (ör. chrome.exe)
    }

    private bool Start(string file, string? args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = true };
            if (args != null) psi.Arguments = args;
            if (Path.IsPathRooted(file)) psi.WorkingDirectory = Path.GetDirectoryName(file);
            Process.Start(psi)?.Dispose();
            _tracker.Refresh();
            return true;
        }
        catch (Exception ex)
        {
            _host.LogError(new InvalidOperationException($"Dock: '{file}' başlatılamadı", ex));
            return false;
        }
    }

    // ---- Menüler ----

    /// <summary>Dock'taki Uygulamalar öğesine tıklandı (Spotlight'ın uygulama ızgarası açılır).</summary>
    public event Action? AppsRequested;

    /// <summary>Dock ve Spotlight aynı ikon çözücüyü paylaşır (Tahoe ikon klasörü, çıkarılan Windows ikonları).</summary>
    public DockIcons Icons => _icons;

    /// <summary>Çalışan uygulamalar ve pencereleri (uygulama değiştirici, Mission Control).</summary>
    public WindowTracker Tracker => _tracker;

    /// <summary>Uygulamanın tüm pencerelerini öne getirir (küçültülmüşse geri açar).</summary>
    public static void ActivateWindows(IReadOnlyList<nint> windows) => Activate(windows);

    private void OnContext(DockEntry? e, System.Drawing.Point anchor)
    {
        if (_window is null) return;
        if (e?.Id == DockIconNames.AppsId) return; // kabuğun kendi öğesi: menüsü yok
        var cfg = _host.Config;
        var items = new List<MenuItem>();
        if (e is null)
        {
            items.Add(new MenuItem("Büyütme", () => { cfg.Magnification = !cfg.Magnification; Save(); _window!.Magnify = cfg.Magnification; }, IsChecked: cfg.Magnification));
            items.Add(new MenuItem("Otomatik Gizle", () => { cfg.AutoHideDock = !cfg.AutoHideDock; Save(); _window!.AutoHide = cfg.AutoHideDock; }, IsChecked: cfg.AutoHideDock));
        }
        else if (e.Kind == DockKind.Stack)
        {
            StackItems(items);
        }
        else if (e.Kind == DockKind.Trash)
        {
            items.Add(new MenuItem("Aç", () => Start("explorer.exe", "shell:RecycleBinFolder")));
            items.Add(MenuItem.Separator);
            items.Add(new MenuItem("Çöp Kutusunu Boşalt…", () => { _icons.EmptyTrash((nint)_window!.Handle.Value); RefreshTrash(); }, IsEnabled: _trashFull));
        }
        else
        {
            var g = Group(e.Id);
            if (g != null)
            {
                foreach (var h in g.Windows)
                {
                    string title = WindowTracker.Title(h);
                    if (title.Length > 60) title = title[..59] + "…";
                    nint hw = h;
                    items.Add(new MenuItem(title, () => Activate([hw])));
                }
                items.Add(MenuItem.Separator);
            }
            items.Add(e.Pinned
                ? new MenuItem("Dock'tan Kaldır", () => SavePinned(DockItems.Unpin(cfg.PinnedApps, e.Id)))
                : new MenuItem("Dock'ta Tut", () =>
                {
                    if (g != null) cfg.AppPaths[e.Id] = g.ExePath;
                    SavePinned(DockItems.Pin(cfg.PinnedApps, e.Id));
                }));
            if (PathFor(e.Id) is { } path)
                items.Add(new MenuItem("Dosya Konumunda Göster", () => Start("explorer.exe", $"/select,\"{path}\"")));
            if (g != null)
            {
                items.Add(MenuItem.Separator);
                items.Add(new MenuItem("Çıkış", () => { foreach (var h in g.Windows) PostMessageW(h, 0x0010 /*WM_CLOSE*/, 0, 0); }));
                // Gezgin'i öldürmek masaüstünü de kapatır: onda yalnızca Çıkış var.
                if (!g.Id.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
                    items.Add(new MenuItem("Görevi Sonlandır", () => EndTask(g)));
            }
        }
        MenuWindow.Show(_host, items, anchor, _window.Monitor, PInvoke.GetForegroundWindow(), above: true);
    }

    /// <summary>Görev Yöneticisi'ndeki "Görevi sonlandır": pencerelerin süreçlerini alt süreçleriyle birlikte zorla kapatır.
    /// Yönetici olarak çalışan bir uygulamaya erişim reddedilirse sessizce geçilir.</summary>
    private static void EndTask(WindowTracker.AppGroup g)
    {
        var pids = WindowTracker.ProcessIds(g.Windows);
        uint me = (uint)Environment.ProcessId;
        pids.Remove(me);
        Task.Run(() =>
        {
            foreach (var pid in pids)
            {
                try
                {
                    using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                    p.Kill(entireProcessTree: true);
                }
                catch (Exception) { } // çoktan kapandı ya da erişim yok
            }
        });
    }

    // ---- Yoklama: monitör geçişi, otomatik gizle, çöp kutusu ----

    private void Poll()
    {
        if (_window is null) return;
        if (++_ticks % TrashEveryTicks == 0) RefreshTrash();
        _window.EnsureReserved();
        POINT pt;
        if (!GetCursorPos(&pt)) return;
        nint mon = MonitorFromPoint(pt, 2 /*NEAREST*/);
        var info = MonitorByHandle(mon);
        if (info is null) return;
        bool atEdge = pt.Y >= info.Bounds.Bottom - 2;
        if (_dwell.Update(mon, atEdge, Environment.TickCount64, _monitorHandle) is { } target && !MenuWindow.IsOpen)
        {
            _monitorHandle = target;
            Recreate();
            return;
        }
        if (atEdge && mon == _monitorHandle) _window.RevealIfHidden();
    }

    private void RefreshTrash()
    {
        bool full = _icons.TrashFull();
        if (full == _trashFull) return;
        _trashFull = full;
        Rebuild();
    }

    /// <summary>
    /// Dock'un monitörü değişmediyse yeniden kurulmaz (bkz. MenuBarManager.RebuildChanged): oyun başka monitörün
    /// çözünürlüğünü değiştirdiğinde yeniden kaydolan dock'un yerini Explorer uygulamıyordu.
    /// </summary>
    private void OnBarsRebuilt()
    {
        if (_window is not null && _bars.Monitors.Monitors.Contains(_window.Monitor)) { CheckFullscreenSoon(); return; }
        Recreate();
    }

    private void CheckFullscreenSoon() => _host.Post(() =>
    {
        if (_window is null) return;
        var bar = _bars.Bars.FirstOrDefault(b => b.Monitor.Handle == _window.Monitor.Handle);
        _window.SetFullscreenHidden(bar?.IsFullscreenHidden == true);
    });

    public void Dispose()
    {
        _poll.Stop();
        _tracker.Changed -= Rebuild;
        _icons.Changed -= Rebuild;
        _bars.BarsRebuilt -= OnBarsRebuilt;
        _bars.Foreground.Changed -= CheckFullscreenSoon;
        _bars.Foreground.Moved -= CheckFullscreenSoon;
        MenuBarWindow.FullscreenStateChanged -= CheckFullscreenSoon;
        _window?.Dispose();
        _window = null;
        _tracker.Dispose();
        _icons.Dispose();
    }
}
