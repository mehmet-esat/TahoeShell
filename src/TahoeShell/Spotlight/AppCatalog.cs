using System.Diagnostics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Core.Spotlight;
using TahoeShell.Dock;
using TahoeShell.Hosting;

namespace TahoeShell.Spotlight;

/// <summary>Spotlight ve Uygulamalar görünümünde gösterilen bir uygulama.</summary>
internal sealed class AppEntry(string key, string name, string? lnk, string? exe, string? aumid, byte[]? logo, bool noise = false,
    bool fullTrust = false)
{
    /// <summary>Paketli ama tam güvenli masaüstü uygulaması (Terminal, Teams…): Windows'ta yönetici olarak çalıştırılabilir.</summary>
    public bool FullTrust { get; } = fullTrust;

    /// <summary>Sistem/geliştirici aracı: Uygulamalar ızgarasında gösterilmez (aramada bulunur).</summary>
    public bool Noise { get; } = noise;

    /// <summary>Kullanım sayacı anahtarı: exe adı, yoksa AUMID, yoksa kısayol adı.</summary>
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string? LnkPath { get; } = lnk;
    public string? ExePath { get; } = exe;
    public string? Aumid { get; } = aumid;
    public byte[]? Logo { get; } = logo;
}

/// <summary>
/// Kurulu uygulamalar: Başlat menüsü kısayolları (ortak + kullanıcı) ve Mağaza (paketli) uygulamaları.
/// Arka planda yüklenir; <see cref="Refresh"/> en fazla dakikada bir yeniden tarar. İkonlar UI iş parçacığında,
/// gösterilirken çözülür: önce dock'un Tahoe ikon klasörü (exe adıyla), sonra Windows'un 256 px ikonu.
/// </summary>
internal sealed partial class AppCatalog : IDisposable
{
    private static readonly string[] Junk =
        ["uninstall", "kaldır", "readme", "help", "yardım", "documentation", "website", "web site", "release notes", "license", "lisans"];

    private readonly ShellHost _host;
    private readonly DockIcons _icons;
    private readonly Dictionary<string, nint> _jumbo = [];
    private long _loadedAt = -1; // -1: hiç yüklenmedi
    private int _loading;

    public IReadOnlyList<AppEntry> Apps { get; private set; } = [];
    public event Action? Changed;

    public AppCatalog(ShellHost host, DockIcons icons)
    {
        _host = host;
        _icons = icons;
        Refresh();
    }

