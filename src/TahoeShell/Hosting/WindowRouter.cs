using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Hosting;

/// <summary>Kendi pencere sınıflarımızın mesajlarını yöneten nesnelere iletir.</summary>
internal interface IWindowTarget
{
    nint WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l, out bool handled);
}

/// <summary>
/// Tek ortak pencere yordamı + HWND → hedef eşlemesi. Yordamdaki hata süreci düşürmesin diye
/// yakalanır, günlüğe yazılır ve temiz kapanış başlatılır (görev çubuğu geri gelsin).
/// </summary>
internal static unsafe class WindowRouter
{
    private static readonly Dictionary<nint, IWindowTarget> Targets = [];
    private static readonly HashSet<string> Registered = [];

    public static Action<Exception>? OnError;

    public static void Register(HWND hwnd, IWindowTarget target) => Targets[(nint)hwnd.Value] = target;

    public static void Unregister(HWND hwnd) => Targets.Remove((nint)hwnd.Value);

    /// <summary>Sınıfı bir kez kaydeder ve pencereyi oluşturur.</summary>
    public static HWND Create(string className, WINDOW_EX_STYLE ex, WINDOW_STYLE style, int x, int y, int w, int h)
    {
        var hinst = (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null).Value;
        fixed (char* cls = className)
        {
            if (Registered.Add(className))
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = hinst,
                    lpszClassName = cls,
                    hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
                };
                if (PInvoke.RegisterClassEx(wc) == 0)
                    throw new InvalidOperationException($"RegisterClassEx({className}) başarısız: {Marshal.GetLastPInvokeError()}");
            }
            HWND hwnd = PInvoke.CreateWindowEx(ex, cls, null, style, x, y, w, h, HWND.Null, HMENU.Null, hinst, null);
            if (hwnd.IsNull)
                throw new InvalidOperationException($"CreateWindowEx({className}) başarısız: {Marshal.GetLastPInvokeError()}");
            return hwnd;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l)
    {
        try
        {
            if (Targets.TryGetValue((nint)hwnd.Value, out var target))
            {
                nint r = target.WndProc(hwnd, msg, w, l, out bool handled);
                if (handled) return (LRESULT)r;
            }
        }
        catch (Exception e)
        {
            // UnmanagedCallersOnly sınırından istisna kaçarsa süreç anında ölür ve görev çubuğu
            // geri yüklenmez; bu yüzden hata işleyicinin kendisi de korunur.
            try { OnError?.Invoke(e); }
            catch (Exception) { PInvoke.PostQuitMessage(1); }
        }
        return PInvoke.DefWindowProc(hwnd, msg, w, l);
    }
}
