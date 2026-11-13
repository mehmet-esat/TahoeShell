using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace TahoeShell.Dev;

/// <summary>
/// 1b-2 spike (atılabilir): Explorer çalışırken tepsi simgelerini devralma bu yapıda çalışıyor mu.
/// <c>TahoeShell.exe --spike1b2 [saniye]</c>: kendi "Shell_TrayWnd" penceremizi en üstte açar, TaskbarCreated
/// yayınlar, gelen WM_COPYDATA'ları (0 appbar, 1 Shell_NotifyIcon, 3 simge konumu) günlüğe yazıp Explorer'a iletir;
/// sürenin sonunda pencereyi kapatıp yeniden TaskbarCreated yayınlar (uygulamalar simgelerini Explorer'a geri ekler).
/// Sonuç %APPDATA%\TahoeShell\spike1b2.txt.
/// </summary>
internal static unsafe partial class Spike1b2
{
    private const uint WM_COPYDATA = 0x004A, WM_TIMER = 0x0113, WM_QUIT = 0x0012;
    private const int NidOffset = 8; // SHELLTRAYDATA: dwSignature, dwMessage, NOTIFYICONDATA32
    private static readonly HashSet<string> Seen = [];
    private static StringBuilder _log = new();
    private static nint _explorerTray, _ours;
    private static int _counts0, _counts1, _counts3, _lostTop;

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nint dwData; public uint cbData; public nint lpData; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam; public nint lParam; public uint time; public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize, style; public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra, cbWndExtra; public nint hInstance, hIcon, hCursor, hbrBackground; public char* lpszMenuName, lpszClassName; public nint hIconSm;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowW(string cls, string? name);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowExW(nint parent, nint after, string cls, string? name);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [LibraryImport("user32.dll")] private static partial ushort RegisterClassExW(WNDCLASSEXW* wc);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterWindowMessageW(string s);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SendNotifyMessageW(nint hwnd, uint msg, nint w, nint l);
    [LibraryImport("user32.dll")] private static partial nint SendMessageTimeoutW(nint hwnd, uint msg, nint w, nint l, uint flags, uint timeout, out nint result);
    [LibraryImport("user32.dll")] private static partial nuint SetTimer(nint hwnd, nuint id, uint ms, nint proc);
    [LibraryImport("user32.dll")] private static partial int GetMessageW(MSG* m, nint hwnd, uint min, uint max);
    [LibraryImport("user32.dll")] private static partial nint DispatchMessageW(MSG* m);
    [LibraryImport("user32.dll")] private static partial void PostQuitMessage(int code);
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint GetModuleHandleW(string? name);

    private static int _seconds, _ticks;

    public static int Run(string? secondsText, string dataDir)
    {
        _seconds = int.TryParse(secondsText, out int s) ? Math.Clamp(s, 3, 120) : 15;
        _log = new StringBuilder();
        try { RunCore(); }
        catch (Exception e) { W("HATA: " + e); }
        Directory.CreateDirectory(dataDir);
        File.AppendAllText(Path.Combine(dataDir, "spike1b2.txt"), $"=== {DateTime.Now:HH:mm:ss} ({_seconds} sn)\n{_log}\n");
        return 0;
    }

    private static void W(string s) => _log.AppendLine(s);

    private static string Owner(nint hwnd)
    {
        if (hwnd == 0) return "?";
        GetWindowThreadProcessId(hwnd, out uint pid);
        try { return $"{Process.GetProcessById((int)pid).ProcessName}({pid})"; } catch { return $"pid {pid}"; }
    }

