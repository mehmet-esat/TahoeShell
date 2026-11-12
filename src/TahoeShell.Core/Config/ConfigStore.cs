using System.Text.Json;

namespace TahoeShell.Core.Config;

/// <summary>Ayarları <c>&lt;directory&gt;\config.json</c> dosyasında tutar.</summary>
public sealed class ConfigStore(string directory)
{
    private string FilePath => Path.Combine(directory, "config.json");

    /// <summary>
    /// Ayarları okur. Dosya yoksa varsayılanlar; bozuksa varsayılanlar ve bozuk dosya
    /// <c>config.json.bak</c> olarak saklanır.
    /// </summary>
    public ShellConfig Load()
    {
        if (!File.Exists(FilePath)) return new ShellConfig();
        try
        {
            using var stream = File.OpenRead(FilePath);
            var config = JsonSerializer.Deserialize(stream, ShellConfigJsonContext.Default.ShellConfig) ?? new ShellConfig();
            config.PinnedApps ??= [.. ShellConfig.DefaultPinnedApps];
            return config;
        }
        catch (JsonException)
        {
            try { File.Copy(FilePath, FilePath + ".bak", overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return new ShellConfig();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Dosya kilitli (OneDrive, düzenleyici) ya da erişim yok: kabuk yine de açılsın.
            return new ShellConfig();
        }
    }

    /// <summary>Atomik kaydeder: önce geçici dosyaya yazar, sonra yerine taşır.</summary>
    public void Save(ShellConfig config)
    {
        Directory.CreateDirectory(directory);
        string tmp = FilePath + ".tmp";
        using (var stream = File.Create(tmp))
            JsonSerializer.Serialize(stream, config, ShellConfigJsonContext.Default.ShellConfig);
        File.Move(tmp, FilePath, overwrite: true);
    }
}
