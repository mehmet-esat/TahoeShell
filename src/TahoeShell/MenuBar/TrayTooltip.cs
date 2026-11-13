using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Text;
using Windows.Win32.Foundation;

namespace TahoeShell.MenuBar;

/// <summary>
/// Küçük cam baloncuk. Tepsi ipucu: simgenin altında (12 DIP metin, 9 DIP köşe). Dock ad etiketi
/// (<c>above</c>): macOS Tahoe tanıtım videosundan ölçüldü (ikon 40'a oranla) — 20 DIP yükseklik, 11 DIP metin,
/// 8 DIP köşe ve altta 8×4 DIP kuyruk; çapa kuyruğun ucudur. Odak almaz; çubuğun/dock'un dışında durur.
/// </summary>
internal sealed class TrayTooltip : SurfaceWindow
{
    private const float PadX = 10, PadY = 5, Radius = 9, TextDip = 12, Margin = 14, MaxTextDip = 320;
    private const float LabelPadY = 3, LabelRadius = 8, LabelTextDip = 11, TailWidth = 8, TailHeight = 4;

    private readonly GlassSurface _glass;
    private readonly TextVisual _text;
    private readonly GlassSurface? _tail;

    /// <param name="anchorCenter">Simgenin alt ortası (ekran pikseli).</param>
    /// <param name="above">true: baloncuk çapanın üstünde (dock ad etiketi).</param>
    public TrayTooltip(ShellHost host, string text, System.Drawing.Point anchorCenter, RECT monitorBounds, bool above = false)
        : base(host, new RECT { left = anchorCenter.X, top = anchorCenter.Y, right = anchorCenter.X + 1, bottom = anchorCenter.Y + 1 })
    {
        float padY = above ? LabelPadY : PadY;
        _glass = new GlassSurface(host, new GlassShape.RoundedRect(above ? LabelRadius : Radius));
        Root.Children.InsertAtTop(_glass.Visual);
        _text = new TextVisual(host, text, above ? LabelTextDip : TextDip, FontWeight.Regular, Themes.For(host.Theme).Text)
            { Scale = Scale, MaxWidthDip = MaxTextDip };
        _glass.Content.Children.InsertAtTop(_text.Visual);

        float s = Scale;
        var glassDip = new Vector2(_text.SizeDip.X + 2 * PadX, _text.SizeDip.Y + 2 * padY);
        int m = (int)(Margin * s), gw = (int)MathF.Ceiling(glassDip.X * s), gh = (int)MathF.Ceiling(glassDip.Y * s);
        int gx = Math.Clamp(anchorCenter.X - gw / 2, monitorBounds.left + (int)(4 * s), monitorBounds.right - gw - (int)(4 * s));
        int gy = above ? anchorCenter.Y - gh - (int)MathF.Round(TailHeight * s) : anchorCenter.Y + (int)(5 * s);
        SetBounds(new RECT { left = gx - m, top = gy - m, right = gx + gw + m, bottom = gy + gh + m });
        _glass.SizeDip = glassDip;
        _glass.Scale = s;
        _glass.Visual.Offset = new Vector3(m, m, 0);
        _text.Visual.Offset = new Vector3(MathF.Round(PadX * s), MathF.Round(padY * s), 0);

        if (above)
        {
            // Kuyruk: 45° döndürülmüş küçük cam kare; yalnızca baloncuğun altında kalan yarısı görünür.
            float side = TailWidth / MathF.Sqrt(2);
            _tail = new GlassSurface(host, new GlassShape.RoundedRect(1.2f)) { SizeDip = new Vector2(side), Scale = s };
            _tail.Visual.CenterPoint = new Vector3(side * s / 2, side * s / 2, 0);
            _tail.Visual.RotationAngleInDegrees = 45;
            var clip = host.Compositor.CreateContainerVisual();
            float tailHpx = TailHeight * s, tailWpx = TailWidth * s;
            clip.Size = new Vector2(tailWpx + 2, tailHpx + 1);
            float cx = anchorCenter.X - (gx - m); // kuyruk ucu, pencere içinde
            clip.Offset = new Vector3(MathF.Round(cx - clip.Size.X / 2), m + gh, 0);
            clip.Clip = host.Compositor.CreateInsetClip();
            _tail.Visual.Offset = new Vector3(clip.Size.X / 2 - side * s / 2, -side * s / 2, 0);
            clip.Children.InsertAtTop(_tail.Visual);
            Root.Children.InsertAtBottom(clip);
        }
        Show();
    }

    public override void Dispose()
    {
        _text.Dispose();
        _glass.Dispose();
        _tail?.Dispose();
        base.Dispose();
    }
}
