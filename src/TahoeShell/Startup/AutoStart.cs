using Microsoft.Win32;

namespace TahoeShell.Startup;

/// <summary>Oturum açınca başlatma (spec 7.8): HKCU\Software\Microsoft\Windows\CurrentVersion\Run\TahoeShell.</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TahoeShell";

    public static bool IsEnabled()
    {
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
        if (on) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
