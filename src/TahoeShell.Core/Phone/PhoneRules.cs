using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TahoeShell.Core.Phone;

/// <summary>Köprü'nün veri klasörü ve kanalının adı.</summary>
/// <remarks>Ad kuralı Köprü'dekiyle aynı: <c>KOPRU_DIR</c> başka bir klasör gösteriyorsa (denemeler) ada ek gelir.</remarks>
public sealed record PhoneEndpoint(string Directory, string PipeName)
{
    public static PhoneEndpoint Of(string userProfile, string? overridden)
    {
        string usual = Path.Combine(userProfile, ".kopru");
        string directory = string.IsNullOrEmpty(overridden) ? usual : Path.GetFullPath(overridden);
        if (KeyOf(directory) == KeyOf(usual)) return new(directory, "kopru-v1");
        string suffix = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(KeyOf(directory))).AsSpan(0, 8));
        return new(directory, "kopru-v1-" + suffix);
    }

    public string AgentPath => Path.Combine(Directory, "bin", "Kopru.Agent.exe");

    private static string KeyOf(string directory) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
}

/// <summary>Kanala yazılan istekler; her biri satır sonuyla biten tek bir JSON satırı.</summary>
public static class PhoneRequests
{
    public static byte[] Simple(long id, string command) => Write(id, command, null);
    public static byte[] Send(long id, IEnumerable<string> paths) => Write(id, "send", w =>
    {
        w.WriteStartArray("paths");
        foreach (string p in paths) w.WriteStringValue(p);
        w.WriteEndArray();
    });
    public static byte[] Transfer(long id, string command, string transfer) => Write(id, command, w => w.WriteString("xfer", transfer));
    public static byte[] Dismiss(long id, string key) => Write(id, "notif.dismiss", w => w.WriteString("key", key));
    public static byte[] Call(long id, string key, bool answer) => Write(id, answer ? "call.answer" : "call.decline", w => w.WriteString("key", key));
    public static byte[] Ring(long id, bool on) => Write(id, "ring", w => w.WriteBoolean("on", on));

    private static byte[] Write(long id, string command, Action<Utf8JsonWriter>? more)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("id", id);
            w.WriteString("cmd", command);
            more?.Invoke(w);
            w.WriteEndObject();
        }
        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }
}

public static class PhoneText
{
    public static string Status(PhoneFeed f) => f.State switch
    {
        "connected" when f.Battery is { } b => $"Bağlı, pil %{b}" + (f.Charging ? ", şarj oluyor" : ""),
        "connected" => "Bağlı",
        "searching" => "Aranıyor",
        "needs-repair" => "Yeniden eşleştirmek gerekiyor",
        "version" => f.Outdated == "phone" ? "Telefondaki Köprü'yü güncelleyin" : "Bilgisayardaki Köprü'yü güncelleyin",
        _ => "Bağlı değil",
    };

    public static string Transfer(PhoneTransfer t) => t.State switch
    {
        "waiting" => "Sırada",
        "active" when t.Size is > 0 and var size => $"{(t.Incoming ? "Alınıyor" : "Gönderiliyor")}, %{Math.Min(100, t.Done * 100 / size)}",
        "active" => t.Incoming ? "Alınıyor" : "Gönderiliyor",
        "done" => t.Incoming ? "Telefondan geldi" : "Telefona gitti",
        "cancelled" => "İptal edildi",
        _ => t.Reason switch
        {
            "full" => t.Incoming ? "Alınamadı, diskte yer yok" : "Gönderilemedi, telefonda yer yok",
            "offline" => "Gönderilemedi, telefon bağlı değil",
            _ => "Yarıda kaldı",
        },
    };

    public static string? Problem(string? error) => error switch
    {
        null => null,
        "offline" => "Telefon bağlı değil",
        "not-told" => "Eşleşmeyi telefondan da kaldırın",
        "no-file" => "Dosya bulunamadı",
        "folder" => "Klasör gönderilemiyor, içindeki dosyaları seçin",
        _ => "İşlem yapılamadı",
    };
}

public static class PhoneDrawing
{
    /// <summary>Kodun koyu kareleri tek bir SVG yolu olarak; birim, bir kare.</summary>
    public static string QrPath(IReadOnlyList<string> rows)
    {
        var path = new StringBuilder();
        for (int y = 0; y < rows.Count; y++)
            for (int x = 0; x < rows[y].Length;)
            {
                int end = x;
                while (end < rows[y].Length && rows[y][end] == '1') end++;
                if (end > x) path.Append(CultureInfo.InvariantCulture, $"M{x} {y}h{end - x}v1h-{end - x}z");
                x = Math.Max(end, x + 1);
            }
        return path.ToString();
    }

    /// <summary>Pil simgesindeki dolu yüksekliğin adımı (0-10): simge her yüzdede yeniden çizilmesin.</summary>
    public static int BatteryStep(int percent) => Math.Clamp((percent + 5) / 10, percent > 0 ? 1 : 0, 10);
}

/// <summary>Windows'un dosya seçme penceresinin sonucu: tek dosyada tam yol, birden çoksa klasör ve adlar, hepsi '\0' ile ayrılmış.</summary>
public static class FileDialogResult
{
    public static IReadOnlyList<string> Parse(ReadOnlySpan<char> buffer)
    {
        var parts = new List<string>();
        while (buffer.IndexOf('\0') is > 0 and var end)
        {
            parts.Add(buffer[..end].ToString());
            buffer = buffer[(end + 1)..];
        }
        return parts.Count <= 1 ? parts : [.. parts.Skip(1).Select(name => Path.Combine(parts[0], name))];
    }
}
