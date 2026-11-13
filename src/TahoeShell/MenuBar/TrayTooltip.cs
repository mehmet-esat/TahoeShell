using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Text;
using Windows.Win32.Foundation;

namespace TahoeShell.MenuBar;

/// <summary>
/// Tepsi simgesinin ipucu: simgenin altında küçük cam baloncuk (12 DIP metin, 9 DIP köşe). Odak almaz, fareyi geçirmez
/// sayılmaz ama çubuğun altında durduğu için çubuktaki gezinmeyi engellemez.
/// </summary>
internal sealed class TrayTooltip : SurfaceWindow
{
    private const float PadX = 10, PadY = 5, Radius = 9, TextDip = 12, Margin = 14, MaxTextDip = 320;

    private readonly GlassSurface _glass;
    private readonly TextVisual _text;

    /// <param name="anchorCenter">Simgenin alt ortası (ekran pikseli).</param>
    /// <param name="above">true: baloncuk çapanın üstünde (dock ad etiketi).</param>
    public TrayTooltip(ShellHost host, string text, System.Drawing.Point anchorCenter, RECT monitorBounds, bool above = false)
        : base(host, new RECT { left = anchorCenter.X, top = anchorCenter.Y, right = anchorCenter.X + 1, bottom = anchorCenter.Y + 1 })
    {
        _glass = new GlassSurface(host, new GlassShape.RoundedRect(Radius));
        Root.Children.InsertAtTop(_glass.Visual);
        _text = new TextVisual(host, text, TextDip, FontWeight.Regular, Themes.For(host.Theme).Text) { Scale = Scale, MaxWidthDip = MaxTextDip };
        _glass.Content.Children.InsertAtTop(_text.Visual);

        float s = Scale;
        var glassDip = new Vector2(_text.SizeDip.X + 2 * PadX, _text.SizeDip.Y + 2 * PadY);
        int m = (int)(Margin * s), gw = (int)MathF.Ceiling(glassDip.X * s), gh = (int)MathF.Ceiling(glassDip.Y * s);
        int gx = Math.Clamp(anchorCenter.X - gw / 2, monitorBounds.left + (int)(4 * s), monitorBounds.right - gw - (int)(4 * s));
        int gy = above ? anchorCenter.Y - gh - (int)(5 * s) : anchorCenter.Y + (int)(5 * s);
        SetBounds(new RECT { left = gx - m, top = gy - m, right = gx + gw + m, bottom = gy + gh + m });
        _glass.SizeDip = glassDip;
        _glass.Scale = s;
        _glass.Visual.Offset = new Vector3(m, m, 0);
        _text.Visual.Offset = new Vector3(MathF.Round(PadX * s), MathF.Round(PadY * s), 0);
        Show();
    }

    public override void Dispose()
    {
        _text.Dispose();
        _glass.Dispose();
        base.Dispose();
    }
}
