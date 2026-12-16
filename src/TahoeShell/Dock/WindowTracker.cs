using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Hosting;

namespace TahoeShell.Dock;

/// <summary>
/// Çalışan uygulamalar: görev çubuğunun kurallarına uyan üst düzey pencereler (<see cref="AppWindowRule"/>), exe adına
/// göre gruplanmış (UWP çerçevesinde içteki sürecin exe'si). Yoklama yok: SetWinEventHook olayları (oluştu, yok oldu,
/// göründü, gizlendi, cloak) 150 ms birleştirilip pencereler yeniden sayılır.
/// </summary>
internal sealed unsafe partial class WindowTracker : IDisposable
{
    public sealed record AppGroup(string Id, string ExePath, IReadOnlyList<nint> Windows);

    private const uint EVENT_OBJECT_CREATE = 0x8000, EVENT_OBJECT_HIDE = 0x8003, EVENT_OBJECT_CLOAKED = 0x8017,
        EVENT_OBJECT_UNCLOAKED = 0x8018, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint min, uint max, nint mod, delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void> proc, uint pid, uint tid, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnhookWinEvent(nint hook);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> cb, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumChildWindows(nint parent, delegate* unmanaged[Stdcall]<nint, nint, int> cb, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool IsIconic(nint h);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint h, uint cmd);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial nint GetWindowLongPtr(nint h, int index);
    [LibraryImport("user32.dll")] private static partial int GetWindowTextLengthW(nint h);
    [LibraryImport("user32.dll")] private static partial int GetWindowTextW(nint h, char* buf, int max);
    [LibraryImport("user32.dll")] private static partial int GetClassNameW(nint h, char* buf, int max);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint h, out uint pid);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint h, uint attr, void* value, uint size);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageNameW(nint p, uint flags, char* buf, ref uint size);

    private static WindowTracker? _instance;
    private readonly ShellHost _host;
    private readonly nint _hookA, _hookB;
    private readonly Windows.System.DispatcherQueueTimer _debounce;
    private readonly Dictionary<uint, string> _paths = [];
    private List<AppGroup> _groups = [];
    private readonly List<string> _order = [];
    private static List<nint>? _enumTarget;
    private static nint _childFound;
    private static uint _childPid;

    public IReadOnlyList<AppGroup> Groups => _groups;

    /// <summary>Çalışan uygulama kümesi ya da pencereleri değişti.</summary>
    public event Action? Changed;

    public WindowTracker(ShellHost host)
    {
        _host = host;
        _instance = this;
        _debounce = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(150);
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) =>
        {
            try { Rescan(); }
            catch (Exception e) { _host.LogError(e); }
        };
        _hookA = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE, 0, &OnEvent, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        _hookB = SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, 0, &OnEvent, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        Rescan();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || _instance is not { } t) return; // yalnızca pencerenin kendisi
        try { t._debounce.Start(); }
        catch (Exception) { }
    }

    /// <summary>Hemen yeniden say (ör. dock bir uygulamayı başlattı).</summary>
    public void Refresh() => _debounce.Start();

    /// <summary>Üst düzey pencereler, üstten alta (uygulama değiştirici en son kullanılan sırası için).</summary>
    public static List<nint> TopLevelZOrder()
    {
        var all = new List<nint>();
        _enumTarget = all;
        EnumWindows(&CollectTop, 0);
        _enumTarget = null;
        return all;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int CollectTop(nint h, nint l)
    {
        _enumTarget?.Add(h);
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int FindForeignChild(nint h, nint l)
    {
        GetWindowThreadProcessId(h, out uint pid);
        if (pid != (uint)l) { _childFound = h; _childPid = pid; return 0; }
        return 1;
    }

    private void Rescan()
    {
        var all = new List<nint>();
        _enumTarget = all;
        EnumWindows(&CollectTop, 0);
        _enumTarget = null;

        uint me = (uint)Environment.ProcessId;
        var byId = new Dictionary<string, (string Path, List<nint> Windows)>();
        var live = new HashSet<uint>();
        foreach (var h in all)
        {
            if (!IsApp(h)) continue;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == me) continue;
            string? path = PathOf(pid);
            if (path != null && Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                _childFound = 0;
                EnumChildWindows(h, &FindForeignChild, (nint)pid);
                if (_childFound == 0) continue; // askıya alınmış UWP: içerik yok
                pid = _childPid;
                path = PathOf(pid);
            }
            if (path == null) continue;
            live.Add(pid);
            string id = KnownApps.CanonicalId(DockItems.IdFor(path));
            if (!byId.TryGetValue(id, out var g)) byId[id] = g = (path, []);
            g.Windows.Add(h);
        }
        foreach (var pid in _paths.Keys.Where(p => !live.Contains(p)).ToList()) _paths.Remove(pid);

        foreach (var id in byId.Keys) if (!_order.Contains(id)) _order.Add(id);
        _order.RemoveAll(id => !byId.ContainsKey(id));
        var groups = _order.Select(id => new AppGroup(id, byId[id].Path, byId[id].Windows)).ToList();
        bool same = groups.Count == _groups.Count && groups.Zip(_groups).All(p => p.First.Id == p.Second.Id
            && p.First.Windows.SequenceEqual(p.Second.Windows));
        _groups = groups;
        if (!same) Changed?.Invoke();
    }

    /// <summary>Pencerelerin sahibi olan süreçler (UWP çerçevesinde içteki uygulama süreci; çerçeve sürecinin kendisi asla).</summary>
    public static List<uint> ProcessIds(IReadOnlyList<nint> windows)
    {
        var pids = new List<uint>();
        char* cls = stackalloc char[64];
        foreach (var h in windows)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0) continue;
            int n = GetClassNameW(h, cls, 64);
            if (new string(cls, 0, Math.Max(n, 0)) == "ApplicationFrameWindow")
            {
                _childFound = 0;
                EnumChildWindows(h, &FindForeignChild, (nint)pid);
                if (_childFound == 0) continue; // askıya alınmış UWP: çerçeveyi (tüm UWP'leri) öldürme
                pid = _childPid;
            }
            if (!pids.Contains(pid)) pids.Add(pid);
        }
        return pids;
    }

    private static bool IsApp(nint h)
    {
        long ex = GetWindowLongPtr(h, GWL_EXSTYLE);
        int cloaked = 0;
        DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, &cloaked, sizeof(int));
        char* cls = stackalloc char[64];
        int n = GetClassNameW(h, cls, 64);
        return AppWindowRule.IsAppWindow(IsWindowVisible(h), GetWindow(h, 4 /*GW_OWNER*/) != 0, (ex & WS_EX_TOOLWINDOW) != 0,
            (ex & WS_EX_APPWINDOW) != 0, cloaked != 0, (ex & WS_EX_NOACTIVATE) != 0, GetWindowTextLengthW(h),
            new string(cls, 0, Math.Max(n, 0)));
    }

    private string? PathOf(uint pid)
    {
        if (_paths.TryGetValue(pid, out var p)) return p;
        nint proc = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
        if (proc == 0) return null;
        try
        {
            char* buf = stackalloc char[1024];
            uint size = 1024;
            if (!QueryFullProcessImageNameW(proc, 0, buf, ref size)) return null;
            return _paths[pid] = new string(buf, 0, (int)size);
        }
        finally { CloseHandle(proc); }
    }

    public static string Title(nint h)
    {
        char* buf = stackalloc char[256];
        int n = GetWindowTextW(h, buf, 256);
        return new string(buf, 0, Math.Max(n, 0));
    }

    public void Dispose()
    {
        _debounce.Stop();
        if (_hookA != 0) UnhookWinEvent(_hookA);
        if (_hookB != 0) UnhookWinEvent(_hookB);
        if (_instance == this) _instance = null;
    }
}
