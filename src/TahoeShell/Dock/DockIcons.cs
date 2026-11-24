using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Hosting;

namespace TahoeShell.Dock;

/// <summary>
/// Dock ikonları: önce <c>%APPDATA%\TahoeShell\icons\</c> (exe adı .png/.ico), yoksa Windows'un 256 px ikonu
/// (squircle kutuda gösterilir). Klasör izlenir; değişince <see cref="Changed"/>. Çöp Kutusu: trash(-full).png ya da
/// Windows'un stok ikonu. Çıkarılan HICON'ların sahibi bu sınıftır.
/// </summary>
internal sealed unsafe partial class DockIcons : IDisposable
{
    /// <param name="Version">Dosyanın son yazılma zamanı: aynı adlı ikon değiştirilince kaynak eşit sayılmasın, dock
    /// eski resmi göstermeye devam etmesin.</param>
    public readonly record struct Source(string? File, nint HIcon, long Version = 0)
    {
        public static Source FromFile(string file)
        {
            long v = 0;
            try { v = System.IO.File.GetLastWriteTimeUtc(file).Ticks; } catch (Exception) { }
            return new Source(file, 0, v);
        }

        /// <summary>Windows ikonu: Tahoe'ya uysun diye beyaz squircle içinde.</summary>
        public bool NeedsSquircle => File is null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHSTOCKICONINFO
    {
        public uint cbSize; public nint hIcon; public int iSysImageIndex; public int iIcon;
        public fixed char szPath[260];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO { public uint cbSize; public long i64Size; public long i64NumItems; }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PrivateExtractIconsW(string file, int index, int cx, int cy, nint* icons, uint* ids, uint count, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyIcon(nint icon);
    [LibraryImport("shell32.dll")] private static partial int SHGetStockIconInfo(uint siid, uint flags, SHSTOCKICONINFO* info);
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHQueryRecycleBinW(string? root, SHQUERYRBINFO* info);
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHEmptyRecycleBinW(nint hwnd, string? root, uint flags);

    private readonly ShellHost _host;
    private readonly Dictionary<string, nint> _extracted = [];
    private readonly FileSystemWatcher? _watcher;

    public string Folder { get; }

    /// <summary>
    /// Kendi ürettiğimiz ikonlar (Mağaza paketlerinin logoları): kullanıcının Tahoe ikon klasörüne karışmasın diye ayrı.
    /// </summary>
    public string CacheFolder { get; }

    private readonly HashSet<string> _packageLogoPending = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;

    public DockIcons(ShellHost host, string dataDir)
    {
        _host = host;
        Folder = Path.Combine(dataDir, "icons");
        CacheFolder = Path.Combine(dataDir, "icon-cache");
        try
        {
            Directory.CreateDirectory(Folder);
            WriteBuiltInIcons();
            _watcher = new FileSystemWatcher(Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) => host.Post(OnFolderChanged);
            _watcher.Created += h;
            _watcher.Changed += h;
            _watcher.Deleted += h;
            _watcher.Renamed += (_, _) => host.Post(OnFolderChanged);
        }
        catch (Exception e) { host.LogError(e); }
    }

    /// <summary>
    /// Kabuğun kendi ikonları (yoksa yazılır; kullanıcı aynı adla PNG koyarsa o kullanılır). Uygulamalar ikonu:
    /// beyaz kare, üstte arama çubuğu, altında renkli kutucuklar (Tahoe'daki Uygulamalar fikri, kendi çizimimiz).
    /// </summary>
    private void WriteBuiltInIcons()
    {
        string codex = Path.Combine(Folder, "codex.svg");
        if (!File.Exists(codex))
            File.WriteAllText(codex, """
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
                  <defs>
                    <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#303740"/><stop offset="1" stop-color="#111419"/></linearGradient>
                  </defs>
                  <rect x="6" y="6" width="88" height="88" rx="21" fill="url(#bg)"/>
                  <rect x="6.5" y="6.5" width="87" height="87" rx="20.5" fill="none" stroke="#ffffff" stroke-opacity="0.14"/>
                  <path d="m27 35 17 15-17 15" fill="none" stroke="#ffffff" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/>
                  <path d="M52 66h19" stroke="#67e8b5" stroke-width="7" stroke-linecap="round"/>
                </svg>
                """);
        string downloads = Path.Combine(Folder, "downloads.svg");
        if (!File.Exists(downloads))
            File.WriteAllText(downloads, """
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
                  <defs>
                    <linearGradient id="back" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5fb4f5"/><stop offset="1" stop-color="#3b93e3"/></linearGradient>
                    <linearGradient id="front" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#8ccfff"/><stop offset="1" stop-color="#55aef2"/></linearGradient>
                  </defs>
                  <path d="M10 26a6 6 0 0 1 6-6h20l7 7h41a6 6 0 0 1 6 6v45a6 6 0 0 1-6 6H16a6 6 0 0 1-6-6z" fill="url(#back)"/>
                  <rect x="10" y="34" width="80" height="50" rx="6" fill="url(#front)"/>
                  <rect x="10.5" y="34.5" width="79" height="49" rx="5.5" fill="none" stroke="#ffffff" stroke-opacity="0.35"/>
                  <path d="M50 44v24M40 59l10 10 10-10" fill="none" stroke="#1f6fc4" stroke-opacity="0.75" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>
                </svg>
                """);
        string apps = Path.Combine(Folder, "apps.svg");
        if (File.Exists(apps)) return;
        File.WriteAllText(apps, """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
              <defs>
                <linearGradient id="bg" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset="1" stop-color="#e9ebf0"/></linearGradient>
                <linearGradient id="bar" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#d9dce3"/><stop offset="1" stop-color="#c9cdd6"/></linearGradient>
              </defs>
              <rect x="6" y="6" width="88" height="88" rx="21" fill="url(#bg)"/>
              <rect x="6.5" y="6.5" width="87" height="87" rx="20.5" fill="none" stroke="#000" stroke-opacity="0.08"/>
              <rect x="19" y="20" width="62" height="13" rx="6.5" fill="url(#bar)"/>
              <circle cx="27" cy="26.2" r="3" fill="none" stroke="#8a8f99" stroke-width="1.6"/>
              <path d="M29.2 28.4 31.4 30.6" stroke="#8a8f99" stroke-width="1.8" stroke-linecap="round"/>
              <rect x="22" y="44" width="14" height="14" rx="4" fill="#ff8a2a"/>
              <rect x="43" y="44" width="14" height="14" rx="4" fill="#f2367f"/>
              <rect x="64" y="44" width="14" height="14" rx="4" fill="#43d6a0"/>
              <rect x="22" y="65" width="14" height="14" rx="4" fill="#c27bff"/>
              <rect x="43" y="65" width="14" height="14" rx="4" fill="#47b6ff"/>
              <rect x="64" y="65" width="14" height="14" rx="4" fill="#c7cad1"/>
            </svg>
            """);
    }

    private bool _pendingChange;

    private void OnFolderChanged()
    {
        // Bir dosya kopyalanırken birkaç olay gelir: tek yenileme.
        if (_pendingChange) return;
        _pendingChange = true;
        _host.After(TimeSpan.FromMilliseconds(300), () => { _pendingChange = false; Changed?.Invoke(); });
    }

    public Source Resolve(string id, string? exePath)
    {
        if (FindFile(DockIconNames.Candidates(id)) is { } file) return Source.FromFile(file);
        string? src = DockItems.IsUri(id) ? DockIconNames.UriIconSource(id) : exePath;
        if (src is null) return new Source(null, 0);
        nint icon = Extract(src, 0);
        // Mağaza uygulamalarının exe'lerinde çoğu zaman ikon kaynağı yok (ikon paketin logosunda): dock'ta boş kalıyordu.
        if (icon == 0 && IsPackaged(src)) CachePackageLogo(src);
        return new Source(null, icon);
    }

    private static bool IsPackaged(string path) =>
        path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Paketli exe'nin paket logosunu (Başlat'taki ikonu) <see cref="CacheFolder"/>'a &lt;exe&gt;.png olarak yazar; bitince
    /// <see cref="Changed"/> ile dock yeniden kurulur ve <see cref="Resolve"/> dosyayı bulur. Klasör adı paketin tam adıdır.
    /// </summary>
    private void CachePackageLogo(string exePath)
    {
        string name = Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
        string target = Path.Combine(CacheFolder, name + ".png");
        if (File.Exists(target) || !_packageLogoPending.Add(name)) return;
        _ = PackageLogo.WriteAsync(exePath, target, _host, () => Changed?.Invoke());
    }

    private string? FindFile(IReadOnlyList<string> names)
    {
        foreach (var n in names)
        {
            string p = Path.Combine(Folder, n);
            if (File.Exists(p)) return p;
        }
        foreach (var n in names) // Tahoe ikonu yoksa: kendi ürettiğimiz paket logosu
        {
            string p = Path.Combine(CacheFolder, n);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    private nint Extract(string file, int index)
    {
        string key = file.ToLowerInvariant() + "|" + index;
        if (_extracted.TryGetValue(key, out var h)) return h;
        nint icon = 0;
        uint id;
        if (PrivateExtractIconsW(file, index, 256, 256, &icon, &id, 1, 0) == 0) icon = 0;
        return _extracted[key] = icon;
    }

    public bool TrashFull()
    {
        var info = new SHQUERYRBINFO { cbSize = (uint)sizeof(SHQUERYRBINFO) };
        return SHQueryRecycleBinW(null, &info) == 0 && info.i64NumItems > 0;
    }

    public Source Trash(bool full)
    {
        if (FindFile(full ? ["trash-full.png", "trash-full.ico"] : ["trash.png", "trash.ico"]) is { } file) return Source.FromFile(file);
        var info = new SHSTOCKICONINFO { cbSize = (uint)sizeof(SHSTOCKICONINFO) };
        if (SHGetStockIconInfo(full ? 32u : 31u, 0 /*SHGSI_ICONLOCATION*/, &info) != 0) return new Source(null, 0);
        string path = new string(info.szPath);
        // Stok ikon zaten çöp kutusu şeklinde: squircle istemez; File null olduğu için çağıran yine de kutu çizmesin diye
        // ayrı işaretlenir (bkz. DockWindow).
        return new Source(null, Extract(Environment.ExpandEnvironmentVariables(path), info.iIcon));
    }

    /// <summary>Windows'un onayıyla boşaltır.</summary>
    public void EmptyTrash(nint owner)
    {
        int hr = SHEmptyRecycleBinW(owner, null, 0);
        if (hr < 0 && hr != unchecked((int)0x8000FFFF)) _host.LogError(new COMException("Çöp Kutusu boşaltılamadı", hr));
    }

    /// <summary>Klasör değişince çıkarılmış ikonları bırakmaz (Windows ikonları değişmez); yalnızca kapanışta.</summary>
    public void Dispose()
    {
        _watcher?.Dispose();
        foreach (var h in _extracted.Values) if (h != 0) DestroyIcon(h);
        _extracted.Clear();
    }
}
