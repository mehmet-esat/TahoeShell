using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.Interop;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using WinSize = Windows.Foundation.Size;

namespace TahoeShell.MenuBar;

/// <summary>
/// SVG simge (taslak yolları, tek renk) ya da PNG/ICO görsel çizen Composition görseli.
/// D2D'nin yerleşik SVG çizicisi kullanılır (Win2D gerekmez).
/// </summary>
internal sealed unsafe class IconVisual : IDisposable
{
    private readonly ShellHost _host;
    private Glyphs.Glyph? _glyph;
    private readonly string? _imagePath;
    private readonly ReadOnlyMemory<byte> _imageBytes;
    private nint _hIcon;
    private Vector2 _sizeDip;
    private readonly CompositionSurfaceBrush _brush;
    private CompositionDrawingSurface? _surface;
    private Rgba _color;
    private float _scale = 1;

    public SpriteVisual Visual { get; }
    public Vector2 SizeDip => _sizeDip;

    public IconVisual(ShellHost host, Glyphs.Glyph glyph, Rgba color)
        : this(host, glyph, null, default, new Vector2(glyph.WidthDip, glyph.HeightDip), color) { }

    /// <summary>Simgeyi verilen boyutta çizer (paneller; menü çubuğu simgenin kendi boyutunu kullanır).</summary>
    public IconVisual(ShellHost host, Glyphs.Glyph glyph, Rgba color, Vector2 sizeDip)
        : this(host, glyph, null, default, sizeDip, color) { }

    /// <summary>Görsel dosyası (PNG/ICO/JPEG) ya da renkleri kendi içinde olan SVG.</summary>
    public IconVisual(ShellHost host, string imagePath, Vector2 sizeDip)
        : this(host, SvgFile(imagePath, sizeDip), SvgFile(imagePath, sizeDip) is null ? imagePath : null, default, sizeDip,
            new Rgba(255, 255, 255, 255)) { }

