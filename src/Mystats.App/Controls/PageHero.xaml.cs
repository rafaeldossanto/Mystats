using System.Windows;
using System.Windows.Controls;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>The opening of a page: its big number over the horizon and, on the ground under it, the figures that go with it.</summary>
public partial class PageHero : UserControl
{
    /// <summary>What the big number is.</summary>
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(PageHero), new PropertyMetadata(string.Empty));

    /// <summary>The big number.</summary>
    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(
        nameof(Number), typeof(string), typeof(PageHero), new PropertyMetadata(string.Empty));

    /// <summary>The line under the number, or empty.</summary>
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(
        nameof(Note), typeof(string), typeof(PageHero), new PropertyMetadata(string.Empty));

    /// <summary>How the line is coloured.</summary>
    public static readonly DependencyProperty NoteToneProperty = DependencyProperty.Register(
        nameof(NoteTone), typeof(Tone), typeof(PageHero), new PropertyMetadata(Tone.Neutral));

    /// <summary>The figures under the horizon.</summary>
    public static readonly DependencyProperty FiguresProperty = DependencyProperty.Register(
        nameof(Figures), typeof(IReadOnlyList<Kpi>), typeof(PageHero), new PropertyMetadata(null));

    /// <summary>Creates the opening.</summary>
    public PageHero() => InitializeComponent();

    /// <summary>What the big number is.</summary>
    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <summary>The big number.</summary>
    public string Number
    {
        get => (string)GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    /// <summary>The line under the number, or empty.</summary>
    public string Note
    {
        get => (string)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    /// <summary>How the line is coloured.</summary>
    public Tone NoteTone
    {
        get => (Tone)GetValue(NoteToneProperty);
        set => SetValue(NoteToneProperty, value);
    }

    /// <summary>The figures under the horizon.</summary>
    public IReadOnlyList<Kpi>? Figures
    {
        get => (IReadOnlyList<Kpi>?)GetValue(FiguresProperty);
        set => SetValue(FiguresProperty, value);
    }
}
