using Microsoft.Win32;

namespace TahoeShell.Startup;

/// <summary>
/// Oturum açınca başlatma (spec 7.8): HKCU\Software\Microsoft\Windows\CurrentVersion\Run\TahoeShell ya da Başlangıç
/// klasöründeki TahoeShell.lnk (kurulumda bu kullanıldı). İkisinden biri varsa açık sayılır; kapatınca ikisi de kalkar.
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TahoeShell";

    private static string StartupLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "TahoeShell.lnk");

    public static bool IsEnabled()
    {
        if (File.Exists(StartupLink)) return true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Kayıt ilkeyle kilitliyse istisna fırlatır; menü bunu günlüğe yazar, kabuk kapanmaz.</summary>
    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on)
        {
            if (!File.Exists(StartupLink)) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\""); // iki kez başlamasın
            return;
        }
        key.DeleteValue(ValueName, throwOnMissingValue: false);
        if (File.Exists(StartupLink)) File.Delete(StartupLink);
    }
}