    private static Glyphs.Glyph? SvgFile(string path, Vector2 sizeDip)
    {
        if (!path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return null;
        try { return new Glyphs.Glyph(File.ReadAllText(path), sizeDip.X, sizeDip.Y); }
        catch (IOException) { return null; }
    }

    /// <summary>Bellekteki kodlanmış görsel (PNG/JPEG; şu an çalan kapağı).</summary>
    public IconVisual(ShellHost host, ReadOnlyMemory<byte> encodedImage, Vector2 sizeDip)
        : this(host, null, null, encodedImage, sizeDip, default) { }

    /// <summary>
    /// Win32 simgesi (tepsi). Tutamacın sahibi çağırandır; görsel yaşadığı sürece geçerli kalmalı (yeniden çizimde okunur).
    /// </summary>
    public IconVisual(ShellHost host, nint hIcon, Vector2 sizeDip)
        : this(host, null, null, default, sizeDip, default, hIcon) { }

    /// <summary>Tepsi simgesinin tutamacını değiştirir (eski tutamaç bundan sonra bırakılabilir).</summary>
    public nint HIcon { get => _hIcon; set { if (_hIcon != value) { _hIcon = value; Redraw(); } } }

    private IconVisual(ShellHost host, Glyphs.Glyph? glyph, string? imagePath, ReadOnlyMemory<byte> imageBytes, Vector2 sizeDip, Rgba color, nint hIcon = 0)
    {
        _hIcon = hIcon;
        _host = host;
        _glyph = glyph;
        _imagePath = imagePath;
        _imageBytes = imageBytes;
        _sizeDip = sizeDip;
        _color = color;
        _brush = host.Compositor.CreateSurfaceBrush();
        _brush.Stretch = CompositionStretch.None;
        _brush.HorizontalAlignmentRatio = 0;
        _brush.VerticalAlignmentRatio = 0;
        Visual = host.Compositor.CreateSpriteVisual();
        Visual.Brush = _brush;
        host.Drawing.Graphics.RenderingDeviceReplaced += OnDeviceReplaced;
        Redraw();
    }

    public Rgba Color { get => _color; set { if (_color != value) { _color = value; Redraw(); } } }
    public float Scale
    {
        get => _scale;
        set
        {
            if (_scale == value) return;
            _scale = value;
            Redraw();
            if (Visual.Shadow is DropShadow ds) ds.BlurRadius = 6 * _scale; // DPI değişince gölge de ölçeklensin
        }
    }

    /// <summary>Çizilen simge (ör. ağ simgesi bağlantıya göre değişir). Yalnızca simgeyle kurulmuş görsellerde.</summary>
    public Glyphs.Glyph? Glyph
    {
        get => _glyph;
        set { if (_glyph != value && _glyph != null && value != null) { _glyph = value; Redraw(); } }
    }

    public Vector2 Size
    {
        get => _sizeDip;
        set { if (_sizeDip != value) { _sizeDip = value; Redraw(); } }
    }

    /// <summary>Menü çubuğundaki metinlerle aynı hafif gölge.</summary>
    public void EnableShadow()
    {
        var s = _host.Compositor.CreateDropShadow();
        s.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
        s.BlurRadius = 6 * _scale;
        s.Color = Windows.UI.Color.FromArgb(46, 0, 0, 0);
        Visual.Shadow = s;
    }

    private void OnDeviceReplaced(CompositionGraphicsDevice sender, RenderingDeviceReplacedEventArgs args) => Redraw();

    /// <summary>Görsel (logo PNG/ICO) okunamadı; çağıran varsayılan simgeye düşmeli.</summary>
    public bool ImageFailed { get; private set; }

    private void Redraw()
    {
        // Normal çalışmada geçici bir çizim hatası kabuğu kapatmamalı: cihaz kaybı yeniden kurulur,
        // diğer hatalar günlüğe yazılır ve simge bir sonraki yeniden çizime kadar boş kalır.
        try { RedrawCore(); }
        catch (Exception e) when (e is COMException c && DrawingDevice.IsDeviceLost(c.HResult)) { _host.Drawing.HandleDeviceLost(); }
        catch (Exception e) { _host.LogError(e); }
    }

    private void RedrawCore()
    {
        int pw = Math.Max(1, (int)MathF.Round(_sizeDip.X * _scale));
        int ph = Math.Max(1, (int)MathF.Round(_sizeDip.Y * _scale));
        Visual.Size = new Vector2(pw, ph);
        if (_surface is null)
        {
            _surface = _host.Drawing.Graphics.CreateDrawingSurface(new WinSize(pw, ph),
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
                Windows.Graphics.DirectX.DirectXAlphaMode.Premultiplied);
            _brush.Surface = _surface;
        }
        else
        {
            _surface.Resize(new Windows.Graphics.SizeInt32 { Width = pw, Height = ph });
        }

        // Çizim yüzeyi yalnızca ID2D1DeviceContext verir; SVG için ID2D1DeviceContext5'e QI yapılır.
        var baseCtx = (ID2D1DeviceContext*)ComInterop.BeginDraw(_surface, ID2D1DeviceContext.IID_Guid, out int ox, out int oy);
        ID2D1DeviceContext5* ctx = null;
        try
        {
            Guid iid5 = ID2D1DeviceContext5.IID_Guid;
            baseCtx->QueryInterface(&iid5, (void**)&ctx).ThrowOnFailure();
            var clear = new D2D1_COLOR_F();
            ctx->Clear(&clear);
            var t = new D2D_MATRIX_3X2_F { Anonymous = new() { Anonymous1 = new() { m11 = 1, m22 = 1, dx = ox, dy = oy } } };
            ctx->SetTransform(&t);
            if (_glyph != null) DrawSvg(ctx, pw, ph);
            else if (_imagePath != null || !_imageBytes.IsEmpty || _hIcon != 0) DrawImage(ctx, pw, ph);
        }
        finally
        {
            try { ComInterop.EndDraw(_surface); }
            finally
            {
                if (ctx != null) ctx->Release();
                baseCtx->Release();
            }
        }
    }

    private void DrawSvg(ID2D1DeviceContext5* ctx, int pw, int ph)
    {
        string hex = $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}";
        string svg = _glyph!.Svg.Replace("{c}", hex);
        if (_color.A < 255)
            svg = svg.Replace("<svg ", $"<svg opacity=\"{(_color.A / 255f).ToString(System.Globalization.CultureInfo.InvariantCulture)}\" ");
        byte[] bytes = Encoding.UTF8.GetBytes(svg);
        IStream* stream = PInvoke.SHCreateMemStream(bytes);
        if (stream == null) return;
        try
        {
            ID2D1SvgDocument* doc;
            ctx->CreateSvgDocument(stream, new D2D_SIZE_F { width = pw, height = ph }, &doc);
            try { ctx->DrawSvgDocument(doc); }
            finally { doc->Release(); }
        }
        finally { stream->Release(); }
    }

