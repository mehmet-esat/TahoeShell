namespace TahoeShell.Core.Theming;

/// <summary>Düz (ön-çarpımsız) 8 bit RGBA renk.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A)
{
    /// <summary>Kanal başına doğrusal aradeğer; <paramref name="t"/> 0..1'e kırpılır.</summary>
    public static Rgba Lerp(Rgba a, Rgba b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new Rgba(L(a.R, b.R, t), L(a.G, b.G, t), L(a.B, b.B, t), L(a.A, b.A, t));
    }

    private static byte L(byte x, byte y, double t) =>
        (byte)Math.Round(x + (y - x) * t, MidpointRounding.AwayFromZero);
}
