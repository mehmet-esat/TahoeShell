using System.Diagnostics;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Services;

/// <summary>Denetim merkezinin tek seferlik kontrolleri: karanlık mod, ekran görüntüsü.</summary>
internal static class SystemToggles
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// Windows'u koyu ya da açık moda alır (uygulamalar ve sistem birlikte) ve değişikliği yayınlar; kabuk da dahil
    /// tüm uygulamalar yeniden başlatmadan geçer. Yayın asılı pencerelerde beklemesin diye arka planda yapılır.
    /// </summary>
    public static void SetDarkMode(bool dark, Action<Exception> onError) => Task.Run(() =>
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(PersonalizeKey))
            {
                key.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            }
            Broadcast("ImmersiveColorSet");
        }
        catch (Exception e) { onError(e); }
    });

    private static unsafe void Broadcast(string area)
    {
        fixed (char* p = area)
        {
            nuint result;
            PInvoke.SendMessageTimeout(HWND.HWND_BROADCAST, PInvoke.WM_SETTINGCHANGE, 0, (nint)p,
                SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG, 200, &result);
        }
    }

    /// <summary>Windows'un ekran alıntısı aracı; çağıran önce denetim merkezini kapatır ki görüntüde olmasın.</summary>
    public static void Screenshot(Action<Exception> onError) => Task.Run(async () =>
    {
        await Task.Delay(150);
        try { Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); }
        catch (Exception e) { onError(e); }
    });
}
