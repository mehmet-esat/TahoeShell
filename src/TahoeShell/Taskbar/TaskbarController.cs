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
    private volatile bool _hidden;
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
        // Kanca ve yedek zamanlayıcı kendi iş parçacığında: arayüz iş parçacığındayken Explorer'ın tam ekrana girip
        // çıkarken yeniden gösterdiği görev çubuğu ~250 ms görünüyordu (o anda arayüz iş parçacığı çubukları gizleyip
        // yer ayırıyor, SHAppBarMessage Explorer'ı bekliyor; sahte tam ekran pencereyle ölçüldü 2026-11-19).
        if (_threadId == 0) StartThread();
        else PInvoke.PostThreadMessage(_threadId, WM_REHOOK, 0, 0); // Explorer yeniden başladıysa kanca yeni sürece
        foreach (var hwnd in FindAll()) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    private const uint GuardMs = 2000;
    private const uint WM_REHOOK = 0x8000 /*WM_APP*/ + 1;
    private uint _threadId;
    private Thread? _thread;

    private void StartThread()
    {
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            MSG m;
            PInvoke.PeekMessage(out m, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE); // ileti kuyruğu oluşsun
            _threadId = PInvoke.GetCurrentThreadId();
            Rehook();
            // Yedek: Explorer çubuğu kendi kendine de gizleyip gösteriyor (kapat-aç sırasında ölçüldü); kancadan kaçan
            // bir gösterim çubuğu kalıcı olarak altta bırakıyordu. Seyrek denetim (iş parçacığı zamanlayıcısı).
            nuint timer = PInvoke.SetTimer(HWND.Null, 0, GuardMs, &OnGuard);
            ready.Set();
            while (PInvoke.GetMessage(out m, HWND.Null, 0, 0) > 0)
            {
                if (m.hwnd.IsNull && m.message == WM_REHOOK) { Rehook(); continue; }
                PInvoke.DispatchMessage(in m); // iş parçacığı zamanlayıcısının geri çağrısı
            }
            PInvoke.KillTimer(HWND.Null, timer);
            if (!_showHook.IsNull) { PInvoke.UnhookWinEvent(_showHook); _showHook = default; }
        }) { IsBackground = true, Name = "TahoeShell görev çubuğu" };
        _thread.Start();
        ready.Wait(2000);
    }

    /// <summary>
    /// Kanca yalnızca Explorer'ın sürecine (sistem genelindeki her pencere gösteriminde uyanmasın). Explorer yeniden
    /// başlayınca TaskbarCreated ile HideAll yeniden çağrılır: süreç değiştiyse kanca yenilenir. Explorer yoksa (0) tümü.
    /// Yalnızca kancanın iş parçacığında.
    /// </summary>
    private void Rehook()
    {
        uint pid = ExplorerPid();
        if (!_showHook.IsNull && pid == _hookPid) return;
        if (!_showHook.IsNull) PInvoke.UnhookWinEvent(_showHook);
        _showHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_SHOW,
            HMODULE.Null, &OnShow, pid, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        _hookPid = pid;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnGuard(HWND hwnd, uint msg, nuint id, uint time)
    {
        if (_active is not { _hidden: true }) return;
        foreach (var h in FindAll())
            if (PInvoke.IsWindowVisible(h) && !IsOwn(h))
            {
                PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_HIDE);
                Hosting.FsTrace.Write("görev çubuğu yedek denetimle gizlendi " + Hosting.FsTrace.Describe(h));
            }
    }

    private static bool IsOwn(HWND h)
    {
        uint pid;
        PInvoke.GetWindowThreadProcessId(h, &pid);
        return pid == (uint)Environment.ProcessId; // tepsi devralma penceremiz (zaten görünmez)
    }

    /// <summary>Görev çubuklarını yeniden gösterir. Otomatik gizleme kalıcı karar olduğundan değiştirilmez.</summary>
    public void RestoreAll()
    {
        _hidden = false;
        if (_threadId != 0)
        {
            PInvoke.PostThreadMessage(_threadId, 0x0012 /*WM_QUIT*/, 0, 0);
            _thread?.Join(1000);
            _threadId = 0;
            _thread = null;
        }
        foreach (var hwnd in FindAll()) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOWNA);
    }

    public void Dispose() => RestoreAll();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnShow(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _active is not { _hidden: true } || !IsTaskbar(hwnd)) return;
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
        Hosting.FsTrace.Write($"görev çubuğu gösterildi, gizlendi ({PInvoke.GetTickCount() - time} ms gecikme) {Hosting.FsTrace.Describe(hwnd)}");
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
