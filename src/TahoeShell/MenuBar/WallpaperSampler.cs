using System.Runtime.InteropServices;
using TahoeShell.Core.MenuBar;
using TahoeShell.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace TahoeShell.MenuBar;

/// <summary>
/// Bir monitörün duvar kağıdının, menü çubuğunun altında kalan üst şeridinin ortalama parlaklığını ölçer
/// (spec 7.3: yazı rengi duvar kağıdına göre). Okunamazsa null döner.
/// </summary>
internal static unsafe class WallpaperSampler
{
    private static readonly Guid CLSID_DesktopWallpaper = new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");

    /// <summary>Hiçbir durumda istisna fırlatmaz; okunamazsa null ve hata <paramref name="error"/>'da.</summary>
    public static double? SampleTopStrip(MonitorInfo monitor, int stripHeightPx, out Exception? error)
    {
        error = null;
        IDesktopWallpaper* wp = null;
        try
        {
            // Sabit CLSID: AOT'de Type.GUID özniteliği kırpılırsa sessizce hep beyaz yazı kalırdı.
            Guid clsid = CLSID_DesktopWallpaper;
            Guid iid = IDesktopWallpaper.IID_Guid;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_LOCAL_SERVER | CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&wp)
                .ThrowOnFailure();

            string? monitorId = FindMonitorId(wp, monitor.Bounds);
            string? path = null;
            if (monitorId != null)
            {
                PWSTR file;
                fixed (char* id = monitorId) wp->GetWallpaper(id, &file);
                path = file.ToString();
                PInvoke.CoTaskMemFree(file);
            }

            DESKTOP_WALLPAPER_POSITION pos;
            wp->GetPosition(&pos);

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return BackgroundLuminance(wp);

            double? lum = SampleFile(path, monitor.Bounds, stripHeightPx, (WallpaperFit)(int)pos);
            return lum ?? BackgroundLuminance(wp);
        }
        catch (Exception e)
        {
            error = e;
            return null;
        }
        finally
        {
            if (wp != null) wp->Release();
        }
    }

    private static string? FindMonitorId(IDesktopWallpaper* wp, Rect bounds)
    {
        uint count;
        wp->GetMonitorDevicePathCount(&count);
        for (uint i = 0; i < count; i++)
        {
            PWSTR id;
            wp->GetMonitorDevicePathAt(i, &id);
            try
            {
                RECT r;
                wp->GetMonitorRECT(id, &r);
                if (r.left == bounds.Left && r.top == bounds.Top && r.right == bounds.Right && r.bottom == bounds.Bottom)
                    return id.ToString();
            }
            catch (COMException) { } // bağlı olmayan monitör
            finally { PInvoke.CoTaskMemFree(id); }
        }
        return null;
    }

    private static double BackgroundLuminance(IDesktopWallpaper* wp)
    {
        COLORREF c;
        wp->GetBackgroundColor(&c);
        uint v = c.Value; // 0x00BBGGRR
        ReadOnlySpan<byte> bgra = [(byte)(v >> 16), (byte)(v >> 8), (byte)v, 255];
        return TextToneRule.RelativeLuminance(bgra);
    }

    /// <summary>Tüm monitörleri kapsayan dikdörtgen (sanal ekran).</summary>
    private static Rect VirtualScreen()
    {
        int x = PInvoke.GetSystemMetrics(Windows.Win32.UI.WindowsAndMessaging.SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN), y = PInvoke.GetSystemMetrics(Windows.Win32.UI.WindowsAndMessaging.SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        return new Rect(x, y, x + PInvoke.GetSystemMetrics(Windows.Win32.UI.WindowsAndMessaging.SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN), y + PInvoke.GetSystemMetrics(Windows.Win32.UI.WindowsAndMessaging.SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
    }

    private static double? SampleFile(string path, Rect monitor, int stripPx, WallpaperFit fit)
    {
        IWICImagingFactory* factory = null;
        IWICBitmapDecoder* decoder = null;
        IWICBitmapFrameDecode* frame = null;
        IWICFormatConverter* converter = null;
        try
        {
            Guid clsid = PInvoke.CLSID_WICImagingFactory;
            Guid iid = IWICImagingFactory.IID_Guid;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&factory).ThrowOnFailure();

            fixed (char* p = path)
                decoder = factory->CreateDecoderFromFilename(p, null, GENERIC_ACCESS_RIGHTS.GENERIC_READ,
                    WICDecodeOptions.WICDecodeMetadataCacheOnDemand);
            decoder->GetFrame(0, &frame);
            uint w, h;
            frame->GetSize(&w, &h);

            var src = fit == WallpaperFit.Span
                ? WallpaperGeometry.SpanStripSource((int)w, (int)h, VirtualScreen(), monitor, stripPx)
                : WallpaperGeometry.TopStripSource((int)w, (int)h, monitor.Width, monitor.Height, stripPx, fit);
            if (src is not { } s) return null;

            factory->CreateFormatConverter(&converter);
            Guid bgra = PInvoke.GUID_WICPixelFormat32bppBGRA;
            converter->Initialize((IWICBitmapSource*)frame, &bgra, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0,
                WICBitmapPaletteType.WICBitmapPaletteTypeCustom);

            var rect = new WICRect
            {
                X = (int)s.X, Y = (int)s.Y,
                Width = Math.Max(1, (int)s.Width), Height = Math.Max(1, (int)Math.Ceiling(s.Height)),
            };
            rect.Height = Math.Min(rect.Height, (int)h - rect.Y);
            rect.Width = Math.Min(rect.Width, (int)w - rect.X);
            uint stride = (uint)rect.Width * 4;
            var buffer = new byte[stride * rect.Height];
            fixed (byte* b = buffer)
                converter->CopyPixels(&rect, stride, (uint)buffer.Length, b);
            return TextToneRule.RelativeLuminance(buffer);
        }
        finally
        {
            if (converter != null) converter->Release();
            if (frame != null) frame->Release();
            if (decoder != null) decoder->Release();
            if (factory != null) factory->Release();
        }
    }
}
