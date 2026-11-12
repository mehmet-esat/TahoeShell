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
    private static ForegroundTracker? _instance;
    private readonly HWINEVENTHOOK _foregroundHook, _moveHook;
    private readonly uint _ownPid = (uint)Environment.ProcessId;

    public HWND Foreground { get; private set; }
    public string AppDisplayName { get; private set; } = "Gezgin";
    public nint MonitorHandle { get; private set; }

    public event Action? Changed;

    public ForegroundTracker()
    {
        _instance = this;
        _foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND,
            HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        _moveHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_MOVESIZEEND, PInvoke.EVENT_SYSTEM_MOVESIZEEND,
            HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        Update(PInvoke.GetForegroundWindow(), force: true);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            if (idObject != 0 || _instance is null) return;
            if (evt == PInvoke.EVENT_SYSTEM_MOVESIZEEND && hwnd != _instance.Foreground) return;
            _instance.Update(hwnd, force: evt == PInvoke.EVENT_SYSTEM_MOVESIZEEND);
        }
        catch (Exception) { } // geri çağrıdan istisna kaçmamalı
    }

    private void Update(HWND hwnd, bool force)
    {
        if (hwnd.IsNull) return;
        uint pid;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        if (pid == _ownPid) return;
        if (!force && hwnd == Foreground) return;

        Foreground = hwnd;
        MonitorHandle = (nint)PInvoke.MonitorFromWindow(hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST).Value;
        AppDisplayName = ResolveName(hwnd, pid);
        Changed?.Invoke();
    }

    private static string ResolveName(HWND hwnd, uint pid)
    {
        string? path = ProcessPath(pid);
        if (path is null) return "Uygulama";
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
        PInvoke.UnhookWinEvent(_foregroundHook);
        PInvoke.UnhookWinEvent(_moveHook);
        if (_instance == this) _instance = null;
    }
}
