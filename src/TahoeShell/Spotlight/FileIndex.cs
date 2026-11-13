using TahoeShell.Core.Spotlight;
using TahoeShell.Hosting;

namespace TahoeShell.Spotlight;

internal sealed record FileHit(string Name, string Path, bool IsFolder, DateTime Modified);

/// <summary>
/// Dosya araması: kullanıcı klasörleri (Masaüstü, Belgeler, İndirilenler, Resimler, Müzik, Videolar) en fazla
/// 5 düzey derinlikte ve 50 000 öğeye kadar arka planda taranır (gizli klasörler, node_modules, .git atlanır).
/// Spotlight açılınca, son taramadan 5 dakika geçtiyse yenilenir. Windows Arama dizinine bağlı değildir.
/// </summary>
internal sealed class FileIndex
{
    private const int MaxEntries = 50_000, MaxDepth = 5;
    private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", ".git", "bin", "obj", "$RECYCLE.BIN", "AppData", "__pycache__", ".vs", ".idea" };

    private readonly ShellHost _host;
    private (string Folded, FileHit Hit)[] _entries = [];
    private long _scannedAt = -1; // -1: hiç taranmadı
    private int _scanning;

    public event Action? Changed;

    public FileIndex(ShellHost host) => _host = host;

    public void Refresh()
    {
        if (_scannedAt >= 0 && Environment.TickCount64 - _scannedAt < 5 * 60_000) return;
        if (Interlocked.Exchange(ref _scanning, 1) == 1) return;
        _ = Task.Run(() =>
        {
            try
            {
                var list = new List<(string, FileHit)>(4096);
                foreach (var root in Roots())
                    if (Directory.Exists(root)) Walk(root, 0, list);
                var arr = list.ToArray();
                _host.Post(() =>
                {
                    _entries = arr;
                    _scannedAt = Environment.TickCount64;
                    Changed?.Invoke();
                });
            }
            catch (Exception e) { _host.LogError(e); }
            finally { Volatile.Write(ref _scanning, 0); }
        });
    }

    private static IEnumerable<string> Roots()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Path.Combine(home, "Downloads");
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
    }

    private static void Walk(string dir, int depth, List<(string, FileHit)> list)
    {
        if (list.Count >= MaxEntries) return;
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, RecurseSubdirectories = false };
        try
        {
            foreach (var info in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", opts))
            {
                if (list.Count >= MaxEntries) return;
                bool isDir = info is DirectoryInfo;
                if (isDir && (SkipDirs.Contains(info.Name) || info.Name.StartsWith('.'))) continue;
                // Bağlantı noktaları (OneDrive dışı junction'lar) döngü yapmasın.
                if (isDir && info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget != null) continue;
                list.Add((SearchRules.Fold(info.Name), new FileHit(info.Name, info.FullName, isDir, info.LastWriteTime)));
                if (isDir && depth + 1 < MaxDepth) Walk(info.FullName, depth + 1, list);
            }
        }
        catch (Exception) { } // erişilemeyen klasör
    }

    /// <summary>Ada göre en iyi eşleşmeler; eşit puanda yeni değiştirilen önce.</summary>
    public List<FileHit> Search(string query, int max)
    {
        string q = query.Trim();
        if (q.Length < 2) return [];
        var hits = new List<(int Score, FileHit Hit)>();
        foreach (var (folded, hit) in _entries)
        {
            // Hızlı ön eleme: katlanmış adda sorgunun ilk harfi yoksa puanlamaya gerek yok.
            if (folded.IndexOf(SearchRules.Fold(q[..1]), StringComparison.Ordinal) < 0) continue;
            int s = SearchRules.Score(q, hit.Name);
            if (s >= SearchRules.Contains) hits.Add((s, hit));
        }
        return hits.OrderByDescending(h => h.Score).ThenByDescending(h => h.Hit.Modified).Take(max).Select(h => h.Hit).ToList();
    }

    /// <summary>Son değiştirilen dosyalar (Dosyalar kipinde sorgu boşken).</summary>
    public List<FileHit> Recent(int max) =>
        _entries.Where(e => !e.Hit.IsFolder).OrderByDescending(e => e.Hit.Modified).Take(max).Select(e => e.Hit).ToList();
}
