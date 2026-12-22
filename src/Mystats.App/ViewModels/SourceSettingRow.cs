using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.ViewModels;

/// <summary>One choice of how often a source is read; no <see cref="Value"/> is the source's own default.</summary>
public sealed record IntervalChoice(TimeSpan? Value, string Text);

/// <summary>One choice of the nightly sleep goal.</summary>
public sealed record SleepGoalChoice(int Minutes, string Text);

/// <summary>One source's switch and interval in the Settings page. Both apply at once.</summary>
public sealed partial class SourceSettingRow : ObservableObject
{
    private static readonly TimeSpan[] Offered =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(6), TimeSpan.FromHours(12), TimeSpan.FromHours(24),
    ];

    private readonly Action<SourceSettingRow> _changed;
    private readonly TimeSpan _default;
    private bool _loading;

    /// <summary>Creates the row; <paramref name="changed"/> runs after the user changes it.</summary>
    public SourceSettingRow(string id, string label, string help, Action<SourceSettingRow> changed)
    {
        Id = id;
        Label = label;
        Help = help;
        _changed = changed;
        _default = SourceDefaults.Interval(id);
        _intervals = Choices(null);
        _interval = _intervals[0];
    }

    /// <summary>One of <see cref="SourceIds"/>.</summary>
    public string Id { get; }

    /// <summary>What the switch does.</summary>
    public string Label { get; }

    /// <summary>What the source brings.</summary>
    public string Help { get; }

    /// <summary>Whether the source runs.</summary>
    [ObservableProperty]
    private bool _enabled = true;

    /// <summary>The intervals to choose from: the default first, then the usual ones and the one in use.</summary>
    [ObservableProperty]
    private IReadOnlyList<IntervalChoice> _intervals;

    /// <summary>The interval in use.</summary>
    [ObservableProperty]
    private IntervalChoice? _interval;

    /// <summary>Shows what is saved, without counting it as a change of the user's.</summary>
    public void Show(SourceSettings settings)
    {
        _loading = true;
        try
        {
            Enabled = settings.Enabled;
            TimeSpan? saved = settings.Interval is { } value && value > TimeSpan.Zero && value != _default ? value : null;
            Intervals = Choices(saved);
            Interval = Intervals.First(choice => choice.Value == saved);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>A length of time in words: "5 minutos", "1 hora", "1 h 30 min".</summary>
    public static string Words(TimeSpan value)
    {
        if (value < TimeSpan.FromHours(1) || value.TotalMinutes % 1 != 0)
        {
            string minutes = value.TotalMinutes.ToString("0.##", PtBr.Culture);
            return minutes == "1" ? "1 minuto" : $"{minutes} minutos";
        }

        int hours = (int)value.TotalHours;
        return value.Minutes > 0 ? $"{hours} h {value.Minutes} min" : hours == 1 ? "1 hora" : $"{hours} horas";
    }

    partial void OnEnabledChanged(bool value) => Changed();

    partial void OnIntervalChanged(IntervalChoice? value)
    {
        // The list empties the selection while its items change; that is not a choice.
        if (value is not null)
        {
            Changed();
        }
    }

    private void Changed()
    {
        if (!_loading)
        {
            _changed(this);
        }
    }

    // A source that by itself runs every hour or less often reads a service with a quota: no choice under 15 minutes.
    private IReadOnlyList<IntervalChoice> Choices(TimeSpan? saved)
    {
        TimeSpan least = _default >= TimeSpan.FromHours(1) ? TimeSpan.FromMinutes(15) : TimeSpan.Zero;
        IEnumerable<TimeSpan> values = Offered.Where(value => value >= least && value != _default);
        if (saved is { } custom)
        {
            values = values.Append(custom);
        }

        return
        [
            new IntervalChoice(null, $"{Words(_default)} (padrão)"),
            .. values.Distinct().Order().Select(value => new IntervalChoice(value, Words(value))),
        ];
    }
}
