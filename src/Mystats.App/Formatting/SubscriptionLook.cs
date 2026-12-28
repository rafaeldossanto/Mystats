using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using Mystats.Core.Overview;

namespace Mystats.App.Formatting;

/// <summary>
/// The icon of a subscription: a rounded tile with the service's symbol (<see cref="SubscriptionSymbols"/>) or, without one, its
/// first letter.
/// </summary>
/// <param name="Tile">The color of the tile.</param>
/// <param name="TileBrush">The tile as a brush, a little lighter at the top.</param>
/// <param name="Symbol">The symbol in its colors, or <c>null</c> to write <paramref name="Letter"/>.</param>
/// <param name="Share">How much of the tile the longer side of the symbol takes.</param>
/// <param name="Letter">The first letter of the name.</param>
public sealed record SubscriptionLook(Color Tile, Brush TileBrush, Drawing? Symbol, double Share, string Letter)
{
    // For a payee nobody knows: calm colors that hold white letters, picked by its name so that it always gets the same one.
    private static readonly int[] Others = [0x3D5AFE, 0x0F766E, 0xB45309, 0x7C3AED, 0xBE185D, 0x15803D, 0x0369A1, 0x475569];

    private static readonly ConcurrentDictionary<string, SubscriptionLook> Made = new(StringComparer.Ordinal);

    /// <summary>Whether the tile is as white as the paper and needs an outline.</summary>
    public bool IsLight => Tile.R > 0xF0 && Tile.G > 0xF0 && Tile.B > 0xF0;

    /// <summary>The ids of the services with a look of their own.</summary>
    internal static IReadOnlyCollection<string> KnownIds => SubscriptionSymbols.Ids;

    /// <summary>The look of a subscription.</summary>
    public static SubscriptionLook For(Subscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return For(subscription.Service, subscription.Name);
    }

    /// <summary>The look of a known service or, without one, of a name.</summary>
    internal static SubscriptionLook For(string? service, string name) => Made.GetOrAdd($"{service}|{name}", _ => Make(service, name));

    private static SubscriptionLook Make(string? service, string name)
    {
        string letter = name.FirstOrDefault(char.IsLetterOrDigit) is var first && first != default ? char.ToUpper(first, PtBr.Culture).ToString() : "•";
        if (service is not null && SubscriptionSymbols.Find(service) is { } known)
        {
            Color bottom = Rgb(known.Bottom);
            return new SubscriptionLook(bottom, Shaded(Rgb(known.Top), bottom, known.Diagonal), SubscriptionSymbols.Draw(known), known.Share, letter);
        }

        int pick = Payees.Key(name).Aggregate(17, (hash, c) => unchecked((hash * 31) + c)) & int.MaxValue;
        Color tile = Rgb(Others[pick % Others.Length]);
        return new SubscriptionLook(tile, Shaded(Lighter(tile), tile, false), null, 0, letter);
    }

    private static Color Rgb(int value) => SubscriptionSymbols.Argb(0xFF000000 | (uint)value);

    private static Color Lighter(Color color)
    {
        static byte Up(byte part) => (byte)(part + ((0xFF - part) * 0.16));
        return Color.FromRgb(Up(color.R), Up(color.G), Up(color.B));
    }

    private static LinearGradientBrush Shaded(Color top, Color bottom, bool diagonal)
    {
        var brush = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(diagonal ? 1 : 0, 1));
        brush.Freeze();
        return brush;
    }
}
