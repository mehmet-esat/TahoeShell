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

    /// <summary>Ekran yansıtma (Windows "Yansıt" paneli, Win+K). Klavye kancası enjekte tuşları yok sayar.</summary>
    public static void Cast(Action<Exception> onError) => SendWinCombo(0x4B /*K*/, onError);

    /// <summary>Windows Hızlı Ayarlar (Win+A): "Denetimleri Düzenle" oradaki düzenleme sayfasına götürür.</summary>
    public static void QuickSettings(Action<Exception> onError) => SendWinCombo(0x41 /*A*/, onError);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct KeyInput { public uint type; public ushort vk, scan; public uint flags, time; public nint extra; private ulong pad; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern unsafe uint SendInput(uint count, KeyInput* inputs, int size);

    private static void SendWinCombo(ushort vk, Action<Exception> onError) => Task.Run(async () =>
    {
        await Task.Delay(180); // denetim merkezi kapansın, odak geri dönsün
        try { SendCombo(vk); }
        catch (Exception e) { onError(e); }
    });

    private static unsafe void SendCombo(ushort vk)
    {
        {
            var k = stackalloc KeyInput[4];
            k[0] = new KeyInput { type = 1, vk = 0x5B, flags = 1 };
            k[1] = new KeyInput { type = 1, vk = vk };
            k[2] = new KeyInput { type = 1, vk = vk, flags = 2 };
            k[3] = new KeyInput { type = 1, vk = 0x5B, flags = 2 | 1 };
            SendInput(4, k, sizeof(KeyInput));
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
