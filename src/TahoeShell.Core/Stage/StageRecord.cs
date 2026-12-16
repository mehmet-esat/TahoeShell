using System.Text.Json;
using System.Text.Json.Serialization;

namespace TahoeShell.Core.Stage;

/// <summary>
/// Sahne Yöneticisi'nin ekran dışına taşıdığı pencere: eski sol üst köşesi ve koyduğumuz yer (piksel).
/// <paramref name="Minimized"/>: kullanıcı küçülttüğü için şeride alındı (küçültülmüş pencerenin canlı resmi
/// çizilmediğinden ekran dışında açıldı). Geri konurken Windows'un özgün yerleşimi kullanılır:
/// <paramref name="Maximized"/> (büyütülmüş olarak açılacaktı) ve Normal* (çalışma alanı koordinatlarında normal yeri).
/// </summary>
public readonly record struct MovedWindow(long Hwnd, int Left, int Top, int OffLeft, int OffTop,
    bool Minimized = false, bool Maximized = false, int NormalLeft = 0, int NormalTop = 0, int NormalRight = 0, int NormalBottom = 0)
{
    /// <summary>Pencere hâlâ bizim koyduğumuz yerde mi; kullanıcı kendisi taşıdıysa geri koyarken dokunulmaz.</summary>
    public bool IsRestorable(int currentLeft, int currentTop) => currentLeft == OffLeft && currentTop == OffTop;
}

/// <summary>
/// Taşınan pencerelerin kaydı (<c>&lt;directory&gt;\stage.json</c>): kabuk çökerse bekçi süreç pencereleri buradan
/// eski yerlerine koyar. Boş liste dosyayı siler.
/// </summary>
public sealed class StageRecordStore(string directory)
{
    private string FilePath => Path.Combine(directory, "stage.json");

    public List<MovedWindow> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            using var stream = File.OpenRead(FilePath);
            return JsonSerializer.Deserialize(stream, StageRecordJsonContext.Default.ListMovedWindow) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Atomik kaydeder (geçici dosya, sonra yerine taşıma); liste boşsa dosyayı siler.</summary>
    public void Save(IReadOnlyList<MovedWindow> windows)
    {
        if (windows.Count == 0)
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            return;
        }
        Directory.CreateDirectory(directory);
        string tmp = FilePath + ".tmp";
        using (var stream = File.Create(tmp))
            JsonSerializer.Serialize(stream, windows.ToList(), StageRecordJsonContext.Default.ListMovedWindow);
        File.Move(tmp, FilePath, overwrite: true);
    }

    public static List<MovedWindow> Without(IReadOnlyList<MovedWindow> list, long hwnd) =>
        list.Where(m => m.Hwnd != hwnd).ToList();
}

[JsonSerializable(typeof(List<MovedWindow>))]
internal sealed partial class StageRecordJsonContext : JsonSerializerContext;