    public void Refresh()
    {
        if (_loadedAt >= 0 && Environment.TickCount64 - _loadedAt < 60_000) return;
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var list = ScanShortcuts();
                try { list.AddRange(await ScanPackagesAsync()); }
                catch (Exception e) { _host.LogError(e); }
                var unique = list
                    .GroupBy(a => SearchRules.Fold(a.Name))
                    .Select(g => g.OrderBy(a => a.Noise).ThenByDescending(a => a.ExePath != null).ThenByDescending(a => a.Aumid != null).First())
                    .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                _host.Post(() =>
                {
                    Apps = unique;
                    _loadedAt = Environment.TickCount64;
                    Changed?.Invoke();
                });
            }
            catch (Exception e) { _host.LogError(e); }
            finally { Volatile.Write(ref _loading, 0); }
        });
    }

    private static List<AppEntry> ScanShortcuts()
    {
        var result = new List<AppEntry>();
        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var root in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
        })
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories).ToList(); }
            catch (Exception) { continue; }
            foreach (var lnk in files)
            {
                // Windows kısayolları diskte İngilizce adla durur ("Task Manager.lnk"); Türkçe adı desktop.ini'den gelir.
                // Gezgin'in gösterdiği adı al: "görev" araması Görev Yöneticisi'ni bulamıyordu.
                string name = DisplayName(lnk) ?? Path.GetFileNameWithoutExtension(lnk);
                string folded = SearchRules.Fold(name);
                if (Junk.Any(j => folded.Contains(SearchRules.Fold(j), StringComparison.Ordinal))) continue;
                string? target = LnkReader.ReadTarget(lnk);
                string? exe = target != null && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? target : null;
                // Yardımcı araçlar (ör. "… Uninstaller") ve belge kısayolları elenir: hedef exe değilse ve klasörse atla.
                if (target != null && exe is null && Directory.Exists(target)) continue;
                string key = exe != null ? Path.GetFileName(exe).ToLowerInvariant() : "lnk:" + folded;
                string relFolder = Path.GetRelativePath(root, Path.GetDirectoryName(lnk) ?? root);
                if (relFolder == ".") relFolder = "";
                bool noise = AppVisibility.IsNoiseShortcut(target, relFolder, windowsDir);
                result.Add(new AppEntry(key, name, lnk, exe, null, null, noise));
            }
        }
        return result;
    }

    private static async Task<List<AppEntry>> ScanPackagesAsync()
    {
        var result = new List<AppEntry>();
        var pm = new Windows.Management.Deployment.PackageManager();
        foreach (var pkg in pm.FindPackagesForUser(string.Empty))
        {
            try
            {
                if (pkg.IsFramework || pkg.IsResourcePackage || pkg.IsStub) continue;
                bool noise = AppVisibility.IsNoisePackage(pkg.Id.FamilyName,
                    pkg.SignatureKind == Windows.ApplicationModel.PackageSignatureKind.System);
                bool fullTrust = IsFullTrust(pkg);
                foreach (var entry in await pkg.GetAppListEntriesAsync())
                {
                    string name = entry.DisplayInfo.DisplayName;
                    string aumid = entry.AppUserModelId;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(aumid)) continue;
                    byte[]? logo = null;
                    try
                    {
                        var stream = await entry.DisplayInfo.GetLogo(new Windows.Foundation.Size(96, 96)).OpenReadAsync();
                        using var reader = new Windows.Storage.Streams.DataReader(stream);
                        uint n = await reader.LoadAsync((uint)Math.Min(stream.Size, 1 << 20));
                        logo = new byte[n];
                        reader.ReadBytes(logo);
                        stream.Dispose();
                        logo = await TrimAsync(logo);
                    }
                    catch (Exception) { } // logosuz uygulama da listelenir
                    result.Add(new AppEntry("aumid:" + aumid.ToLowerInvariant(), name, null, null, aumid, logo, noise, fullTrust));
                }
            }
            catch (Exception) { } // bozuk/erişilemeyen paket
        }
        return result;
    }

    /// <summary>
    /// Paket bildiriminde tam güvenli giriş noktası var mı (Windows'un "Yönetici olarak çalıştır" sunduğu uygulamalar;
    /// Hesap Makinesi gibi saf Mağaza uygulamaları yönetici olarak açılamaz).
    /// </summary>
    private static bool IsFullTrust(Windows.ApplicationModel.Package pkg)
    {
        try
        {
            string manifest = Path.Combine(pkg.InstalledLocation.Path, "AppxManifest.xml");
            return File.Exists(manifest) && File.ReadAllText(manifest).Contains("Windows.FullTrustApplication", StringComparison.Ordinal);
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Mağaza logoları küçük bir simgenin etrafında geniş saydam boşlukla gelir (görev çubuğu plakası için);
    /// Tahoe ızgarasında diğer ikonlarla aynı boyda görünsün diye saydam kenarlar kırpılır (kare kalır).
    /// </summary>
    internal static async Task<byte[]> TrimAsync(byte[] png)
    {
        try
        {
            using var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var w = new Windows.Storage.Streams.DataWriter(ms.GetOutputStreamAt(0)))
            {
                w.WriteBytes(png);
                await w.StoreAsync();
            }
            var dec = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ms);
            var px = await dec.GetPixelDataAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
                Windows.Graphics.Imaging.BitmapAlphaMode.Straight, new Windows.Graphics.Imaging.BitmapTransform(),
                Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation, Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
            byte[] data = px.DetachPixelData();
            int w0 = (int)dec.PixelWidth, h0 = (int)dec.PixelHeight;
            int minX = w0, minY = h0, maxX = -1, maxY = -1;
            for (int y = 0; y < h0; y++)
                for (int x = 0; x < w0; x++)
                    if (data[(y * w0 + x) * 4 + 3] > 16)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            if (maxX < 0) return png;
            int side = Math.Max(maxX - minX + 1, maxY - minY + 1);
            if (side >= w0 * 0.85) return png; // zaten dolu
            side = Math.Min(w0, (int)(side * 1.08f)); // küçük bir nefes payı
            int cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            int left = Math.Clamp(cx - side / 2, 0, w0 - side), top = Math.Clamp(cy - side / 2, 0, h0 - side);
            var crop = new byte[side * side * 4];
            for (int y = 0; y < side; y++)
                Buffer.BlockCopy(data, ((top + y) * w0 + left) * 4, crop, y * side * 4, side * 4);
            using var outStream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var enc = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, outStream);
            enc.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Straight,
                (uint)side, (uint)side, 96, 96, crop);
            await enc.FlushAsync();
            var result = new byte[outStream.Size];
            using var reader = new Windows.Storage.Streams.DataReader(outStream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)outStream.Size);
            reader.ReadBytes(result);
            return result;
        }
        catch (Exception) { return png; }
    }

    /// <summary>Uygulamanın ikonu (UI iş parçacığı). Dock klasöründe Tahoe ikonu varsa o.</summary>
    public (string? File, nint HIcon, byte[]? Bytes) IconFor(AppEntry app)
    {
        if (app.Aumid != null)
        {
            // Paketli uygulamalar için de Tahoe ikonu: Ayarlar → ms-settings, diğerleri adıyla (Claude → claude.png).
            string id = app.Aumid.StartsWith("windows.immersivecontrolpanel", StringComparison.OrdinalIgnoreCase)
                ? "ms-settings:"
                : new string(SearchRules.Fold(app.Name).Where(char.IsLetterOrDigit).ToArray()) + ".exe";
            if (_icons.Resolve(id, null).File is { } tahoe) return (tahoe, 0, null);
        }
        if (app.ExePath != null)
        {
            var src = _icons.Resolve(Path.GetFileName(app.ExePath).ToLowerInvariant(), app.ExePath);
            if (src.File != null || src.HIcon != 0) return (src.File, src.HIcon, null);
        }
        if (app.Logo is { Length: > 0 }) return (null, 0, app.Logo);
        if (app.LnkPath != null) return (null, Jumbo(app.LnkPath), null);
        return (null, 0, null);
    }

    /// <summary>Herhangi bir dosyanın (dosya araması sonuçları) 256 px kabuk ikonu.</summary>
    public unsafe nint Jumbo(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        // Aynı türdeki dosyalar aynı ikonu paylaşır (exe/lnk/ico hariç: her biri kendi ikonu).
        string key = ext is ".exe" or ".lnk" or ".ico" or ".url" or "" ? path.ToLowerInvariant() : ext;
        if (_jumbo.TryGetValue(key, out var h)) return h;
        nint icon = 0;
        var info = new SHFILEINFOW();
        if (SHGetFileInfoW(path, 0, &info, (uint)sizeof(SHFILEINFOW), SHGFI_SYSICONINDEX) != 0)
        {
            var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"); // IImageList
            if (SHGetImageList(SHIL_JUMBO, &iid, out nint list) == 0 && list != 0)
            {
                icon = ImageList_GetIcon(list, info.iIcon, 1 /*ILD_TRANSPARENT*/);
                Marshal.Release(list);
            }
        }
        return _jumbo[key] = icon;
    }

    /// <summary>Yönetici olarak çalıştırılabilir mi: kısayolu/exe'si olanlar ve tam güvenli paketli uygulamalar.</summary>
    public static bool CanRunAsAdmin(AppEntry app) => (app.LnkPath ?? app.ExePath) != null || (app.Aumid != null && app.FullTrust);

    public void Launch(AppEntry app, bool asAdmin = false)
    {
        try
        {
            string shellTarget = app.Aumid != null ? @"shell:AppsFolder\" + app.Aumid : app.LnkPath ?? app.ExePath!;
            var psi = asAdmin && CanRunAsAdmin(app)
                // "runas": Windows UAC onayını kendisi sorar (Başlat menüsündeki "Yönetici olarak çalıştır" ile aynı).
                ? new ProcessStartInfo(app.LnkPath ?? app.ExePath ?? shellTarget) { UseShellExecute = true, Verb = "runas" }
                : new ProcessStartInfo(shellTarget) { UseShellExecute = true };
            try { Process.Start(psi)?.Dispose(); }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return; } // UAC'de "Hayır"
            var counts = _host.Config.LaunchCounts;
            counts[app.Key] = counts.GetValueOrDefault(app.Key) + 1;
            _host.ConfigStore.Save(_host.Config);
        }
        catch (Exception e) { _host.LogError(e); }
    }

    private const uint SHGFI_DISPLAYNAME = 0x200;

    /// <summary>Kısayolun Gezgin'deki (yerelleştirilmiş) adı, uzantısız.</summary>
    private static unsafe string? DisplayName(string lnk)
    {
        var info = new SHFILEINFOW();
        if (SHGetFileInfoW(lnk, 0, &info, (uint)sizeof(SHFILEINFOW), SHGFI_DISPLAYNAME) == 0) return null;
        string n = new string(info.szDisplayName);
        if (n.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return string.IsNullOrWhiteSpace(n) ? null : n.Trim();
    }

    public int LaunchCount(AppEntry app) => _host.Config.LaunchCounts.GetValueOrDefault(app.Key);

    public void Dispose()
    {
        foreach (var h in _jumbo.Values) if (h != 0) DestroyIcon(h);
        _jumbo.Clear();
    }

    // ---- shell32 / comctl32 ----

    private const uint SHGFI_SYSICONINDEX = 0x4000;
    private const int SHIL_JUMBO = 4;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct SHFILEINFOW
    {
        public nint hIcon; public int iIcon; public uint dwAttributes;
        public fixed char szDisplayName[260];
        public fixed char szTypeName[80];
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial nint SHGetFileInfoW(string path, uint attrs, SHFILEINFOW* info, uint size, uint flags);
    [LibraryImport("shell32.dll")] private static unsafe partial int SHGetImageList(int list, Guid* iid, out nint ppv);
    [LibraryImport("comctl32.dll")] private static partial nint ImageList_GetIcon(nint list, int index, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyIcon(nint icon);
}
