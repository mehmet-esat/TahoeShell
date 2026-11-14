using System.Text.Json;
using System.Text.Json.Serialization;

namespace TahoeShell.Core.Taskbar;

/// <summary>Görev çubuğunun TahoeShell başlamadan önceki durumu; <paramref name="OwnerPid"/> işareti yazan kabuk (0: bilinmiyor).</summary>
public sealed record TaskbarOriginalState(bool WasAutoHide, int OwnerPid = 0)
{
    /// <summary>Bu işaret o kabuğun mu? Sahibi bilinmeyen işaret herkese aittir (güvenli taraf: geri getir).</summary>
    public bool BelongsTo(int pid) => OwnerPid == 0 || OwnerPid == pid;
}

/// <summary>
/// Çökme güvenliği işareti (spec 7.7): görev çubuğu gizlenmeden önce özgün durum diske yazılır,
/// temiz çıkışta silinir. Açılışta işaret varsa önceki süreç temiz kapanmamıştır.
/// </summary>
public sealed class TaskbarMarker(string directory)
{
    private string FilePath => Path.Combine(directory, "taskbar-modified.json");

    /// <summary>
    /// Önceki süreçten kalan işareti okur. Okunamıyorsa güvenli taraf seçilir:
    /// görev çubuğu otomatik gizli değildi sayılır (yani görünür hale getirilir).
    /// </summary>
    public bool TryReadStale(out TaskbarOriginalState state)
    {
        state = new TaskbarOriginalState(WasAutoHide: false);
        if (!File.Exists(FilePath)) return false;
        try
        {
            state = JsonSerializer.Deserialize(File.ReadAllText(FilePath), TaskbarMarkerJsonContext.Default.TaskbarOriginalState)
                    ?? state;
        }
        catch (JsonException) { }
        return true;
    }

    public void Write(TaskbarOriginalState state)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(state, TaskbarMarkerJsonContext.Default.TaskbarOriginalState));
    }

    public void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}

[JsonSerializable(typeof(TaskbarOriginalState))]
internal sealed partial class TaskbarMarkerJsonContext : JsonSerializerContext;
