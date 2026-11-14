using System.Text.Json;
using System.Text.Json.Serialization;

namespace TahoeShell.Core.Notifications;

/// <summary>Kabuğun kapattığı Windows bildirim balonu ayarı: kayıt defteri alt anahtarı ve önceki ShowBanner değeri.</summary>
public sealed record BannerChange(string Key, int? Original);

/// <summary>
/// Windows balonlarını kapatırken (uygulama başına ShowBanner=0) neyi değiştirdiğimizin kaydı. Kabuk çökse de bekçi
/// süreci bu dosyadan eski değerleri geri yükler; temiz çıkışta da geri yüklenip dosya silinir.
/// </summary>
public sealed class BannerMarker(string dataDir)
{
    private readonly string _path = Path.Combine(dataDir, "banners-modified.json");

    public List<BannerChange> Read()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return JsonSerializer.Deserialize(File.ReadAllText(_path), BannerJsonContext.Default.ListBannerChange) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public void Write(IReadOnlyList<BannerChange> changes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(changes.ToList(), BannerJsonContext.Default.ListBannerChange));
    }

    public void Clear()
    {
        try { File.Delete(_path); } catch (IOException) { }
    }
}

[JsonSerializable(typeof(List<BannerChange>))]
internal sealed partial class BannerJsonContext : JsonSerializerContext;
