using TahoeShell.Core.Theming;
using Windows.UI;

namespace TahoeShell.Glass;

internal static class ColorConvert
{
    public static Color ToColor(this Rgba c) => Color.FromArgb(c.A, c.R, c.G, c.B);
}
