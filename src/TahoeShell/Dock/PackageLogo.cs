using TahoeShell.Hosting;

namespace TahoeShell.Dock;

/// <summary>Mağaza (paketli) uygulamasının Başlat'taki logosunu PNG olarak yazar (dock/Spotlight ikon önbelleği).</summary>
internal static class PackageLogo
{
    /// <param name="exePath">C:\Program Files\WindowsApps\&lt;paket tam adı&gt;\...\x.exe</param>
    public static async Task WriteAsync(string exePath, string target, ShellHost host, Action done)
    {
        try
        {
            int i = exePath.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return;
            string fullName = exePath[(i + 13)..].Split(Path.DirectorySeparatorChar)[0];
            var pkg = new Windows.Management.Deployment.PackageManager().FindPackageForUser(string.Empty, fullName);
            if (pkg is null) return;
            var entries = await pkg.GetAppListEntriesAsync();
            if (entries.Count == 0) return;
            var stream = await entries[0].DisplayInfo.GetLogo(new Windows.Foundation.Size(256, 256)).OpenReadAsync();
            byte[] png;
            using (var reader = new Windows.Storage.Streams.DataReader(stream))
            {
                uint n = await reader.LoadAsync((uint)Math.Min(stream.Size, 4u << 20));
                png = new byte[n];
                reader.ReadBytes(png);
            }
            stream.Dispose();
            png = await Spotlight.AppCatalog.TrimAsync(png);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, png);
            host.Post(done);
        }
        catch (Exception e) { host.LogError(e); }
    }
}
