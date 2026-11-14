using System.Diagnostics;
using TahoeShell.Core.Menus;
using TahoeShell.Hosting;
using TahoeShell.Startup;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Shutdown;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;

namespace TahoeShell.Menus;

/// <summary>
/// Menü çubuğundaki menülerin içerikleri (spec 7.3). Komutlar, menü açılmadan önce ön planda olan
/// pencereye (<c>target</c>) uygulanır; menü kapanırken odak ona geri verildiği için kısayollar ona gider.
/// </summary>
internal static unsafe class MenuCommands
{
    private const uint SC_MINIMIZE = 0xF020, SC_MAXIMIZE = 0xF030, SC_RESTORE = 0xF120, SC_CLOSE = 0xF060;

    /// <summary>Onay isteyen komutlar için ikinci bir küçük menü açar (başlık + onay + vazgeç).</summary>
    public delegate void Confirm(string question, string confirmText, Action action);

    /// <summary>Menü kapandıktan sonra aynı yerde başka bir menü açar (alt menü yerine).</summary>
    public delegate void ShowMenu(IReadOnlyList<MenuItem> items);

    public static IReadOnlyList<MenuItem> Logo(ShellHost host, Confirm confirm, ShowMenu show) =>
    [
        new("Bu Bilgisayar Hakkında", () => Open("ms-settings:about")),
        new("Sistem Ayarları…", () => Open("ms-settings:")),
        MenuItem.Separator,
        new("Uyku", Sleep),
        new("Yeniden Başlat…", () => confirm("Bilgisayar şimdi yeniden başlatılsın mı?", "Yeniden Başlat",
            () => Run("shutdown.exe", "/r /t 0"))),
        new("Kapat…", () => confirm("Bilgisayar şimdi kapatılsın mı?", "Kapat",
            () => Run("shutdown.exe", "/s /t 0"))),
        MenuItem.Separator,
        new("Oturumu Kapat…", () => confirm("Oturum şimdi kapatılsın mı?", "Oturumu Kapat",
            () => PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_LOGOFF, 0))),
        MenuItem.Separator,
        new("Oturum açınca başlat", () => AutoStart.Set(!AutoStart.IsEnabled()), IsChecked: AutoStart.IsEnabled()),
        new("Etkin Köşeler…", () => show(HotCornerMenu(host, show))),
        new("TahoeShell'den Çık", host.Exit),
    ];

    /// <summary>Uygulama adı menüsü (macOS'taki uygulama menüsünün genel karşılığı).</summary>
    public static IReadOnlyList<MenuItem> App(string appName, HWND target) =>
    [
        new($"{appName} Gizle", () => SysCommand(target, SC_MINIMIZE), IsEnabled: !IsShellTarget(target)),
        MenuItem.Separator,
        new($"{appName} Uygulamasından Çık", () => SysCommand(target, SC_CLOSE), IsEnabled: !IsShellTarget(target)),
    ];

    public static IReadOnlyList<MenuItem> File(HWND target) =>
    [
        new("Yeni Pencere", () => Keys(target, VIRTUAL_KEY.VK_N), Shortcut: "Ctrl+N"),
        new("Kapat", () => Keys(target, VIRTUAL_KEY.VK_W), Shortcut: "Ctrl+W"),
    ];

    public static IReadOnlyList<MenuItem> Edit(HWND target) =>
    [
        new("Geri Al", () => Keys(target, VIRTUAL_KEY.VK_Z), Shortcut: "Ctrl+Z"),
        MenuItem.Separator,
        new("Kes", () => Keys(target, VIRTUAL_KEY.VK_X), Shortcut: "Ctrl+X"),
        new("Kopyala", () => Keys(target, VIRTUAL_KEY.VK_C), Shortcut: "Ctrl+C"),
        new("Yapıştır", () => Keys(target, VIRTUAL_KEY.VK_V), Shortcut: "Ctrl+V"),
        new("Tümünü Seç", () => Keys(target, VIRTUAL_KEY.VK_A), Shortcut: "Ctrl+A"),
    ];

    public static IReadOnlyList<MenuItem> View(HWND target) =>
    [
        new("Tam Ekran", () => Keys(target, VIRTUAL_KEY.VK_F11, ctrl: false), Shortcut: "F11"),
    ];

    public static IReadOnlyList<MenuItem> Go() =>
    [
        new("Masaüstü", () => OpenKnownFolder(PInvoke.FOLDERID_Desktop)),
        new("Belgeler", () => OpenKnownFolder(PInvoke.FOLDERID_Documents)),
        new("İndirilenler", () => OpenKnownFolder(PInvoke.FOLDERID_Downloads)),
        MenuItem.Separator,
        new("Bu Bilgisayar", () => Run("explorer.exe", "shell:MyComputerFolder")),
    ];

    public static IReadOnlyList<MenuItem> Window(HWND target)
    {
        bool enabled = !IsShellTarget(target);
        return
        [
            new("Küçült", () => SysCommand(target, SC_MINIMIZE), IsEnabled: enabled),
            new(PInvoke.IsZoomed(target) ? "Önceki Boyut" : "Büyüt",
                () => SysCommand(target, PInvoke.IsZoomed(target) ? SC_RESTORE : SC_MAXIMIZE), IsEnabled: enabled),
            MenuItem.Separator,
            new("Kapat", () => SysCommand(target, SC_CLOSE), IsEnabled: enabled),
        ];
    }

    public static IReadOnlyList<MenuItem> Help() =>
    [
        new("Windows Yardımı", () => Open("https://support.microsoft.com")),
    ];

    /// <summary>Menü başlığı kimliğinden içerik.</summary>
    /// <summary>Etkin köşeler: her köşe bir satır (sağda şu anki eylemi); tıklanınca eylem listesi açılır.</summary>
    private static IReadOnlyList<MenuItem> HotCornerMenu(ShellHost host, ShowMenu show)
    {
        var items = new List<MenuItem> { new("Etkin Köşeler", IsHeader: true), MenuItem.Separator };
        foreach (var corner in TahoeShell.Core.Config.HotCorners.All)
        {
            var current = TahoeShell.Core.Config.HotCorners.Get(host.Config, corner);
            items.Add(new(TahoeShell.Core.Config.HotCorners.Label(corner), () => show(ActionMenu(host, corner)),
                Shortcut: TahoeShell.Core.Config.HotCorners.Label(current)));
        }
        return items;
    }

    private static IReadOnlyList<MenuItem> ActionMenu(ShellHost host, TahoeShell.Core.Config.HotCorner corner)
    {
        var current = TahoeShell.Core.Config.HotCorners.Get(host.Config, corner);
        var items = new List<MenuItem> { new(TahoeShell.Core.Config.HotCorners.Label(corner), IsHeader: true), MenuItem.Separator };
        foreach (var a in TahoeShell.Core.Config.HotCorners.Actions)
        {
            items.Add(new(TahoeShell.Core.Config.HotCorners.Label(a), () =>
            {
                TahoeShell.Core.Config.HotCorners.Set(host.Config, corner, a);
                try { host.ConfigStore.Save(host.Config); }
                catch (Exception e) { host.LogError(e); }
            }, IsChecked: a == current));
        }
        return items;
    }

    public static IReadOnlyList<MenuItem>? For(string id, ShellHost host, string appName, HWND target, Confirm confirm, ShowMenu show) => id switch
    {
        "logo" => Logo(host, confirm, show),
        "app" => App(appName, target),
        "Dosya" => File(target),
        "Düzen" => Edit(target),
        "Görünüm" => View(target),
        "Git" => Go(),
        "Pencere" => Window(target),
        "Yardım" => Help(),
        _ => null,
    };

    // ---- yardımcılar ----

    /// <summary>
    /// Hedef masaüstü/kabuk mu: masaüstüne SC_CLOSE ya da Alt+F4 göndermek Windows'un "Kapat" iletişim
    /// kutusunu açar; bu yüzden pencere komutları masaüstünde devre dışıdır.
    /// </summary>
    public static bool IsShellTarget(HWND target)
    {
        if (target.IsNull || target == PInvoke.GetShellWindow()) return true;
        Span<char> buf = stackalloc char[32];
        int n = PInvoke.GetClassName(target, buf);
        var name = buf[..Math.Max(n, 0)];
        return name.SequenceEqual("Progman") || name.SequenceEqual("WorkerW") || name.SequenceEqual("Shell_TrayWnd");
    }

    private static void SysCommand(HWND target, uint command)
    {
        if (!IsShellTarget(target)) PInvoke.PostMessage(target, PInvoke.WM_SYSCOMMAND, command, 0);
    }

    /// <summary>Uyku: SetSuspendState, işlem belirtecinde kapatma yetkisi etkin olmadan başarısız olur.</summary>
    private static void Sleep()
    {
        EnableShutdownPrivilege();
        if (!PInvoke.SetSuspendState(false, false, false))
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError(), "Uyku başlatılamadı");
    }

    private static void EnableShutdownPrivilege()
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(),
                TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
        try
        {
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };
            fixed (char* name = PInvoke.SE_SHUTDOWN_NAME)
                if (!PInvoke.LookupPrivilegeValue(null, name, &tp.Privileges.e0.Luid))
                    throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
            tp.Privileges.e0.Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED;
            if (!PInvoke.AdjustTokenPrivileges(token, false, &tp, 0, null, null))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
        }
        finally { PInvoke.CloseHandle(token); }
    }

    /// <summary>Hedef pencereye (öne alınmış olmalı) Ctrl+tuş ya da tek tuş gönderir.</summary>
    private static void Keys(HWND target, VIRTUAL_KEY key, bool ctrl = true)
    {
        if (IsShellTarget(target)) return;
        PInvoke.SetForegroundWindow(target);
        Span<INPUT> inputs = stackalloc INPUT[4];
        int n = 0;
        if (ctrl) inputs[n++] = Key(VIRTUAL_KEY.VK_CONTROL, up: false);
        inputs[n++] = Key(key, up: false);
        inputs[n++] = Key(key, up: true);
        if (ctrl) inputs[n++] = Key(VIRTUAL_KEY.VK_CONTROL, up: true);
        PInvoke.SendInput(inputs[..n], sizeof(INPUT));
    }

    private static INPUT Key(VIRTUAL_KEY vk, bool up) => new()
    {
        type = INPUT_TYPE.INPUT_KEYBOARD,
        Anonymous = new() { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0 } },
    };

    private static void OpenKnownFolder(Guid folder)
    {
        PWSTR path;
        if (PInvoke.SHGetKnownFolderPath(&folder, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, HANDLE.Null, &path).Failed) return;
        try { Run("explorer.exe", $"\"{path}\""); }
        finally { PInvoke.CoTaskMemFree(path); }
    }

    private static void Open(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static void Run(string exe, string args)
    {
        try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
