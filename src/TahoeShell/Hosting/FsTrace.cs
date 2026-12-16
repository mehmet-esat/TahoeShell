using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace TahoeShell.Hosting;

/// <summary>
/// Tam ekran tanı günlüğü (<c>%APPDATA%\TahoeShell\fs-trace.log</c>): tam ekran kararları, yer ayırma, çalışma
/// alanları, görev çubuğu yeniden gizlemeleri. Oyunda Alt+Tab sonrası çubuk/dock bozulması sahte pencereyle
/// üretilemedi; gerçek oyunda ne olduğunu görmek için. Yalnızca durum değişince yazar, 1 MB'ta döner.
/// Her iş parçacığından çağrılabilir.
/// </summary>
internal static unsafe partial class FsTrace
{
    private static readonly Lock Gate = new();
    private static string? _path;
    private static readonly StringBuilder _work = new();
    private const long MaxBytes = 1 << 20;

    public static void Init(string dataDir)
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            _path = Path.Combine(dataDir, "fs-trace.log");
            Write("---- kabuk başladı ----");
        }
        catch (Exception) { _path = null; }
    }

    public static void Write(string message)
    {
        if (_path is null) return;
        try
        {
            lock (Gate)
            {
                var fi = new FileInfo(_path);
                if (fi.Exists && fi.Length > MaxBytes) File.Move(_path, _path + ".old", overwrite: true);
                File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} t{Environment.CurrentManagedThreadId} {message} || iş {WorkAreas()}{Environment.NewLine}");
            }
        }
        catch (Exception) { } // tanı günlüğü kabuğu hiçbir zaman bozmamalı
    }

    /// <summary>Tüm monitörlerin çalışma alanı (çağıran Gate'i tutar).</summary>
    private static string WorkAreas()
    {
        _work.Clear();
        EnumDisplayMonitors(0, 0, &OnMonitor, 0);
        return _work.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint cbSize; public RECT Monitor, Work; public uint Flags; }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnMonitor(nint mon, nint dc, RECT* r, nint l)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfoW(mon, &mi))
            _work.Append($"[{mi.Monitor.L},{mi.Monitor.T}: {mi.Work.L},{mi.Work.T},{mi.Work.R},{mi.Work.B}] ");
        return 1;
    }

    /// <summary>Pencere için kısa tanım: sınıf, süreç adı, dikdörtgen, büyütülmüş/görünür.</summary>
    public static string Describe(nint hwnd)
    {
        if (hwnd == 0) return "(yok)";
        try
        {
            char* cls = stackalloc char[64];
            int n = GetClassNameW(hwnd, cls, 64);
            uint pid;
            GetWindowThreadProcessId(hwnd, &pid);
            string exe;
            try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); exe = p.ProcessName; }
            catch (Exception) { exe = pid.ToString(); }
            GetWindowRect(hwnd, out var r);
            return $"{new string(cls, 0, Math.Max(n, 0))}/{exe} {r.L},{r.T},{r.R},{r.B}{(IsZoomed(hwnd) ? " büyük" : "")}{(IsIconic(hwnd) ? " simge" : "")}{(IsWindowVisible(hwnd) ? "" : " gizli")}";
        }
        catch (Exception) { return hwnd.ToString(); }
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged[Stdcall]<nint, nint, RECT*, nint, int> f, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetMonitorInfoW(nint m, MONITORINFO* mi);
    [LibraryImport("user32.dll")] private static partial int GetClassNameW(nint h, char* buf, int max);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint h, uint* pid);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint h, out RECT r);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint h);
}
