using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.MenuBar;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.MenuBar;

/// <summary>
/// Ön plandaki pencereyi izler (olay tabanlı, yoklama yok): uygulama adı ve bulunduğu monitör.
/// Kendi süreç pencerelerimiz (menüler) yok sayılır; son dış pencere hatırlanır.
/// </summary>
internal sealed unsafe class ForegroundTracker : IDisposable
{
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;

    private static ForegroundTracker? _instance;
    private readonly HWINEVENTHOOK _foregroundHook, _moveHook, _locationHook;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Action<Exception> _log;
    private readonly Windows.System.DispatcherQueue _queue;
    private readonly Windows.System.DispatcherQueueTimer _moveDebounce;

    public HWND Foreground { get; private set; }
    public string AppDisplayName { get; private set; } = "Gezgin";
    public nint MonitorHandle { get; private set; }

    /// <summary>Ön plan penceresi değişti (ad, monitör).</summary>
    public event Action? Changed;

    /// <summary>
    /// Ön plan penceresinin konumu/boyutu değişti (tam ekrana girip çıkma, başka monitöre taşıma).
    /// En geç 150 ms içinde, olaylar birleştirilerek.
    /// </summary>
    public event Action? Moved;

    public ForegroundTracker(Action<Exception> log)
    {
        _instance = this;
        _log = log;
        _queue = Windows.System.DispatcherQueue.GetForCurrentThread();
        _moveDebounce = _queue.CreateTimer();
        _moveDebounce.Interval = TimeSpan.FromMilliseconds(150);
        _moveDebounce.IsRepeating = false;
        _moveDebounce.Tick += (_, _) => Guard(OnMoved);

        _foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND,
            HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        _moveHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_MOVESIZEEND, PInvoke.EVENT_SYSTEM_MOVESIZEEND,
            HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        _locationHook = PInvoke.SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE,
            HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        Update(PInvoke.GetForegroundWindow());
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        var self = _instance;
        if (idObject != 0 || self is null) return; // yalnızca pencerenin kendisi (OBJID_WINDOW)
        try
        {
            if (evt == PInvoke.EVENT_SYSTEM_FOREGROUND)
            {
                // Ağır iş (süreç adı, AUMID) geri çağrının içinde değil, kuyrukta: yeniden girme olmasın.
                self._queue.TryEnqueue(() => self.Guard(() => self.Update(hwnd)));
            }
            else if (hwnd == self.Foreground && !self._moveDebounce.IsRunning)
            {
                // Her olayda yeniden başlatılmaz: konum olayını aralıksız gönderen pencerelerde (Electron)
                // zamanlayıcı hiç dolmuyor, tam ekrana giriş/çıkış fark edilmiyordu. İlk olaydan 150 ms sonra
                // bakılır; sonraki olaylar yeni bir bakış başlatır.
                self._moveDebounce.Start();
            }
        }
        catch (Exception e) { self._log(e); }
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { _log(e); }
    }

    private void Update(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        uint pid;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        if (pid == _ownPid || hwnd == Foreground) return;

        Foreground = hwnd;
        MonitorHandle = (nint)PInvoke.MonitorFromWindow(hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        AppDisplayName = ResolveName(hwnd, pid);
        Hosting.FsTrace.Write("ön plan " + Hosting.FsTrace.Describe(hwnd));
        Raise(Changed);
    }

    private void OnMoved()
    {
        if (!Foreground.IsNull)
            MonitorHandle = (nint)PInvoke.MonitorFromWindow(Foreground, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        Raise(Moved);
    }

    /// <summary>Her aboneyi ayrı çağırır: birinin hatası diğer çubukların güncellenmesini durdurmasın.</summary>
    private void Raise(Action? handlers)
    {
        if (handlers is null) return;
        foreach (Action h in handlers.GetInvocationList()) Guard(h);
    }

    private static string ResolveName(HWND hwnd, uint pid)
    {
        string? path = ProcessPath(pid);
        if (path is null) return AppName.FromTitle(WindowTitle(hwnd)); // korumalı süreç: yol okunamaz
        // Paketli (Mağaza) uygulamalar: Windows'un yerelleştirilmiş adı ("Not Defteri").
        string? description = PackagedDisplayName(pid);
        if (description is null)
        {
            try { description = FileVersionInfo.GetVersionInfo(path).FileDescription; }
            catch (Exception e) when (e is FileNotFoundException or UnauthorizedAccessException or IOException) { }
        }
        return AppName.Display(path, description, WindowTitle(hwnd));
    }

    /// <summary>Süreç paketli bir uygulamaysa AUMID'den Başlat menüsündeki adını döner, değilse null.</summary>
    private static string? PackagedDisplayName(uint pid)
    {
        HANDLE h = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h.IsNull) return null;
        string aumid;
        try
        {
            char* buf = stackalloc char[256];
            uint len = 256;
            if (PInvoke.GetApplicationUserModelId(h, &len, buf) != WIN32_ERROR.ERROR_SUCCESS) return null;
            aumid = new string(buf, 0, (int)Math.Max(0, len - 1));
        }
        finally { PInvoke.CloseHandle(h); }

        Windows.Win32.UI.Shell.IShellItem* item = null;
        try
        {
            Guid iid = Windows.Win32.UI.Shell.IShellItem.IID_Guid;
            fixed (char* path = "shell:AppsFolder\\" + aumid)
                if (PInvoke.SHCreateItemFromParsingName(path, null, &iid, (void**)&item).Failed) return null;
            PWSTR name;
            item->GetDisplayName(Windows.Win32.UI.Shell.SIGDN.SIGDN_NORMALDISPLAY, &name);
            try { return name.ToString(); }
            finally { PInvoke.CoTaskMemFree(name); }
        }
        catch (COMException) { return null; }
        finally { if (item != null) item->Release(); }
    }

    private static string? ProcessPath(uint pid)
    {
        HANDLE h = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h.IsNull) return null;
        try
        {
            char* buf = stackalloc char[1024];
            uint size = 1024;
            return PInvoke.QueryFullProcessImageName(h, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buf, &size)
                ? new string(buf, 0, (int)size)
                : null;
        }
        finally { PInvoke.CloseHandle(h); }
    }

    private static string WindowTitle(HWND hwnd)
    {
        char* buf = stackalloc char[256];
        int n = PInvoke.GetWindowText(hwnd, buf, 256);
        return new string(buf, 0, Math.Max(0, n));
    }

    public void Dispose()
    {
        _moveDebounce.Stop();
        PInvoke.UnhookWinEvent(_foregroundHook);
        PInvoke.UnhookWinEvent(_moveHook);
        PInvoke.UnhookWinEvent(_locationHook);
        if (_instance == this) _instance = null;
    }
}
