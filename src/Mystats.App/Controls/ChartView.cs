using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>
/// Draws a <see cref="ChartModel"/>: lines for daily series (net worth, health, visits) and columns of small squares for
/// comparisons (spending by category, tokens per day). The values are on the right, the labels under the plot, and the mouse
/// shows the day it is over with the exact values. The view models stay free of chart types.
/// </summary>
public sealed class ChartView : FrameworkElement
{
    private const double LabelSize = 11;
    private const double Cell = 6;
    private const double CellGap = 2;
    private const double MaxColumnCells = 6;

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
        _plot = new Rect(2, 8, Math.Max(10, ActualWidth - ticks.Max(t => t.Width) - 14), Math.Max(10, ActualHeight - bottom - 8));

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
        var dots = new Pen(Theme("GridBrush"), 1) { DashStyle = new DashStyle([1, 4], 0) };
        dots.Freeze();
        for (int i = 0; i < ticks.Count; i++)
        {
            double y = Math.Round(Y(scale.Ticks[i], scale)) + 0.5;
            context.DrawLine(dots, new Point(_plot.Left, y), new Point(_plot.Right, y));
            context.DrawText(ticks[i], new Point(ActualWidth - ticks[i].Width, y - (ticks[i].Height / 2)));
        }
    }

    /// <summary>The labels under the plot: as many as fit, always with the last one on a line chart (today).</summary>
    private void DrawLabels(DrawingContext context, ChartModel model)
    {
        int count = model.Labels.Count;
        List<FormattedText> labels = model.Labels.Select(l => Text(l, LabelSize, Theme("MutedBrush"))).ToList();
        double slot = _plot.Width / count;
        int step = IsColumns ? 1 : Math.Max(1, (int)Math.Ceiling((labels.Max(l => l.Width) + 26) / slot));
        for (int i = count - 1; i >= 0; i -= step)
        {
            FormattedText label = labels[i];
            if (IsColumns)
            {
                label.MaxTextWidth = Math.Max(8, slot - 4);
                label.MaxLineCount = 1;
                label.Trimming = TextTrimming.CharacterEllipsis;
            }

            double x = Math.Clamp(X(i, count) - (label.Width / 2), 0, Math.Max(0, _plot.Right - label.Width));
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
            context.DrawRoundedRectangle(Solid(ColorOf(series)), null, new Rect(x, y + 3, 8, 8), 2.5, 2.5);
            context.DrawText(name, new Point(x + 13, y));
            x += name.Width + 30;
        }
    }

    private void DrawLines(DrawingContext context, ChartModel model, ChartScale scale)
    {
        // One series gets a wash under it; with several the washes would mix, so they stay faint.
        byte wash = model.Series.Count == 1 ? (byte)0x5A : (byte)0x1E;
        foreach (ChartSeries series in model.Series)
        {
            Color color = ColorOf(series);
            var pen = new Pen(Solid(color), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            // The wash starts at zero, so a day under it hangs down from the zero line instead of standing on the bottom.
            double zero = Y(Math.Clamp(0, scale.Min, scale.Max), scale);
            LinearGradientBrush fill = Wash(color, wash, zero);
            Point? last = null;
            foreach (List<Point> run in Runs(series.Values, model.Labels.Count, scale))
            {
                last = run[^1];
                if (run.Count > 1)
                {
                    context.DrawGeometry(fill, null, Curve(run, zero));
                    context.DrawGeometry(null, pen, Curve(run, null));
                }
            }

            if (last is { } end)
            {
                context.DrawEllipse(Theme("SheetBrush"), pen, end, 4, 4);
            }
        }
    }

    /// <summary>The colour that fades towards the zero line, from both sides when the axis goes below it.</summary>
    private LinearGradientBrush Wash(Color color, byte wash, double zero)
    {
        Color full = Color.FromArgb(wash, color.R, color.G, color.B);
        Color none = Color.FromArgb(0, color.R, color.G, color.B);
        LinearGradientBrush brush = zero >= _plot.Bottom
            ? new LinearGradientBrush(full, none, 90)
            : new LinearGradientBrush([new GradientStop(full, 0), new GradientStop(none, (zero - _plot.Top) / _plot.Height), new GradientStop(full, 1)], _plot.TopLeft, _plot.BottomLeft)
            {
                MappingMode = BrushMappingMode.Absolute,
            };
        brush.Freeze();
        return brush;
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

    /// <summary>A smooth line that never goes past its points (monotone cubic), closed down to <paramref name="floor"/> for the wash.</summary>
    private static StreamGeometry Curve(IReadOnlyList<Point> points, double? floor)
    {
        int n = points.Count;
        var slopes = new double[n];
        for (int i = 1; i < n - 1; i++)
        {
            double before = (points[i].Y - points[i - 1].Y) / (points[i].X - points[i - 1].X);
            double after = (points[i + 1].Y - points[i].Y) / (points[i + 1].X - points[i].X);
            slopes[i] = before * after <= 0 ? 0 : 2 * before * after / (before + after);
        }

        slopes[0] = EndSlope((points[1].Y - points[0].Y) / (points[1].X - points[0].X), slopes[1]);
        slopes[^1] = EndSlope((points[^1].Y - points[^2].Y) / (points[^1].X - points[^2].X), slopes[^2]);

        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(floor is { } y ? new Point(points[0].X, y) : points[0], floor.HasValue, floor.HasValue);
            if (floor.HasValue)
            {
                context.LineTo(points[0], false, false);
            }

            for (int i = 1; i < n; i++)
            {
                double third = (points[i].X - points[i - 1].X) / 3;
                context.BezierTo(
                    new Point(points[i - 1].X + third, points[i - 1].Y + (slopes[i - 1] * third)),
                    new Point(points[i].X - third, points[i].Y - (slopes[i] * third)),
                    points[i], true, true);
            }

            if (floor is { } bottom)
            {
                context.LineTo(new Point(points[^1].X, bottom), false, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>The slope at an end of the curve, from its first two segments, kept within what does not overshoot.</summary>
    private static double EndSlope(double first, double next)
    {
        double slope = ((3 * first) - next) / 2;
        return slope * first <= 0 ? 0 : Math.Abs(slope) > Math.Abs(3 * first) ? 3 * first : slope;
    }

    /// <summary>
    /// Columns made of small squares, lit up to the value and fading towards the axis. The squares round the value up to the next
    /// row; the exact one is under the mouse.
    /// </summary>
    private void DrawColumns(DrawingContext context, ChartModel model, ChartScale scale)
    {
        int count = model.Labels.Count;
        int groups = model.Series.Count;
        double slot = _plot.Width / count;
        double room = Math.Max(Cell, ((slot * 0.72) - ((groups - 1) * 4)) / groups);
        int across = (int)Math.Clamp(Math.Floor((room + CellGap) / (Cell + CellGap)), 1, MaxColumnCells);
        double column = (across * (Cell + CellGap)) - CellGap;
        double group = (groups * column) + ((groups - 1) * 4);
        int rows = Math.Max(1, (int)Math.Floor((_plot.Height + CellGap) / (Cell + CellGap)));
        for (int s = 0; s < groups; s++)
        {
            Color color = ColorOf(model.Series[s]);
            SolidColorBrush[] shades = Enumerable.Range(0, rows).Select(r => Solid(color, (byte)(0x78 + (0x87 * r / Math.Max(1, rows - 1))))).ToArray();
            for (int i = 0; i < Math.Min(count, model.Series[s].Values.Count); i++)
            {
                if (model.Series[s].Values[i] is not > 0)
                {
                    continue;
                }

                int lit = Math.Clamp((int)Math.Ceiling((scale.Position(model.Series[s].Values[i]!.Value) * rows) - 1e-6), 1, rows);
                double left = X(i, count) - (group / 2) + (s * (column + 4));
                for (int row = 0; row < lit; row++)
                {
                    double y = _plot.Bottom - ((row + 1) * (Cell + CellGap)) + CellGap;
                    for (int c = 0; c < across; c++)
                    {
                        context.DrawRoundedRectangle(shades[row + rows - lit], null, new Rect(left + (c * (Cell + CellGap)), y, Cell, Cell), 1.5, 1.5);
                    }
                }
            }
        }
    }

    /// <summary>The day under the mouse: a dashed line and a dot on each series, and a small card with the exact values.</summary>
    private void DrawHover(DrawingContext context, ChartModel model, ChartScale scale)
    {
        double x = X(_hover, model.Labels.Count);
        Func<double, string> format = model.FormatDetail ?? model.Format;
        var rows = new List<(Color Color, FormattedText Name, FormattedText Value)>();
        foreach (ChartSeries series in model.Series)
        {
            double? value = _hover < series.Values.Count ? series.Values[_hover] : null;
            rows.Add((
                ColorOf(series), Text(series.Name, 12, Theme("MutedBrush")),
                Text(value is { } v ? format(v) : Formatting.PtBr.Missing, 12, Theme("TextBrush"), bold: true)));
        }

        if (!IsColumns)
        {
            var line = new Pen(Theme("MutedBrush"), 1) { DashStyle = new DashStyle([3, 3], 0) };
            line.Freeze();
            context.DrawLine(line, new Point(x, _plot.Top), new Point(x, _plot.Bottom));
            foreach (ChartSeries series in model.Series)
            {
                if (_hover < series.Values.Count && series.Values[_hover] is { } value)
                {
                    context.DrawEllipse(Theme("SheetBrush"), new Pen(Solid(ColorOf(series)), 2), new Point(x, Y(value, scale)), 4, 4);
                }
            }
        }

        const double pad = 12;
        FormattedText title = Text(model.Labels[_hover], 11.5, Theme("MutedBrush"));
        double width = Math.Max(title.Width, rows.Max(r => r.Name.Width + r.Value.Width + 34)) + (2 * pad);
        double height = (2 * pad) - 4 + 18 + (rows.Count * 19);
        double left = x + 14 + width > ActualWidth ? Math.Max(0, x - 14 - width) : x + 14;
        double top = Math.Clamp(_plot.Top + 4, 0, Math.Max(0, ActualHeight - height));
        context.DrawRoundedRectangle(Theme("TipBrush"), new Pen(Theme("BorderBrush"), 1), new Rect(left, top, width, height), 10, 10);
        context.DrawText(title, new Point(left + pad, top + pad - 2));
        for (int i = 0; i < rows.Count; i++)
        {
            double y = top + pad + 17 + (i * 19);
            context.DrawRoundedRectangle(Solid(rows[i].Color), null, new Rect(left + pad, y + 4, 8, 8), 2.5, 2.5);
            context.DrawText(rows[i].Name, new Point(left + pad + 14, y));
            context.DrawText(rows[i].Value, new Point(left + width - pad - rows[i].Value.Width, y));
        }
    }
}
