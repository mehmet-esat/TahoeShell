using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Dev;

/// <summary>
/// Geliştirme galerisi (<c>--gallery</c>): cam şekillerini taslakla yan yana karşılaştırmak için.
/// Çıkış: Ctrl+Alt+Shift+Q.
/// </summary>
internal sealed class GalleryWindow : SurfaceWindow
{
    private const float WidthDip = 680, HeightDip = 340, MarginDip = 40;

    private readonly List<(GlassSurface Glass, Vector2 OffsetDip)> _surfaces = [];
    private readonly List<(TextVisual Text, GlassSurface Owner, Vector2 OffsetDip, bool Secondary, bool Center)> _texts = [];

    public GalleryWindow(ShellHost host) : base(host, InitialBounds())
    {
        var pill = AddGlass(new GlassShape.Pill(), new(0, 0), new(320, 64));
        AddText(pill, "Per 12 Kas 00:33", 15, FontWeight.Semibold, default, center: true);

        var tile = AddGlass(new GlassShape.RoundedRect(Radii.Tile), new(340, 0), new(180, 64));
        AddText(tile, "Wi‑Fi", 13, FontWeight.Semibold, new(16, 13));
        AddText(tile, "EvAğı_5G", 12, FontWeight.Regular, new(16, 33), secondary: true);

        AddGlass(new GlassShape.Circle(), new(540, 0), new(64, 64));

        var panel = AddGlass(new GlassShape.RoundedRect(Radii.Panel), new(0, 90), new(400, 200));
        AddText(panel, "Denetim Merkezi", 17, FontWeight.Bold, new(20, 18));
        AddText(panel, "Şarkı adı · Sanatçı", 13, FontWeight.Semibold, new(20, 52));
        AddText(panel, "ığüşöç İĞÜŞÖÇ — Türkçe karakter denemesi", 12, FontWeight.Regular, new(20, 76), secondary: true);

        var small = AddGlass(new GlassShape.RoundedRect(Radii.Menu), new(420, 90), new(184, 120));
        AddText(small, "Dock'ta Tut", 13, FontWeight.Regular, new(14, 12));
        AddText(small, "Çıkış", 13, FontWeight.Regular, new(14, 40));

        host.ThemeChanged += RecolorTexts;
        Relayout();
        Show();
    }

    private static RECT InitialBounds()
    {
        int w = (int)(WidthDip + 2 * MarginDip), h = (int)(HeightDip + 2 * MarginDip);
        int x = (PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN) - w) / 2;
        return new RECT { left = x, top = 160, right = x + w, bottom = 160 + h };
    }

    private GlassSurface AddGlass(GlassShape shape, Vector2 offsetDip, Vector2 sizeDip)
    {
        var g = new GlassSurface(Host, shape) { SizeDip = sizeDip };
        Root.Children.InsertAtTop(g.Visual);
        _surfaces.Add((g, offsetDip));
        return g;
    }

    private void AddText(GlassSurface owner, string text, float size, FontWeight weight, Vector2 offsetDip,
        bool secondary = false, bool center = false)
    {
        var style = owner.Style;
        var t = new TextVisual(Host, text, size, weight, secondary ? style.TextSecondary : style.Text);
        owner.Content.Children.InsertAtTop(t.Visual);
        _texts.Add((t, owner, offsetDip, secondary, center));
    }

    private void RecolorTexts()
    {
        var style = Themes.For(Host.Theme);
        foreach (var (t, _, _, secondary, _) in _texts) t.Color = secondary ? style.TextSecondary : style.Text;
    }

    private void Relayout()
    {
        float s = Scale;
        SetBounds(new RECT
        {
            left = InitialBounds().left, top = InitialBounds().top,
            right = InitialBounds().left + (int)((WidthDip + 2 * MarginDip) * s),
            bottom = InitialBounds().top + (int)((HeightDip + 2 * MarginDip) * s),
        });
        foreach (var (g, off) in _surfaces)
        {
            g.Scale = s;
            g.Visual.Offset = new Vector3((off + new Vector2(MarginDip)) * s, 0);
        }
        foreach (var (t, owner, off, _, center) in _texts)
        {
            t.Scale = s;
            Vector2 pos = center ? (owner.SizeDip - t.SizeDip) / 2 : off;
            t.Visual.Offset = new Vector3(MathF.Round(pos.X * s), MathF.Round(pos.Y * s), 0);
        }
    }

    protected override void OnDpiChanged(float scale) => Relayout();

    public override void Dispose()
    {
        Host.ThemeChanged -= RecolorTexts;
        foreach (var (t, _, _, _, _) in _texts) t.Dispose();
        foreach (var (g, _) in _surfaces) g.Dispose();
        base.Dispose();
    }
}
