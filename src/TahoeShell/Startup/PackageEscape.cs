using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TahoeShell.Startup;

/// <summary>
/// Kabuk bir Mağaza (MSIX) uygulamasının içinden başlatılırsa (ör. Claude masaüstü uygulaması) Windows onun
/// %APPDATA% yazmalarını paketin özel kopyasına (Packages\…\LocalCache\Roaming) yönlendirir. O kopyada yapılan
/// sabitlemeler ve ikonlar, kabuk normal açılınca okunan gerçek klasörde görünmüyordu ("kapatıp açınca
/// sabitlediklerim ve ikonlar gitti"). Böyle başlatıldıysak kendimizi Gezgin üzerinden, paketin dışında yeniden açarız.
/// </summary>
internal static partial class PackageEscape
{
    private const string RelaunchingName = @"Local\TahoeShell.Relaunching";
    private const string SingleName = @"Local\TahoeShell.Single";

    /// <summary>true: kabuk paketin dışında yeniden başlatıldı, bu süreç çıkmalı.</summary>
    public static bool RelaunchIfRedirected(string dataDir)
    {
        // Kabuk zaten açıksa bu kopya tek-kopya denetiminde sessizce çıkacak; yeniden başlatmaya gerek yok.
        if (Mutex.TryOpenExisting(SingleName, out var running)) { running.Dispose(); return false; }
        if (!IsRedirected(dataDir)) return false;
        // Yeniden açılan kopya da yönlendirilmişse ikinci kez denemesin (sonsuz döngü olmasın), öyle çalışsın.
        if (Mutex.TryOpenExisting(RelaunchingName, out var existing)) { existing.Dispose(); return false; }

        using var relaunching = new Mutex(initiallyOwned: true, RelaunchingName);
        try
        {
            // Gezgin, yürütülebilir dosyayı kendi (paket dışı) sürecinden başlatır.
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Environment.ProcessPath}\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception) { return false; }

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 10_000)
        {
            if (Mutex.TryOpenExisting(SingleName, out var single)) { single.Dispose(); return true; }
            Thread.Sleep(100);
        }
        return false; // yeni kopya gelmedi: bu süreç yine de çalışsın
    }

    /// <summary>Veri klasörüne yazılan dosya gerçekte bir paketin özel kopyasına mı düşüyor.</summary>
    private static unsafe bool IsRedirected(string dataDir)
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            string probe = Path.Combine(dataDir, $"redirect-probe-{Environment.ProcessId}.tmp");
            using var fs = new FileStream(probe, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            Span<char> buf = stackalloc char[1024];
            uint n;
            fixed (char* p = buf) n = GetFinalPathNameByHandleW(fs.SafeFileHandle, p, (uint)buf.Length, 0);
            if (n == 0 || n >= buf.Length) return false;
            var path = buf[..(int)n];
            return path.Contains(@"\Packages\", StringComparison.OrdinalIgnoreCase) &&
                   path.Contains(@"\LocalCache\", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    [LibraryImport("kernel32.dll")]
    private static unsafe partial uint GetFinalPathNameByHandleW(SafeFileHandle file, char* path, uint length, uint flags);
}
