using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TahoeShell.Switcher;

internal enum SwitchKey { OpenNext, OpenPrev, Next, Prev, Commit, Cancel, Launcher, VolumeUp, VolumeDown, VolumeMute }

/// <summary>
/// Alt+Tab'ı yakalayan düşük düzey klavye kancası. Kendi iş parçacığında ve mesaj döngüsünde çalışır, böylece kabuğun
/// arayüz iş parçacığı meşgulken bile tuşlar gecikmez. Yalnızca Alt basılıyken Tab/Esc/oklar yutulur; Alt'ın kendisi
/// hiçbir zaman yutulmaz (takılı Alt olmasın). Ön plandaki pencere tam ekransa (oyun) hiç karışmaz: Windows'un kendi
/// Alt+Tab'ı çalışır. Olaylar <see cref="Pressed"/> ile kancanın iş parçacığından bildirilir.
/// </summary>
internal static unsafe partial class KeyboardHook
{
    private const int WH_KEYBOARD_LL = 13;
    private const nint WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    private const uint VK_TAB = 0x09, VK_ESCAPE = 0x1B, VK_LEFT = 0x25, VK_RIGHT = 0x27, VK_SHIFT = 0x10,
        VK_MENU = 0x12, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_DUMMY = 0xE8;
    private const uint LLKHF_INJECTED = 0x10, LLKHF_ALTDOWN = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public nint extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public KEYBDINPUT ki; private ulong pad1; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public nint extra; }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint size; public RECT monitor, work; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public nint hwnd; public uint msg; public nint w, l; public uint time; public int x, y; }

    [LibraryImport("user32.dll")] private static partial nint SetWindowsHookExW(int id, delegate* unmanaged[Stdcall]<int, nint, nint, nint> proc, nint mod, uint thread);
    [LibraryImport("user32.dll")] private static partial nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int vk);
    [LibraryImport("user32.dll")] private static partial uint SendInput(uint count, INPUT* inputs, int size);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, RECT* r);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromWindow(nint h, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetMonitorInfo(nint mon, MONITORINFO* mi);
    [LibraryImport("user32.dll")] private static partial nint GetShellWindow();
    [LibraryImport("user32.dll")] private static partial int GetMessageW(MSG* msg, nint hwnd, uint min, uint max);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PostThreadMessageW(uint thread, uint msg, nint w, nint l);
    [LibraryImport("kernel32.dll")] private static partial nint GetModuleHandleW(nint name);
    [LibraryImport("kernel32.dll")] private static partial uint GetCurrentThreadId();

    private static Action<SwitchKey>? _pressed;
    private static volatile bool _open;
    private static bool _winDown, _winUsed; // Windows tuşu tek başına mı basıldı (Başlat yerine Uygulamalar)
    private const uint VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private static uint _threadId;
    private static nint _hook;

    /// <summary>Değiştirici açık mı (arayüz iş parçacığı kapatınca false yapar).</summary>
    public static bool Open { get => _open; set => _open = value; }

    public static void Start(Action<SwitchKey> pressed)
    {
        if (_threadId != 0) return;
        _pressed = pressed;
        var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            _hook = SetWindowsHookExW(WH_KEYBOARD_LL, &Proc, GetModuleHandleW(0), 0);
            ready.Set();
            MSG m;
            while (GetMessageW(&m, 0, 0, 0) > 0) { }
            if (_hook != 0) UnhookWindowsHookEx(_hook);
            _hook = 0;
        }) { IsBackground = true, Name = "TahoeShell klavye kancası" };
        t.Start();
        ready.Wait(2000);
    }

    public static void Stop()
    {
        if (_threadId != 0) PostThreadMessageW(_threadId, 0x0012 /*WM_QUIT*/, 0, 0);
        _threadId = 0;
    }

    private static bool Down(uint vk) => (GetAsyncKeyState((int)vk) & 0x8000) != 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Proc(int code, nint w, nint l)
    {
        try
        {
            if (code >= 0 && Handle(w, (KBDLLHOOKSTRUCT*)l)) return 1;
        }
        catch (Exception) { } // kanca asla patlamamalı
        return CallNextHookEx(0, code, w, l);
    }

    private static bool Handle(nint w, KBDLLHOOKSTRUCT* k)
    {
        if ((k->flags & LLKHF_INJECTED) != 0) return false;
        uint vk = k->vkCode;
        bool down = w == WM_KEYDOWN || w == WM_SYSKEYDOWN;

        // Ses tuşları: Windows'un kutusu yerine Tahoe göstergesi (tam ekran oyunda Windows'unki).
        if (vk is 0xAD or 0xAE or 0xAF)
        {
            if (ForegroundIsFullscreen()) return false;
            if (down) _pressed?.Invoke(vk == 0xAF ? SwitchKey.VolumeUp : vk == 0xAE ? SwitchKey.VolumeDown : SwitchKey.VolumeMute);
            return true; // basma ve bırakma yutulur
        }

        // Windows tuşu tek başına: Başlat menüsü yerine Tahoe Uygulamalar. Win+E gibi kombinasyonlara dokunulmaz.
        if (vk is VK_LWIN or VK_RWIN)
        {
            if (down)
            {
                if (!_winDown) { _winDown = true; _winUsed = false; }
                return false;
            }
            bool alone = _winDown && !_winUsed;
            _winDown = false;
            if (!alone || ForegroundIsFullscreen()) return false;
            // Gerçek bırakmayı yut; araya zararsız bir tuş koyup bırakmayı yeniden gönder → Windows "Win tek başına
            // basıldı" saymaz, Başlat açılmaz (AutoHotkey'in kullandığı yöntem).
            var seq = stackalloc INPUT[3];
            seq[0] = new INPUT { type = 1, ki = new KEYBDINPUT { vk = (ushort)VK_DUMMY } };
            seq[1] = new INPUT { type = 1, ki = new KEYBDINPUT { vk = (ushort)VK_DUMMY, flags = 2 } };
            seq[2] = new INPUT { type = 1, ki = new KEYBDINPUT { vk = (ushort)vk, flags = 2 | 1 /*KEYUP|EXTENDED*/ } };
            SendInput(3, seq, sizeof(INPUT));
            _pressed?.Invoke(SwitchKey.Launcher);
            return true;
        }
        if (down && _winDown) _winUsed = true;
        bool alt = (k->flags & LLKHF_ALTDOWN) != 0 || Down(VK_MENU);

        if (_open)
        {
            if (!down && (vk == VK_LMENU || vk == VK_RMENU || vk == VK_MENU))
            {
                _open = false;
                _pressed?.Invoke(SwitchKey.Commit);
                return false; // Alt'ın bırakılması geçer
            }
            if (!down) return vk is VK_TAB or VK_ESCAPE or VK_LEFT or VK_RIGHT;
            switch (vk)
            {
                case VK_TAB: _pressed?.Invoke(Down(VK_SHIFT) ? SwitchKey.Prev : SwitchKey.Next); return true;
                case VK_RIGHT: _pressed?.Invoke(SwitchKey.Next); return true;
                case VK_LEFT: _pressed?.Invoke(SwitchKey.Prev); return true;
                case VK_ESCAPE: _open = false; _pressed?.Invoke(SwitchKey.Cancel); return true;
            }
            return false;
        }

        if (!down || vk != VK_TAB || !alt) return false;
        if (Down(0x11) || Down(0x5B) || Down(0x5C)) return false; // Ctrl/Win ile: Windows'un kendi kısayolları
        if (ForegroundIsFullscreen()) return false;
        _open = true;
        // Alt'ı "kullanılmış" say: bırakılınca ön plandaki uygulamanın menü çubuğu etkinleşmesin.
        var inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { type = 1, ki = new KEYBDINPUT { vk = (ushort)VK_DUMMY } };
        inputs[1] = new INPUT { type = 1, ki = new KEYBDINPUT { vk = (ushort)VK_DUMMY, flags = 2 } };
        SendInput(2, inputs, sizeof(INPUT));
        _pressed?.Invoke(Down(VK_SHIFT) ? SwitchKey.OpenPrev : SwitchKey.OpenNext);
        return true;
    }

    /// <summary>Ön plandaki pencere monitörünü tamamen kaplıyor mu (oyun, video)? Masaüstü sayılmaz.</summary>
    private static bool ForegroundIsFullscreen()
    {
        nint fg = GetForegroundWindow();
        if (fg == 0 || fg == GetShellWindow()) return false;
        RECT r;
        if (!GetWindowRect(fg, &r)) return false;
        var mi = new MONITORINFO { size = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfo(MonitorFromWindow(fg, 2), &mi)) return false;
        return r.l <= mi.monitor.l && r.t <= mi.monitor.t && r.r >= mi.monitor.r && r.b >= mi.monitor.b;
    }
}
