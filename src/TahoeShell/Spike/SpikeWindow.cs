using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.UI.WindowsAndMessaging;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinSize = Windows.Foundation.Size;

namespace TahoeShell.Spike;

/// <summary>Task 2 spike: tek cam hap + DirectWrite metin. Ölçüm için; Task 7'de silinir.</summary>
internal static unsafe class SpikeWindow
{
    private const float WidthDip = 320, HeightDip = 64, MarginDip = 40;

    // Spike'ın denediği cam yolu: "host" (Composition host backdrop) veya "acrylic" (DWM accent).
    public static string Mode = "host";
    public static bool Vivid;
    public static float Saturation = 1.9f, Brightness = 1.08f;

    private static Compositor? _compositor;
    private static DesktopWindowTarget? _target;
    private static CompositionGraphicsDevice? _graphics;

    public static int Run()
    {
        ComInterop.CreateDispatcherQueueForCurrentThread();
        _compositor = new Compositor();

        HWND hwnd = CreateWindow();
        float scale = PInvoke.GetDpiForWindow(hwnd) / 96f;

        int w = (int)MathF.Round((WidthDip + 2 * MarginDip) * scale);
        int h = (int)MathF.Round((HeightDip + 2 * MarginDip) * scale);
        int x = (PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN) - w) / 2;
        int y = (int)(160 * scale);
        PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, x, y, w, h, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        if (Mode == "host")
        {
            int on = 1;
            PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_HOSTBACKDROPBRUSH, &on, sizeof(int));
        }

        _target = ComInterop.CreateDesktopWindowTarget(_compositor, hwnd, isTopmost: true);
        var root = _compositor.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;
        _target.Root = root;

        BuildGlass(root, scale);

        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

        while (PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0))
        {
            PInvoke.TranslateMessage(msg);
            PInvoke.DispatchMessage(msg);
        }
        return 0;
    }

    private static HWND CreateWindow()
    {
        fixed (char* cls = "TahoeShell.Spike")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null).Value,
                lpszClassName = cls,
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            PInvoke.RegisterClassEx(wc);

            var ex = WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
            if (Mode == "host") ex |= WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP;

            HWND hwnd = PInvoke.CreateWindowEx(ex, cls, null, WINDOW_STYLE.WS_POPUP,
                0, 0, 100, 100, HWND.Null, HMENU.Null, wc.hInstance, null);
            if (hwnd.IsNull) throw new InvalidOperationException("CreateWindowEx başarısız: " + Marshal.GetLastPInvokeError());
            if (Mode == "acrylic") AccentInterop.EnableAcrylic(hwnd);
            return hwnd;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l)
    {
        switch (msg)
        {
            case PInvoke.WM_RBUTTONUP:
                PInvoke.DestroyWindow(hwnd);
                return (LRESULT)0;
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return (LRESULT)0;
        }
        return PInvoke.DefWindowProc(hwnd, msg, w, l);
    }

    private static void BuildGlass(ContainerVisual root, float scale)
    {
        var c = _compositor!;
        var size = new Vector2(WidthDip, HeightDip) * scale;
        var offset = new Vector3(MarginDip * scale, MarginDip * scale, 0);
        float radius = size.Y / 2;

        CompositionRoundedRectangleGeometry Geometry()
        {
            var g = c.CreateRoundedRectangleGeometry();
            g.Size = size;
            g.CornerRadius = new Vector2(radius);
            return g;
        }
        SpriteVisual ClippedSprite(CompositionBrush brush)
        {
            var s = c.CreateSpriteVisual();
            s.Size = size;
            s.Offset = offset;
            s.Brush = brush;
            s.Clip = c.CreateGeometricClip(Geometry());
            return s;
        }
        CompositionLinearGradientBrush Linear(Color a, Color b, Vector2 start, Vector2 end)
        {
            var br = c.CreateLinearGradientBrush();
            br.StartPoint = start;
            br.EndPoint = end;
            br.ColorStops.Add(c.CreateColorGradientStop(0, a));
            br.ColorStops.Add(c.CreateColorGradientStop(1, b));
            return br;
        }

        // 1) Gölge: şekle uyan maske (VisualSurface ← dolu yuvarlak şekil)
        var maskShape = c.CreateShapeVisual();
        maskShape.Size = size;
        var maskSprite = c.CreateSpriteShape(Geometry());
        maskSprite.FillBrush = c.CreateColorBrush(Color.FromArgb(255, 0, 0, 0));
        maskShape.Shapes.Add(maskSprite);
        var maskSurface = c.CreateVisualSurface();
        maskSurface.SourceVisual = maskShape;
        maskSurface.SourceSize = size;
        var shadow = c.CreateDropShadow();
        shadow.Mask = c.CreateSurfaceBrush(maskSurface);
        shadow.BlurRadius = 24 * scale;
        shadow.Offset = new Vector3(0, 8 * scale, 0);
        shadow.Color = Color.FromArgb(70, 40, 40, 110); // mavi-mor ton
        var shadowSprite = c.CreateSpriteVisual();
        shadowSprite.Size = size;
        shadowSprite.Offset = offset;
        shadowSprite.Shadow = shadow;
        root.Children.InsertAtTop(shadowSprite);

        // 2) Arka plan bulanıklığı
        if (Mode == "host" && !Vivid)
            root.Children.InsertAtTop(ClippedSprite(c.CreateHostBackdropBrush()));
        else if (Mode == "host")
        {
            var factory = Glass.ColorMatrixEffect.CreateFactory(c, "Backdrop",
                Glass.ColorMatrixEffect.SaturationBrightness(Saturation, Brightness));
            var vivid = factory.CreateBrush();
            vivid.SetSourceParameter("Backdrop", c.CreateHostBackdropBrush());
            root.Children.InsertAtTop(ClippedSprite(vivid));
        }

        // 3) Tint: hafif beyaz → saydam diyagonal
        root.Children.InsertAtTop(ClippedSprite(Linear(
            Color.FromArgb(90, 255, 255, 255), Color.FromArgb(25, 255, 255, 255),
            new Vector2(0, 0), new Vector2(1, 1))));

        // 4) Üstte yumuşak radyal parlama
        var glow = c.CreateRadialGradientBrush();
        glow.EllipseCenter = new Vector2(0.5f, 0f);
        glow.EllipseRadius = new Vector2(0.6f, 0.9f);
        glow.ColorStops.Add(c.CreateColorGradientStop(0, Color.FromArgb(70, 255, 255, 255)));
        glow.ColorStops.Add(c.CreateColorGradientStop(1, Color.FromArgb(0, 255, 255, 255)));
        root.Children.InsertAtTop(ClippedSprite(glow));

        // 5) Kenar ışığı: 1 px, sol üst %75 → sağ alt %28
        var edgeVisual = c.CreateShapeVisual();
        edgeVisual.Size = size;
        edgeVisual.Offset = offset;
        var edgeGeom = c.CreateRoundedRectangleGeometry();
        edgeGeom.Offset = new Vector2(0.5f * scale);
        edgeGeom.Size = size - new Vector2(scale);
        edgeGeom.CornerRadius = new Vector2(radius - 0.5f * scale);
        var edge = c.CreateSpriteShape(edgeGeom);
        edge.StrokeThickness = scale;
        edge.StrokeBrush = Linear(Color.FromArgb(191, 255, 255, 255), Color.FromArgb(71, 255, 255, 255),
            new Vector2(0, 0), new Vector2(1, 1));
        edgeVisual.Shapes.Add(edge);
        root.Children.InsertAtTop(edgeVisual);

        // 6) Metin
        var text = DrawText("Per 12 Kas 00:33", 15 * scale, out Vector2 textSize);
        text.Offset = offset + new Vector3((size - textSize) / 2, 0);
        root.Children.InsertAtTop(text);
    }

    private static SpriteVisual DrawText(string s, float sizePx, out Vector2 textSize)
    {
        var c = _compositor!;

        // D3D11 → DXGI → D2D cihazı → Composition grafik cihazı
        ID3D11Device* d3d;
        PInvoke.D3D11CreateDevice(null, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE, HMODULE.Null,
            D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT, null, 0, PInvoke.D3D11_SDK_VERSION,
            &d3d, null, null).ThrowOnFailure();
        IDXGIDevice* dxgi;
        Guid iidDxgi = IDXGIDevice.IID_Guid;
        d3d->QueryInterface(&iidDxgi, (void**)&dxgi).ThrowOnFailure();
        ID2D1Device* d2d;
        PInvoke.D2D1CreateDevice(dxgi, (D2D1_CREATION_PROPERTIES*)null, &d2d).ThrowOnFailure();
        _graphics ??= ComInterop.CreateGraphicsDevice(c, (nint)d2d);

        // DirectWrite düzeni
        IDWriteFactory* dw;
        Guid iidDw = IDWriteFactory.IID_Guid;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iidDw, (void**)&dw).ThrowOnFailure();
        IDWriteTextFormat* fmt;
        fixed (char* family = "Segoe UI Variable Text")
        fixed (char* locale = "tr-TR")
            dw->CreateTextFormat(family, null, DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_SEMI_BOLD,
                DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                sizePx, locale, &fmt);
        IDWriteTextLayout* layout;
        fixed (char* str = s)
            dw->CreateTextLayout(str, (uint)s.Length, fmt, 4096, 4096, &layout);
        DWRITE_TEXT_METRICS m;
        layout->GetMetrics(&m);
        int pw = (int)MathF.Ceiling(m.widthIncludingTrailingWhitespace) + 2;
        int ph = (int)MathF.Ceiling(m.height) + 2;
        textSize = new Vector2(pw, ph);

        var surface = _graphics.CreateDrawingSurface(new WinSize(pw, ph),
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
            Windows.Graphics.DirectX.DirectXAlphaMode.Premultiplied);

        Guid iidCtx = ID2D1DeviceContext.IID_Guid;
        var ctx = (ID2D1DeviceContext*)ComInterop.BeginDraw(surface, iidCtx, out int ox, out int oy);
        try
        {
            var clear = new D2D1_COLOR_F();
            ctx->Clear(&clear);
            ctx->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
            var color = new D2D1_COLOR_F { r = 0.11f, g = 0.11f, b = 0.12f, a = 1 };
            ID2D1SolidColorBrush* brush;
            ctx->CreateSolidColorBrush(&color, null, &brush);
            ctx->DrawTextLayout(new D2D_POINT_2F { x = ox + 1, y = oy + 1 }, layout, (ID2D1Brush*)brush,
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NONE);
            brush->Release();
        }
        finally
        {
            ComInterop.EndDraw(surface);
            ctx->Release();
        }
        layout->Release();
        fmt->Release();
        dw->Release();
        dxgi->Release();
        d3d->Release();

        var sprite = c.CreateSpriteVisual();
        sprite.Size = textSize;
        sprite.Brush = c.CreateSurfaceBrush(surface);
        return sprite;
    }
}

/// <summary>Yedek cam yolu (spec 7.2 / 2): belgelenmemiş DWM accent acrylic.</summary>
internal static unsafe class AccentInterop
{
    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public int AccentState, AccentFlags, GradientColor, AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttribData { public int Attribute; public void* Data; public int SizeOfData; }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(nint hwnd, WindowCompositionAttribData* data);

    public static void EnableAcrylic(HWND hwnd)
    {
        // ACCENT_ENABLE_ACRYLICBLURBEHIND = 4, renk ABGR: hafif beyaz
        var accent = new AccentPolicy { AccentState = 4, AccentFlags = 2, GradientColor = 0x30FFFFFF };
        var data = new WindowCompositionAttribData { Attribute = 19, Data = &accent, SizeOfData = sizeof(AccentPolicy) };
        SetWindowCompositionAttribute(hwnd, &data);
    }
}