    private void DrawImage(ID2D1DeviceContext5* ctx, int pw, int ph)
    {
        IWICImagingFactory* factory = null;
        IWICBitmapDecoder* decoder = null;
        IWICBitmapFrameDecode* frame = null;
        IWICFormatConverter* converter = null;
        ID2D1Bitmap* bitmap = null;
        IWICBitmap* iconBitmap = null;
        IWICBitmapScaler* scaler = null;
        try
        {
            Guid clsid = PInvoke.CLSID_WICImagingFactory;
            Guid iid = IWICImagingFactory.IID_Guid;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&factory).ThrowOnFailure();
            IWICBitmapSource* source;
            if (_hIcon != 0)
            {
                factory->CreateBitmapFromHICON((Windows.Win32.UI.WindowsAndMessaging.HICON)_hIcon, &iconBitmap);
                source = (IWICBitmapSource*)iconBitmap;
            }
            else if (_imagePath != null)
            {
                fixed (char* p = _imagePath)
                    decoder = factory->CreateDecoderFromFilename(p, null, GENERIC_ACCESS_RIGHTS.GENERIC_READ,
                        WICDecodeOptions.WICDecodeMetadataCacheOnDemand);
            }
            else
            {
                IStream* stream = PInvoke.SHCreateMemStream(_imageBytes.Span);
                if (stream == null) throw new OutOfMemoryException();
                try { decoder = factory->CreateDecoderFromStream(stream, null, WICDecodeOptions.WICDecodeMetadataCacheOnLoad); }
                finally { stream->Release(); }
            }
            if (decoder != null)
            {
                decoder->GetFrame(0, &frame);
                source = (IWICBitmapSource*)frame;
            }
            else source = (IWICBitmapSource*)iconBitmap;
            // Kaynak (256 px ikon) hedef boyuta yüksek kaliteli kübik küçültülür; D2D'nin doğrusal çizimi
            // büyük oranlarda pikselleştiriyordu. Kapak (kırpılan) hariç.
            if (_imageBytes.IsEmpty)
            {
                factory->CreateBitmapScaler(&scaler);
                scaler->Initialize(source, (uint)pw, (uint)ph, WICBitmapInterpolationMode.WICBitmapInterpolationModeHighQualityCubic);
                source = (IWICBitmapSource*)scaler;
            }
            factory->CreateFormatConverter(&converter);
            Guid pbgra = PInvoke.GUID_WICPixelFormat32bppPBGRA;
            converter->Initialize(source, &pbgra, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0,
                WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
            ctx->CreateBitmapFromWicBitmap((IWICBitmapSource*)converter, (D2D1_BITMAP_PROPERTIES*)null, &bitmap);
            var dest = new D2D_RECT_F { left = 0, top = 0, right = pw, bottom = ph };
            // Bellekteki görsel (kapak) kutuyu doldurur, taşan kenarlar kırpılır; kapaklar çoğu zaman 16:9 küçük resim.
            D2D_RECT_F src = default;
            bool crop = false;
            if (!_imageBytes.IsEmpty)
            {
                var bs = bitmap->GetSize();
                float s = MathF.Max(pw / bs.width, ph / bs.height);
                float sw = pw / s, sh = ph / s;
                src = new D2D_RECT_F { left = (bs.width - sw) / 2, top = (bs.height - sh) / 2, right = (bs.width + sw) / 2, bottom = (bs.height + sh) / 2 };
                crop = bs.width > 0 && bs.height > 0;
            }
            ctx->DrawBitmap(bitmap, &dest, 1, D2D1_BITMAP_INTERPOLATION_MODE.D2D1_BITMAP_INTERPOLATION_MODE_LINEAR, crop ? &src : null);
        }
        catch (Exception e) when (!(e is COMException c && DrawingDevice.IsDeviceLost(c.HResult)))
        {
            // Görsel okunamadı: boş kalır; çağıran (MenuBarWindow) varsayılan simgeye düşer.
            ImageFailed = true;
        }
        finally
        {
            if (bitmap != null) bitmap->Release();
            if (iconBitmap != null) iconBitmap->Release();
            if (scaler != null) scaler->Release();
            if (converter != null) converter->Release();
            if (frame != null) frame->Release();
            if (decoder != null) decoder->Release();
            if (factory != null) factory->Release();
        }
    }

    public void Dispose()
    {
        _host.Drawing.Graphics.RenderingDeviceReplaced -= OnDeviceReplaced;
        _surface?.Dispose();
        Visual.Dispose();
    }
}
