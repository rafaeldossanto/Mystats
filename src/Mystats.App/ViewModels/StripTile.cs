using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.ViewModels;

/// <summary>
/// An extra card of the overview that is not an area of its own (for example sleep, which belongs to Health).
/// It has the same members the card template binds to on an <see cref="AreaViewModel"/>, and opens <see cref="Page"/>.
/// </summary>
public sealed partial class StripTile : ObservableObject
{
    /// <summary>Creates the tile.</summary>
    public StripTile(string title, AppPage page, AreaStatus status)
    {
        Title = title;
        Page = page;
        _status = status;
    }

    /// <summary>The label.</summary>
    public string Title { get; }

    /// <summary>The page a click opens.</summary>
    public AppPage Page { get; }

    /// <summary>The state of the sources behind the figure (the dot).</summary>
    [ObservableProperty]
    private AreaStatus _status;

    /// <summary>The figure.</summary>
    [ObservableProperty]
    private string _cardHeadline = Formatting.PtBr.Missing;

    /// <summary>What the figure is.</summary>
    [ObservableProperty]
    private string _cardCaption = string.Empty;

    /// <summary>A short comparison, or empty.</summary>
    [ObservableProperty]
    private string _cardTrend = string.Empty;

    /// <summary>How <see cref="CardTrend"/> is colored.</summary>
    [ObservableProperty]
    private Tone _cardTrendTone;

    /// <summary>The lines the card shows while it is in the middle.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirstLine))]
    [NotifyPropertyChangedFor(nameof(SecondLine))]
    private IReadOnlyList<CardLine> _cardLines = [];

    /// <summary>The first of <see cref="CardLines"/>, or <c>null</c>.</summary>
    public CardLine? FirstLine => CardLines.ElementAtOrDefault(0);

    /// <summary>The second of <see cref="CardLines"/>, or <c>null</c>.</summary>
    public CardLine? SecondLine => CardLines.ElementAtOrDefault(1);

    /// <summary>The recent series for the sparkline; empty to draw nothing.</summary>
    [ObservableProperty]
    private IReadOnlyList<double> _cardSpark = [];
}
