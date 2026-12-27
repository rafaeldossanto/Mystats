using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Mystats.App.Formatting;

/// <summary>The colors of a card in the wallet: the metal goes from the light one to the dark one.</summary>
/// <param name="Light">Where the light hits.</param>
/// <param name="Dark">The rest of the card.</param>
/// <param name="Ink">What is written on it.</param>
public sealed record BankLook(Color Light, Color Dark, Color Ink)
{
    /// <summary>The width of a card.</summary>
    public const double CardWidth = 300;

    /// <summary>The height of a card.</summary>
    public const double CardHeight = 184;

    private static readonly (Regex Name, BankLook Look)[] Known =
    [
        (Name("bradesco"), Of(0xD02345, 0x7A0A21)),
        (Name("nubank|nu pag"), Of(0x9333C4, 0x4B0E70)),
        (Name("rico"), Of(0x3B3B40, 0x111113)),
        (Name("xp"), Of(0x4A4A4E, 0x0C0C0D)),
        (Name("ita[uú]"), Of(0xFF8A1F, 0xC24E00)),
        (Name("santander"), Of(0xEE3030, 0x9D0505)),
        (Name("inter"), Of(0xFF8F2E, 0xD95400)),
        (Name("caixa"), Of(0x2B7FD0, 0x0B3F7D)),
        (Name("brasil"), Of(0xFFE14A, 0xE0B400, 0x1C2A6B)),
        (Name("picpay"), Of(0x25C271, 0x0A7A40)),
        (Name("mercado"), Of(0x4FB7F0, 0x1276C4)),
    ];

    /// <summary>The look of a bank the app has no colors for: plain silver.</summary>
    public static BankLook Plain { get; } = Of(0xDFE3EA, 0xA9B1BF, 0x1A1D23);

    /// <summary>The face of the card: the two colors across it, as the light falls.</summary>
    public Brush Face { get; } = Across(Light, Dark, CardWidth, CardHeight, 0.72);

    /// <summary>The same two colors on the small mark of a list.</summary>
    public Brush Swatch { get; } = Across(Light, Dark, 36, 24, 1);

    /// <summary>The ink as a brush.</summary>
    public Brush InkBrush { get; } = Frozen(new SolidColorBrush(Ink));

    /// <summary>The look of a bank, by its name.</summary>
    public static BankLook For(string bank)
    {
        foreach ((Regex name, BankLook look) in Known)
        {
            if (name.IsMatch(bank))
            {
                return look;
            }
        }

        return Plain;
    }

    /// <summary>A gradient that goes down and to the right at 115 degrees, corner to corner.</summary>
    private static Brush Across(Color from, Color to, double width, double height, double end)
    {
        const double Angle = 115 * Math.PI / 180;
        var way = new Vector(Math.Sin(Angle), -Math.Cos(Angle));
        double half = ((width * Math.Abs(way.X)) + (height * Math.Abs(way.Y))) / 2;
        var middle = new Point(width / 2, height / 2);
        return Frozen(new LinearGradientBrush(
            [new GradientStop(from, 0), new GradientStop(to, end)], middle - (way * half), middle + (way * half))
        {
            MappingMode = BrushMappingMode.Absolute,
        });
    }

    private static Regex Name(string pattern) => new($@"\b(?:{pattern})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static BankLook Of(int light, int dark, int ink = 0xFFFFFF) => new(Rgb(light), Rgb(dark), Rgb(ink));

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
