using System.Runtime.InteropServices;
using TahoeShell.Core.Tray;
using TahoeShell.Hosting;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Services;

/// <summary>
/// Bildirim alanı simgelerini devralır (1b-2 spike): kendi "Shell_TrayWnd" penceremiz en üstte durur, böylece
/// Shell_NotifyIcon ve SHAppBarMessage bize gelir. Her mesaj Explorer'ın tepsisine de iletilir (appbar sonucu
/// Explorer'ınki); Explorer kendi simgelerinin (ses, mikrofon…) ve görev çubuğunun sahibi olarak kalır, kabuk
/// çökse bile simgeler orada durur. Uygulama simgeleri <see cref="Icons"/>'ta, kabuğun kendi HICON kopyalarıyla.
/// </summary>
internal sealed unsafe partial class TrayService : IWindowTarget, IDisposable
{
    private const string TrayClass = "Shell_TrayWnd";
    private const uint WM_COPYDATA = 0x004A;
    private const int BroadcastQuietMs = 1500;

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nint dwData; public uint cbData; public nint lpData; }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string cls, string? name);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowW(string cls, string? name);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint CopyIcon(nint icon);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyIcon(nint icon);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AllowSetForegroundWindow(uint pid);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SendNotifyMessageW(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial nint SendMessageTimeoutW(nint hwnd, uint msg, nuint w, nint l, uint flags, uint timeout, out nint result);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    private readonly ShellHost _host;
    private readonly TrayIconStore _store = new();
    private readonly HWND _hwnd;
    private readonly uint _taskbarCreated;
    private readonly Windows.System.DispatcherQueueTimer _timer;
    private nint _explorerTray;
    private uint _explorerPid;
    private bool _disposed;

    /// <summary>Simge listesi değişti (UI iş parçacığında).</summary>
    public event Action? Changed;

    /// <summary>Kayıt sırasında (en eski başta) uygulama simgeleri.</summary>
    public IReadOnlyList<TrayIcon> Icons => _store.Icons;

    /// <summary>Explorer'ın tepsisi bizden öne geçip geri alındığı sayı (tanı).</summary>
    public int LostTopCount { get; private set; }

    public TrayService(ShellHost host)
    {
        _host = host;
        FindExplorerTray();
        _hwnd = WindowRouter.Create(TrayClass, WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0);
        WindowRouter.Register(_hwnd, this);
        MakeTop();
        s_window = (nint)_hwnd.Value;
        _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
        host.TaskbarRecreated += OnExplorerRestarted;
        Broadcast();

        _timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => Guard(OnTick);
        _timer.Start();
    }

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { _host.LogError(e); }
    }

    /// <summary>Uygulamalar simgelerini yeniden eklesin; kabuğun kendisi bu yayına tepki vermez.</summary>
    private void Broadcast()
    {
        _host.SuppressTaskbarCreated(BroadcastQuietMs);
        SendNotifyMessageW(0xffff, _taskbarCreated, 0, 0);
    }

    /// <summary>Kabuk dışından (bekçi) yayın.</summary>
    public static void BroadcastTaskbarCreated() =>
        SendNotifyMessageW(0xffff, PInvoke.RegisterWindowMessage("TaskbarCreated"), 0, 0);

    private void FindExplorerTray()
    {
        uint me = (uint)Environment.ProcessId;
        nint h = 0;
        while ((h = FindWindowExW(0, h, TrayClass, null)) != 0)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == me) continue;
            _explorerTray = h;
            _explorerPid = pid;
            return;
        }
        _explorerTray = 0;
        _explorerPid = 0;
    }

    private static nint s_window;
    private static int s_aside;

    /// <summary>
    /// Kabuğun kendi SHAppBarMessage çağrıları için penceremiz bir an Z sırasının sonuna iner: SHAppBarMessage ilk
    /// bulduğu Shell_TrayWnd'ye gönderir, o da bizimki (en üstte). Bizim üzerimizden iletilen yer ayırmayı Explorer
    /// kabul ediyor (yanıt 1) ama çalışma alanına işlemiyordu (2026-12-16 tanı günlüğü: dock'un ve ekran kopup
    /// gelince menü çubuklarının yansımayan bütün kayıtları bizden geçmiş, yansıyanların hepsi doğrudan Explorer'a
    /// gitmişti). İç içe çağrılar sayılır; yalnızca arayüz iş parçacığından. Bu kısa anda başka uygulamaların tepsi
    /// iletileri yalnızca Explorer'a gider.
    /// </summary>
    public static void StepAside()
    {
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        if (s_aside++ == 0 && s_window != 0)
            SetWindowPos(s_window, 1 /*HWND_BOTTOM*/, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    public static void StepBack()
    {
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        if (--s_aside == 0 && s_window != 0)
            SetWindowPos(s_window, -1 /*HWND_TOPMOST*/, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    private void MakeTop()
    {
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        SetWindowPos((nint)_hwnd.Value, -1, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    private void OnExplorerRestarted()
    {
        FindExplorerTray();
        MakeTop();
    }

    private void OnTick()
    {
        if (FindWindowW(TrayClass, null) != (nint)_hwnd.Value)
        {
            LostTopCount++;
            MakeTop();
        }
        if (_explorerTray == 0 || !IsWindow(_explorerTray)) FindExplorerTray();
        // Sahibi pencere kapanmış (uygulama simgesini silmeden çıktı/çöktü).
        var dead = _store.RemoveWhere(i => !IsWindow(ToHandle(i.Hwnd)));
        if (dead.Count > 0)
        {
            foreach (var h in dead) DestroyIcon(h);
            RaiseChanged();
        }
    }

    private void RaiseChanged() => Changed?.Invoke();

    /// <summary>32 bit tutamaçlar işaret genişletilerek 64 bit'e çevrilir.</summary>
    private static nint ToHandle(uint h) => (nint)(int)h;

    public nint WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = false;
        if (msg != WM_COPYDATA || l.Value == 0) return 0;
        handled = true;
        var cds = (COPYDATASTRUCT*)l.Value;
        nint explorerResult = Forward(w, l);
        if (cds->dwData != 1) return explorerResult; // appbar (0), simge konumu (3) ve diğerleri: Explorer yanıtlar

        if (!TrayMessage.TryParse(new ReadOnlySpan<byte>((void*)cds->lpData, (int)cds->cbData), out var m)) return 0;
        if (m.Hwnd != 0)
        {
            GetWindowThreadProcessId(ToHandle(m.Hwnd), out uint pid);
            if (pid != 0 && pid == _explorerPid) return explorerResult; // Windows'un kendi simgeleri: bizim karşılıklarımız var
        }
        nint copy = (m.Flags & TrayFlags.Icon) != 0 && m.IconHandle != 0 ? CopyIcon(ToHandle(m.IconHandle)) : 0;
        var r = _store.Apply(m, copy);
        if (r.Changed) RaiseChanged();
        // Görsel önce yeni tutamaca geçti (Changed); eskisi ondan sonra bırakılır.
        if (r.Released != 0) DestroyIcon(r.Released);
        return r.Success ? 1 : 0;
    }

    private nint Forward(WPARAM w, LPARAM l)
    {
        if (_explorerTray == 0) return 0;
        const uint SMTO_ABORTIFHUNG = 0x2;
        nint ok = SendMessageTimeoutW(_explorerTray, WM_COPYDATA, w.Value, l.Value, SMTO_ABORTIFHUNG, 2000, out nint result);
        if (ok == 0) Hosting.FsTrace.Write($"tepsi iletisi Explorer'a ulaşmadı (hata {Marshal.GetLastPInvokeError()})");
        return result;
    }

    /// <summary>Fare olayını simgenin uygulamasına iletir (uygulama kendi menüsünü/penceresini açar).</summary>
    public void SendMouse(TrayIcon icon, uint mouseMsg, System.Drawing.Point anchor)
    {
        nint target = ToHandle(icon.Hwnd);
        GetWindowThreadProcessId(target, out uint pid);
        if (pid != 0) AllowSetForegroundWindow(pid);
        foreach (var p in TrayClick.For(icon.Version, icon.CallbackMessage, icon.Uid, mouseMsg, anchor.X, anchor.Y))
            SendNotifyMessageW(target, p.Message, p.WParam, p.LParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        s_window = 0;
        _timer.Stop();
        _host.TaskbarRecreated -= OnExplorerRestarted;
        WindowRouter.Unregister(_hwnd);
        PInvoke.DestroyWindow(_hwnd);
        foreach (var h in _store.Clear()) DestroyIcon(h);
        // Simgeler Explorer'da zaten var (iletim); yine de kaçan kayıt kalmasın diye yeniden eklensinler.
        Broadcast();
    }
}
