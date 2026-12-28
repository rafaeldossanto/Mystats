using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>
/// Draws a <see cref="ChartModel"/>: lines for levels (net worth, a heart rate) and for several series at once, columns from
/// zero for counts (visits, steps, tokens). The values are on the left, the labels under the plot, and the mouse shows the day
/// it is over with the exact values. The view models stay free of chart types.
/// </summary>
public sealed class ChartView : FrameworkElement
{
    private const double LabelSize = 12.5;
    private const double MaxColumn = 24;
    private const double ColumnGap = 2;
    private const double ColumnCorner = 4;
    private const double DotSize = 5;
    private const double GlowSize = 14;

    /// <summary>What to draw.</summary>
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(ChartModel), typeof(ChartView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ChartView)d)._hover = -1));

    /// <summary>Whether to draw columns instead of lines.</summary>
    public static readonly DependencyProperty IsColumnsProperty = DependencyProperty.Register(
        nameof(IsColumns), typeof(bool), typeof(ChartView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether to show a "values hidden" notice instead of the chart.</summary>
    public static readonly DependencyProperty IsMaskedProperty = DependencyProperty.Register(
        nameof(IsMasked), typeof(bool), typeof(ChartView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether a chart with several series shows its legend (off where the page names the series itself, such as a table).</summary>
    public static readonly DependencyProperty ShowsLegendProperty = DependencyProperty.Register(
        nameof(ShowsLegend), typeof(bool), typeof(ChartView), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    private int _hover = -1;
    private Rect _plot;

    /// <summary>190 px is the default height, not a local value: a height set by a template must win over it.</summary>
    static ChartView() => HeightProperty.OverrideMetadata(typeof(ChartView), new FrameworkPropertyMetadata(190.0));

    /// <summary>Whether to show a "values hidden" notice instead of the chart.</summary>
    public bool IsMasked
    {
        get => (bool)GetValue(IsMaskedProperty);
        set => SetValue(IsMaskedProperty, value);
    }

    /// <summary>What to draw.</summary>
    public ChartModel? Model
    {
        get => (ChartModel?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>Whether to draw columns instead of lines.</summary>
    public bool IsColumns
    {
        get => (bool)GetValue(IsColumnsProperty);
        set => SetValue(IsColumnsProperty, value);
    }

    /// <summary>Whether a chart with several series shows its legend.</summary>
    public bool ShowsLegend
    {
        get => (bool)GetValue(ShowsLegendProperty);
        set => SetValue(ShowsLegendProperty, value);
    }

    /// <summary>The label a horizontal position is over: the nearest point of a line, or the column's slot.</summary>
    internal static int IndexAt(double x, Rect plot, int count, bool columns)
    {
        if (count == 0 || plot.Width <= 0)
        {
            return -1;
        }

        double share = (x - plot.Left) / plot.Width;
        int index = columns ? (int)Math.Floor(share * count) : (int)Math.Round(share * (count - 1));
        return Math.Clamp(index, 0, count - 1);
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(Model is { } model && !IsMasked ? IndexAt(e.GetPosition(this).X, _plot, model.Labels.Count, IsColumns) : -1);
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(-1);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        // A transparent background, so the mouse is seen between the lines too.
        drawingContext.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(RenderSize));
        if (IsMasked)
        {
            FormattedText notice = Text("•••• valores ocultos ••••", 13, Theme("MutedBrush"));
            drawingContext.DrawText(notice, new Point((ActualWidth - notice.Width) / 2, (ActualHeight - notice.Height) / 2));
            return;
        }

        if (Model is not { Series.Count: > 0, Labels.Count: > 0 } model || ActualWidth < 80 || ActualHeight < 50)
        {
            return;
        }

        ChartScale scale = ChartScale.For(
            model.Series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value), IsColumns || model.ZeroBased, ActualHeight < 130 ? 2 : 3);
        List<FormattedText> ticks = scale.Ticks.Select(t => Text(model.Format(t), LabelSize, Theme("MutedBrush"))).ToList();
        bool legend = ShowsLegend && model.Series.Count > 1;
        double bottom = LabelSize + 12 + (legend ? 22 : 0);
        double axis = ticks.Max(t => t.Width) + 12;
        _plot = new Rect(axis, 8, Math.Max(10, ActualWidth - axis - 2), Math.Max(10, ActualHeight - bottom - 8));

        DrawAxis(drawingContext, scale, ticks);
        if (IsColumns)
        {
            DrawColumns(drawingContext, model, scale);
        }
        else
        {
            DrawLines(drawingContext, model, scale);
        }

        DrawLabels(drawingContext, model);
        if (legend)
        {
            DrawLegend(drawingContext, model);
        }

        if (_hover >= 0 && _hover < model.Labels.Count)
        {
            DrawHover(drawingContext, model, scale);
        }
    }

    private static Brush Theme(string key) => Brushes.Get(key);

    private static Color ColorOf(ChartSeries series) => (Color)ColorConverter.ConvertFromString(series.Color);

    private static SolidColorBrush Solid(Color color, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private void SetHover(int index)
    {
        if (index != _hover)
        {
            _hover = index;
            InvalidateVisual();
        }
    }

    private FormattedText Text(string text, double size, Brush brush, bool bold = false) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)Application.Current.Resources["TextFont"], FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
        size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private double X(int index, int count) => IsColumns
        ? _plot.Left + (_plot.Width * (index + 0.5) / count)
        : _plot.Left + 4 + ((_plot.Width - 8) * (count == 1 ? 1 : (double)index / (count - 1)));

    private double Y(double value, ChartScale scale) => _plot.Bottom - (_plot.Height * scale.Position(value));

    private void DrawAxis(DrawingContext context, ChartScale scale, List<FormattedText> ticks)
    {
        var line = new Pen(Theme("HairlineBrush"), 1);
        line.Freeze();
        for (int i = 0; i < ticks.Count; i++)
        {
            double y = Math.Round(Y(scale.Ticks[i], scale)) + 0.5;
            context.DrawLine(line, new Point(_plot.Left, y), new Point(_plot.Right, y));
            context.DrawText(ticks[i], new Point(_plot.Left - 12 - ticks[i].Width, y - (ticks[i].Height / 2)));
        }
    }

    /// <summary>The labels under the plot: as many as fit, always with the last one (today).</summary>
    private void DrawLabels(DrawingContext context, ChartModel model)
    {
        int count = model.Labels.Count;
        List<FormattedText> labels = model.Labels.Select(l => Text(l, LabelSize, Theme("MutedBrush"))).ToList();
        double slot = _plot.Width / count;
        int step = Math.Max(1, (int)Math.Ceiling((labels.Max(l => l.Width) + (count <= 7 ? 4 : 26)) / slot));
        for (int i = count - 1; i >= 0; i -= step)
        {
            FormattedText label = labels[i];
            double x = Math.Clamp(X(i, count) - (label.Width / 2), _plot.Left, Math.Max(_plot.Left, _plot.Right - label.Width));
            context.DrawText(label, new Point(x, _plot.Bottom + 9));
        }
    }

    private void DrawLegend(DrawingContext context, ChartModel model)
    {
        double x = _plot.Left;
        double y = ActualHeight - LabelSize - 4;
        foreach (ChartSeries series in model.Series)
        {
            FormattedText name = Text(series.Name, LabelSize, Theme("MutedBrush"));
            context.DrawRoundedRectangle(Solid(ColorOf(series)), null, new Rect(x, y + 4, 10, 10), 3, 3);
            context.DrawText(name, new Point(x + 17, y));
            x += name.Width + 35;
        }
    }

    private void DrawLines(DrawingContext context, ChartModel model, ChartScale scale)
    {
        foreach (ChartSeries series in model.Series)
        {
            Color color = ColorOf(series);
            var pen = new Pen(Solid(color), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            // The wash goes to zero, so a day under it hangs down from the zero line instead of standing on the bottom.
            double zero = Y(Math.Clamp(0, scale.Min, scale.Max), scale);
            SolidColorBrush wash = Solid(color, 0x1A);
            Point? last = null;
            foreach (List<Point> run in Runs(series.Values, model.Labels.Count, scale))
            {
                last = run[^1];
                if (run.Count > 1)
                {
                    // With several series the washes would mix.
                    if (model.Series.Count == 1)
                    {
                        context.DrawGeometry(wash, null, Path(run, zero));
                    }

                    context.DrawGeometry(null, pen, Path(run, null));
                }
            }

            if (last is { } end)
            {
                DrawDot(context, color, end);
            }
        }
    }

    /// <summary>A day of a line: a dot with the light it throws around it.</summary>
    private static void DrawDot(DrawingContext context, Color color, Point at)
    {
        var glow = new RadialGradientBrush(Color.FromArgb(0x99, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B));
        glow.Freeze();
        context.DrawEllipse(glow, null, at, GlowSize, GlowSize);
        context.DrawEllipse(Solid(color), null, at, DotSize, DotSize);
    }

    /// <summary>The points of a series, split where a day has no value.</summary>
    private List<List<Point>> Runs(IReadOnlyList<double?> values, int count, ChartScale scale)
    {
        List<List<Point>> runs = [];
        List<Point>? run = null;
        for (int i = 0; i < Math.Min(values.Count, count); i++)
        {
            if (values[i] is not { } value)
            {
                run = null;
                continue;
            }

            if (run is null)
            {
                runs.Add(run = []);
            }

            run.Add(new Point(X(i, count), Y(value, scale)));
        }

        return runs;
    }

    /// <summary>The line through the points, closed down to <paramref name="floor"/> for the wash.</summary>
    private static StreamGeometry Path(List<Point> points, double? floor)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(points[0], floor.HasValue, floor.HasValue);
            context.PolyLineTo(points.GetRange(1, points.Count - 1), true, true);
            if (floor is { } y)
            {
                context.PolyLineTo([new Point(points[^1].X, y), new Point(points[0].X, y)], false, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>Columns from zero, rounded on the side away from it. A day without a value leaves its place empty.</summary>
    private void DrawColumns(DrawingContext context, ChartModel model, ChartScale scale)
    {
        int count = model.Labels.Count;
        int groups = model.Series.Count;
        double slot = _plot.Width / count;
        double column = Math.Clamp(((slot - ColumnGap) / groups) - (groups > 1 ? ColumnGap : 0), 1, MaxColumn);
        double group = (groups * column) + ((groups - 1) * ColumnGap);
        double zero = Y(Math.Clamp(0, scale.Min, scale.Max), scale);
        for (int s = 0; s < groups; s++)
        {
            SolidColorBrush brush = Solid(ColorOf(model.Series[s]));
            for (int i = 0; i < Math.Min(count, model.Series[s].Values.Count); i++)
            {
                if (model.Series[s].Values[i] is not { } value || value == 0)
                {
                    continue;
                }

                double left = X(i, count) - (group / 2) + (s * (column + ColumnGap));
                context.DrawGeometry(brush, null, Column(left, column, zero, Y(value, scale)));
            }
        }
    }

    private static StreamGeometry Column(double left, double width, double zero, double end)
    {
        double tall = Math.Abs(zero - end);
        double corner = Math.Min(ColumnCorner, Math.Min(tall, width / 2));
        double inner = end < zero ? end + corner : end - corner;
        SweepDirection turn = end < zero ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(new Point(left, zero), true, true);
            context.LineTo(new Point(left, inner), false, false);
            context.ArcTo(new Point(left + corner, end), new Size(corner, corner), 0, false, turn, false, false);
            context.LineTo(new Point(left + width - corner, end), false, false);
            context.ArcTo(new Point(left + width, inner), new Size(corner, corner), 0, false, turn, false, false);
            context.LineTo(new Point(left + width, zero), false, false);
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>The day under the mouse: a line and a dot on each series, and a small card with the exact values.</summary>
    private void DrawHover(DrawingContext context, ChartModel model, ChartScale scale)
    {
        double x = X(_hover, model.Labels.Count);
        Func<double, string> format = model.FormatDetail ?? model.Format;
        var rows = new List<(Color Color, FormattedText Name, FormattedText Value)>();
        foreach (ChartSeries series in model.Series)
        {
            double? value = _hover < series.Values.Count ? series.Values[_hover] : null;
            rows.Add((
                ColorOf(series), Text(series.Name, 13, Theme("SoftInkBrush")),
                Text(value is { } v ? format(v) : Formatting.PtBr.Missing, 13, Theme("InkBrush"), bold: true)));
        }

        if (!IsColumns)
        {
            var line = new Pen(Theme("BorderBrush"), 1);
            line.Freeze();
            context.DrawLine(line, new Point(x, _plot.Top), new Point(x, _plot.Bottom));
            foreach (ChartSeries series in model.Series)
            {
                if (_hover < series.Values.Count && series.Values[_hover] is { } value)
                {
                    DrawDot(context, ColorOf(series), new Point(x, Y(value, scale)));
                }
            }
        }

        const double pad = 12;
        FormattedText title = Text(model.Labels[_hover], 12.5, Theme("SoftInkBrush"));
        double width = Math.Max(title.Width, rows.Max(r => r.Name.Width + r.Value.Width + 34)) + (2 * pad);
        double height = (2 * pad) - 4 + 18 + (rows.Count * 19);
        double left = x + 14 + width > ActualWidth ? Math.Max(0, x - 14 - width) : x + 14;
        double top = Math.Clamp(_plot.Top + 4, 0, Math.Max(0, ActualHeight - height));
        context.DrawRoundedRectangle(Theme("LightBrush"), null, new Rect(left, top, width, height), 9, 9);
        context.DrawText(title, new Point(left + pad, top + pad - 2));
        for (int i = 0; i < rows.Count; i++)
        {
            double y = top + pad + 17 + (i * 19);
            context.DrawRoundedRectangle(Solid(rows[i].Color), null, new Rect(left + pad, y + 5, 8, 8), 2.5, 2.5);
            context.DrawText(rows[i].Name, new Point(left + pad + 14, y));
            context.DrawText(rows[i].Value, new Point(left + width - pad - rows[i].Value.Width, y));
        }
    }
}
