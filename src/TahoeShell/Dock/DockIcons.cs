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
    public readonly record struct Source(string? File, nint HIcon)
    {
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

    public event Action? Changed;

    public DockIcons(ShellHost host, string dataDir)
    {
        _host = host;
        Folder = Path.Combine(dataDir, "icons");
        try
        {
            Directory.CreateDirectory(Folder);
            _watcher = new FileSystemWatcher(Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) => host.Post(OnFolderChanged);
            _watcher.Created += h;
            _watcher.Changed += h;
            _watcher.Deleted += h;
            _watcher.Renamed += (_, _) => host.Post(OnFolderChanged);
        }
        catch (Exception e) { host.LogError(e); }
    }

    private bool _pendingChange;

    private void OnFolderChanged()
    {
        // Bir dosya kopyalanırken birkaç olay gelir: tek yenileme.
        if (_pendingChange) return;
        _pendingChange = true;
        var t = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(300);
        t.IsRepeating = false;
        t.Tick += (_, _) => { _pendingChange = false; Changed?.Invoke(); };
        t.Start();
    }

    public Source Resolve(string id, string? exePath)
    {
        if (FindFile(DockIconNames.Candidates(id)) is { } file) return new Source(file, 0);
        string? src = DockItems.IsUri(id) ? DockIconNames.UriIconSource(id) : exePath;
        if (src is null) return new Source(null, 0);
        return new Source(null, Extract(src, 0));
    }

    private string? FindFile(IReadOnlyList<string> names)
    {
        foreach (var n in names)
        {
            string p = Path.Combine(Folder, n);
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
        if (FindFile(full ? ["trash-full.png", "trash-full.ico"] : ["trash.png", "trash.ico"]) is { } file) return new Source(file, 0);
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
