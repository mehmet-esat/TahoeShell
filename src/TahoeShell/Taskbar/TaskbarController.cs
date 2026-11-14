using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TahoeShell.Core.Taskbar;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Taskbar;

/// <summary>
/// Windows görev çubuklarını (ana + ikincil monitörler) gizler ve geri getirir (spec 7.7).
/// Karar (2026-11-12): Windows görev çubuğu kullanıcı ayarıyla kalıcı olarak altta ve "otomatik gizle"de
/// durur. Üstteki yerleşik görev çubuğu (TaskbarLocation=1) gizliyken bile 48 px ayırıyordu; altta otomatik
/// gizlemede çalışma alanı tamamen boş kalır. TahoeShell bu ayara dokunmaz, yalnızca pencereleri gizler;
/// kapanınca/çökünce görev çubuğu alt kenarda erişilebilir kalır.
/// </summary>
internal sealed unsafe class TaskbarController : IDisposable
{
    private static TaskbarController? _active;
    private HWINEVENTHOOK _showHook;
    private bool _hidden;
    private uint _hookPid;

    private static uint ExplorerPid()
    {
        HWND shell = PInvoke.GetShellWindow();
        if (shell.IsNull) return 0;
        uint pid;
        PInvoke.GetWindowThreadProcessId(shell, &pid);
        return pid;
    }

    public TaskbarOriginalState ReadCurrent()
    {
        var data = NewData(FindPrimary());
        nuint state = PInvoke.SHAppBarMessage(PInvoke.ABM_GETSTATE, ref data);
        return new TaskbarOriginalState(WasAutoHide: (state & PInvoke.ABS_AUTOHIDE) != 0);
    }

    /// <summary>Tüm görev çubuklarını gizler ve Explorer yeniden gösterirse tekrar gizler.</summary>
    public void HideAll()
    {
        _hidden = true;
        _active = this;
        // Kanca yalnızca Explorer'ın sürecine (sistem genelindeki her pencere gösteriminde uyanmasın). Explorer yeniden
        // başlayınca TaskbarCreated ile buraya yeniden gelinir: süreç değiştiyse kanca yenilenir. Explorer yoksa (0) tümü.
        uint pid = ExplorerPid();
        if (!_showHook.IsNull && pid != _hookPid) { PInvoke.UnhookWinEvent(_showHook); _showHook = default; }
        if (_showHook.IsNull)
        {
            _showHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_SHOW,
                HMODULE.Null, &OnShow, pid, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
            _hookPid = pid;
        }
        foreach (var hwnd in FindAll()) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    /// <summary>Görev çubuklarını yeniden gösterir. Otomatik gizleme kalıcı karar olduğundan değiştirilmez.</summary>
    public void RestoreAll()
    {
        _hidden = false;
        if (!_showHook.IsNull) { PInvoke.UnhookWinEvent(_showHook); _showHook = default; }
        foreach (var hwnd in FindAll()) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOWNA);
    }

    public void Dispose() => RestoreAll();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnShow(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _active is not { _hidden: true } || !IsTaskbar(hwnd)) return;
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    private static APPBARDATA NewData(HWND hwnd) => new() { cbSize = (uint)sizeof(APPBARDATA), hWnd = hwnd };

    private static HWND FindPrimary() => PInvoke.FindWindow("Shell_TrayWnd", null);

    private static bool IsTaskbar(HWND hwnd)
    {
        Span<char> buf = stackalloc char[64];
        int n = PInvoke.GetClassName(hwnd, buf);
        var name = buf[..Math.Max(n, 0)];
        return name.SequenceEqual("Shell_TrayWnd") || name.SequenceEqual("Shell_SecondaryTrayWnd");
    }

    private static List<HWND> FindAll()
    {
        var list = new List<HWND>();
        var handle = GCHandle.Alloc(list);
        try { PInvoke.EnumWindows(&EnumProc, (LPARAM)GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumProc(HWND hwnd, LPARAM l)
    {
        if (IsTaskbar(hwnd)) ((List<HWND>)GCHandle.FromIntPtr((nint)l.Value).Target!).Add(hwnd);
        return true;
    }
}
