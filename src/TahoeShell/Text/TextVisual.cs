using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.Interop;
using Windows.UI.Composition;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;
using WinSize = Windows.Foundation.Size;

namespace TahoeShell.Text;

internal enum FontWeight { Regular = 400, Semibold = 600, Bold = 700 }

/// <summary>
/// DirectWrite ile çizilmiş tek satır metin. Görsel boyutu fiziksel piksel; metin, renk veya ölçek
/// değişince yeniden çizilir. GPU cihazı değişince kendini yeniden çizer.
/// </summary>
internal sealed unsafe class TextVisual : IDisposable
{
    private readonly ShellHost _host;
    private readonly float _sizeDip;
    private readonly FontWeight _weight;
    private readonly CompositionSurfaceBrush _brush;
    private CompositionDrawingSurface? _surface;
    private string _text;
    private Rgba _color;
    private float _scale = 1;
    private bool _shadow;

    public SpriteVisual Visual { get; }

    /// <summary>Metnin DIP cinsinden boyutu (yerleşim için).</summary>
    public Vector2 SizeDip { get; private set; }

    /// <summary>true ise her çizimde <see cref="CaretXs"/> doldurulur (düzenlenebilir metin alanları için).</summary>
    public bool MeasureCarets { get; set; }

    /// <summary>İmleç konumu i'nin (0..Text.Length) metnin solundan uzaklığı, DIP.</summary>
    public float[] CaretXs { get; private set; } = [0];

    public TextVisual(ShellHost host, string text, float sizeDip, FontWeight weight, Rgba color)
    {
        _host = host;
        _text = text;
        _sizeDip = sizeDip;
        _weight = weight;
        _color = color;
        var c = host.Compositor;
        _brush = c.CreateSurfaceBrush();
        _brush.Stretch = CompositionStretch.None;
        _brush.HorizontalAlignmentRatio = 0;
        _brush.VerticalAlignmentRatio = 0;
        Visual = c.CreateSpriteVisual();
        Visual.Brush = _brush;
        host.Drawing.Graphics.RenderingDeviceReplaced += OnDeviceReplaced;
        Redraw();
    }

    public string Text { get => _text; set { if (_text != value) { _text = value; Redraw(); } } }
    public Rgba Color { get => _color; set { if (_color != value) { _color = value; Redraw(); } } }
    public float Scale { get => _scale; set { if (_scale != value) { _scale = value; Redraw(); } } }

    /// <summary>En fazla genişlik (DIP); aşan metin sonunda "…" ile kısaltılır. 0 = sınırsız.</summary>
    public float MaxWidthDip { get => _maxWidthDip; set { if (_maxWidthDip != value) { _maxWidthDip = value; Redraw(); } } }

    private float _maxWidthDip;

    /// <summary>
    /// true: <see cref="MaxWidthDip"/>'e sığmayan metin sözcük sınırından alt satıra geçer (denetim merkezi kutu
    /// başlıkları, macOS gibi); tek sözcük yine "…" ile kısaltılır.
    /// </summary>
    public bool Wrap { get => _wrap; set { if (_wrap != value) { _wrap = value; Redraw(); } } }

    private bool _wrap;

    /// <summary>Menü çubuğu için hafif, bulanık metin gölgesi (taslak: 0 0 6px rgba(0,0,0,.18)).</summary>
    public bool Shadow
    {
        get => _shadow;
        set
        {
            _shadow = value;
            if (!value) { Visual.Shadow = null; return; }
            var s = _host.Compositor.CreateDropShadow();
            s.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
            s.BlurRadius = 6 * _scale;
            s.Offset = Vector3.Zero;
            s.Color = Windows.UI.Color.FromArgb(46, 0, 0, 0);
            Visual.Shadow = s;
        }
    }

    private static string? _family;

    /// <summary>
    /// Yazı tipi: config'teki FontFamily (kuruluysa), yoksa kuruluysa Inter (macOS'taki SF Pro'ya en yakın açık
    /// yazı tipi), yoksa Windows'unki. Bir kez belirlenir; değiştirmek için kabuk yeniden başlatılır.
    /// </summary>
    private static string FontFamily(ShellHost host)
    {
        if (_family != null) return _family;
        string? Installed(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            IDWriteFontCollection* coll = null;
            try
            {
                host.Drawing.DWrite->GetSystemFontCollection(&coll, false);
                uint index;
                Windows.Win32.Foundation.BOOL exists;
                fixed (char* n = name) coll->FindFamilyName(n, &index, &exists);
                return exists ? name : null;
            }
            catch (Exception e) { host.LogError(e); return null; }
            finally { if (coll != null) coll->Release(); }
        }
        return _family = Installed(host.Config.FontFamily) ?? Installed("Inter Variable") ?? Installed("Inter Variable Text") ?? Installed("Inter") ?? "Segoe UI Variable Text";
    }

