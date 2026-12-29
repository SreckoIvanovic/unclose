using System.Globalization;

namespace Unclose.Core;

/// <summary>A color without transparency, with just enough arithmetic to tell whether text on it can be read.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex)
    {
        int all = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb((byte)(all >> 16), (byte)(all >> 8), (byte)all);
    }

    public static implicit operator Rgb(string hex) => Parse(hex);

    /// <summary>This color with a part of another one mixed in, 0 to 1.</summary>
    public Rgb Mix(Rgb other, double part) => new(Blend(R, other.R, part), Blend(G, other.G, part), Blend(B, other.B, part));

    /// <summary>1 for the same color, 21 for black and white. Text needs 4.5, large text and shapes need 3 (WCAG 2.1).</summary>
    public double Contrast(Rgb other)
    {
        double a = Luminance, b = other.Luminance;
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
    private static double Linear(byte c) => c / 255.0 is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    private static byte Blend(byte a, byte b, double part) => (byte)Math.Round(a + (b - a) * part);
}