    private static void RunCore()
    {
        _explorerTray = FindWindowW("Shell_TrayWnd", null);
        W($"Explorer tepsisi: 0x{_explorerTray:X} {Owner(_explorerTray)}");
        if (_explorerTray == 0) { W("Explorer tepsisi yok — spike anlamsız."); return; }

        var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &WndProc, hInstance = GetModuleHandleW(null) };
        fixed (char* cls = "Shell_TrayWnd") { wc.lpszClassName = cls; if (RegisterClassExW(&wc) == 0) { W("RegisterClassEx başarısız: " + Marshal.GetLastPInvokeError()); return; } }
        const uint WS_POPUP = 0x80000000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80;
        _ours = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW, "Shell_TrayWnd", null, WS_POPUP, 0, 0, 0, 0, 0, 0, wc.hInstance, 0);
        W($"Bizim pencere: 0x{_ours:X}");
        MakeTop();
        nint found = FindWindowW("Shell_TrayWnd", null);
        W($"FindWindow sonrası: 0x{found:X} ({(found == _ours ? "BİZ" : "Explorer")})");

        uint created = RegisterWindowMessageW("TaskbarCreated");
        SendNotifyMessageW(0xffff, created, 0, 0);
        W("TaskbarCreated yayınlandı.");
        SetTimer(_ours, 1, 1000, 0);
        MSG m;
        while (GetMessageW(&m, 0, 0, 0) > 0) DispatchMessageW(&m);

        DestroyWindow(_ours);
        _ours = 0;
        SendNotifyMessageW(0xffff, created, 0, 0);
        W($"Bitti: appbar {_counts0}, notifyicon {_counts1}, konum {_counts3}, en üstten düşme {_lostTop}; pencere kapatıldı, TaskbarCreated yeniden yayınlandı.");
        W($"Farklı simge kaynakları ({Seen.Count}): {string.Join(", ", Seen)}");
    }

    private static void MakeTop()
    {
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        SetWindowPos(_ours, -1, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WndProc(nint hwnd, uint msg, nint w, nint l)
    {
        try
        {
            if (msg == WM_TIMER)
            {
                if (FindWindowW("Shell_TrayWnd", null) != _ours) { _lostTop++; MakeTop(); }
                if (++_ticks >= _seconds) PostQuitMessage(0);
                return 0;
            }
            if (msg == WM_COPYDATA && l != 0)
            {
                var cds = (COPYDATASTRUCT*)l;
                LogCopyData(w, cds);
                // Explorer'a ilet (appbar yanıtı Explorer'ın sonucu).
                SendMessageTimeoutW(_explorerTray, WM_COPYDATA, w, l, 0x0002 /*ABORTIFHUNG*/, 2000, out nint r);
                return cds->dwData == 1 ? 1 : r;
            }
        }
        catch (Exception e) { W("WndProc HATA: " + e.Message); }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    private static void LogCopyData(nint sender, COPYDATASTRUCT* cds)
    {
        byte* p = (byte*)cds->lpData;
        switch ((int)cds->dwData)
        {
            case 0:
                _counts0++;
                if (_counts0 <= 5) W($"appbar: {cds->cbData} bayt, gönderen {Owner(sender)}");
                break;
            case 1:
                _counts1++;
                if (cds->cbData < NidOffset + 24) { W($"notifyicon kısa: {cds->cbData}"); break; }
                int sig = *(int*)p; uint nim = *(uint*)(p + 4);
                byte* n = p + NidOffset;
                uint hWnd = *(uint*)(n + 4), uid = *(uint*)(n + 8), flags = *(uint*)(n + 12), cb = *(uint*)(n + 16), hIcon = *(uint*)(n + 20);
                string tip = (flags & 4) != 0 && cds->cbData >= NidOffset + 280 ? new string((char*)(n + 24)).Trim() : "";
                uint ver = cds->cbData >= NidOffset + 804 ? *(uint*)(n + 800) : 0;
                Guid g = (flags & 0x20) != 0 && cds->cbData >= NidOffset + 952 ? *(Guid*)(n + 936) : Guid.Empty;
                string owner = Owner((nint)hWnd);
                Seen.Add(owner.Split('(')[0]);
                string[] names = ["ADD", "MODIFY", "DELETE", "SETFOCUS", "SETVERSION"];
                string name = nim < names.Length ? names[nim] : nim.ToString();
                if (_counts1 <= 60)
                    W($"NIM_{name} sig={(sig == 0x34753423 ? "ok" : sig.ToString("X"))} {owner} uid={uid} flags=0x{flags:X} cbMsg=0x{cb:X} icon={(hIcon != 0 ? "var" : "yok")} ver={ver} guid={(g == Guid.Empty ? "-" : g.ToString()[..8])} tip=\"{(tip.Length > 40 ? tip[..40] : tip)}\" boyut={cds->cbData}");
                break;
            case 3:
                _counts3++;
                W($"simge konumu sorgusu: {cds->cbData} bayt, gönderen {Owner(sender)}");
                break;
            default:
                W($"bilinmeyen dwData={cds->dwData} {cds->cbData} bayt");
                break;
        }
    }
}