    private void OnDeviceReplaced(CompositionGraphicsDevice sender, RenderingDeviceReplacedEventArgs args) => Redraw();

    private void Redraw()
    {
        var dw = _host.Drawing.DWrite;
        IDWriteTextFormat* fmt = null;
        IDWriteTextLayout* layout = null;
        IDWriteInlineObject* ellipsis = null;
        try
        {
            fixed (char* family = FontFamily(_host))
            fixed (char* locale = "tr-TR")
                dw->CreateTextFormat(family, null, (DWRITE_FONT_WEIGHT)(int)_weight,
                    DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                    _sizeDip * _scale, locale, &fmt);
            float maxWidth = 16384;
            if (_maxWidthDip > 0)
            {
                maxWidth = _maxWidthDip * _scale;
                fmt->SetWordWrapping(_wrap ? DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_WHOLE_WORD : DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);
                dw->CreateEllipsisTrimmingSign(fmt, &ellipsis);
                var trimming = new DWRITE_TRIMMING { granularity = DWRITE_TRIMMING_GRANULARITY.DWRITE_TRIMMING_GRANULARITY_CHARACTER };
                fmt->SetTrimming(&trimming, ellipsis);
            }
            fixed (char* str = _text)
                dw->CreateTextLayout(str, (uint)_text.Length, fmt, maxWidth, 16384, &layout);

            DWRITE_TEXT_METRICS m;
            layout->GetMetrics(&m);
            // Tam piksele yuvarla (bulanık metin olmasın); kenar yumuşatması için 1 px pay.
            int pw = Math.Max(1, (int)MathF.Ceiling(MathF.Min(m.widthIncludingTrailingWhitespace, maxWidth)) + 2);
            int ph = Math.Max(1, (int)MathF.Ceiling(m.height) + 2);
            Visual.Size = new Vector2(pw, ph);
            SizeDip = new Vector2(pw, ph) / _scale;
            if (MeasureCarets)
            {
                // Her imleç konumunun (0..uzunluk) x'i, DIP; çizim 1 px içeriden başladığı için +1.
                var xs = new float[_text.Length + 1];
                for (int i = 0; i <= _text.Length; i++)
                {
                    float x, y;
                    DWRITE_HIT_TEST_METRICS hm;
                    layout->HitTestTextPosition((uint)i, false, &x, &y, &hm);
                    xs[i] = (x + 1) / _scale;
                }
                CaretXs = xs;
            }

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

            Draw(layout);
            if (_shadow) Shadow = true; // ölçeğe göre bulanıklığı güncelle
        }
        finally
        {
            if (layout != null) layout->Release();
            if (ellipsis != null) ellipsis->Release();
            if (fmt != null) fmt->Release();
        }
    }

    private void Draw(IDWriteTextLayout* layout)
    {
        try
        {
            var ctx = (ID2D1DeviceContext*)ComInterop.BeginDraw(_surface!, ID2D1DeviceContext.IID_Guid, out int ox, out int oy);
            try
            {
                var clear = new D2D1_COLOR_F();
                ctx->Clear(&clear);
                ctx->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
                var color = new D2D1_COLOR_F { r = _color.R / 255f, g = _color.G / 255f, b = _color.B / 255f, a = _color.A / 255f };
                ID2D1SolidColorBrush* brush;
                ctx->CreateSolidColorBrush(&color, null, &brush);
                try
                {
                    ctx->DrawTextLayout(new D2D_POINT_2F { x = ox + 1, y = oy + 1 }, layout, (ID2D1Brush*)brush,
                        D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
                }
                finally { brush->Release(); }
            }
            finally
            {
                try { ComInterop.EndDraw(_surface!); }
                finally { ctx->Release(); }
            }
        }
        catch (COMException e) when (DrawingDevice.IsDeviceLost(e.HResult))
        {
            // Cihaz tek seferde yeniden kurulur; RenderingDeviceReplaced gelince tüm metinler yeniden çizilir.
            _host.Drawing.HandleDeviceLost();
        }
    }

    public void Dispose()
    {
        _host.Drawing.Graphics.RenderingDeviceReplaced -= OnDeviceReplaced;
        _surface?.Dispose();
        Visual.Dispose();
    }
}
