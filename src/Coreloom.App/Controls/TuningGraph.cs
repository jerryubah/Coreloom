using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Coreloom.App.Themes;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Pages;

namespace Coreloom.App.Controls;

/// <summary>Which of the tuning section's curves a <see cref="TuningGraph"/> draws.</summary>
public enum TuningGraphKind
{
    /// <summary>The voltage/frequency curve: stock dashed, the tuning drawn over it, a handle to drag the undervolt point.</summary>
    Curve,

    /// <summary>The fan curve: speed by temperature, its points dragged, the hot range marked, the card's temperature now.</summary>
    Fan,
}

/// <summary>
/// The Overclocking &amp; Undervolting editor's graphs (since 1.9.6), over a <see cref="TuningViewModel"/>. In the
/// curve graph the handle is the point the card holds: drag it to a voltage and clock and the curve is raised to pass
/// through it and flattened after it (the view model works out the offset and cap). In the fan graph each point is
/// dragged; the view model keeps the curve safe (rising, never under the hot floors).
/// </summary>
public sealed class TuningGraph : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(TuningGraphKind), typeof(TuningGraph), new FrameworkPropertyMetadata(TuningGraphKind.Curve, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Left = 46, Right = 12, Top = 12, Bottom = 24;
    private TuningViewModel? _model;
    private int _dragging = -1;

    public TuningGraph()
    {
        Focusable = false;
        Cursor = Cursors.Hand;
        DataContextChanged += (_, _) => Attach(DataContext as TuningViewModel);
        Loaded += (_, _) => { if (ThemeService.Instance is { } theme) { theme.ThemeChanged += OnTheme; } };
        Unloaded += (_, _) => { if (ThemeService.Instance is { } theme) { theme.ThemeChanged -= OnTheme; } };
    }

    public TuningGraphKind Kind
    {
        get => (TuningGraphKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    private void OnTheme(object? sender, EventArgs e) => InvalidateVisual();

    private void Attach(TuningViewModel? model)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = model;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        InvalidateVisual();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TuningViewModel.TunedCurve) or nameof(TuningViewModel.StockCurve) or nameof(TuningViewModel.FanPoints)
            or nameof(TuningViewModel.Temperature) or nameof(TuningViewModel.FanCurveEnabled) or null or "")
        {
            InvalidateVisual();
        }
    }

    // ---- Scales ------------------------------------------------------------------------------------------------------

    private Rect Plot => new(Left, Top, Math.Max(10, ActualWidth - Left - Right), Math.Max(10, ActualHeight - Top - Bottom));

    private (double MinX, double MaxX, double MinY, double MaxY) Range()
    {
        if (Kind == TuningGraphKind.Fan || _model is null || _model.StockCurve.Count < 2)
        {
            return (FanCurves.MinCelsius, FanCurves.MaxCelsius, 0, 100);
        }

        var stock = _model.StockCurve;
        double maxMhz = Math.Max(stock.Max(p => p.MHz), _model.TunedCurve.Count > 0 ? _model.TunedCurve.Max(p => p.MHz) : 0);
        double minMhz = Math.Min(stock.Min(p => p.MHz), _model.TunedCurve.Count > 0 ? _model.TunedCurve.Min(p => p.MHz) : double.MaxValue);
        return (stock[0].MilliVolts, stock[^1].MilliVolts, Math.Floor(Math.Max(0, minMhz - 100) / 250) * 250, Math.Ceiling((maxMhz + 150) / 250) * 250);
    }

    private Point ToScreen(double x, double y)
    {
        var (minX, maxX, minY, maxY) = Range();
        var plot = Plot;
        return new Point(plot.Left + ((x - minX) / Math.Max(1, maxX - minX) * plot.Width), plot.Bottom - ((y - minY) / Math.Max(1, maxY - minY) * plot.Height));
    }

    private (double X, double Y) FromScreen(Point point)
    {
        var (minX, maxX, minY, maxY) = Range();
        var plot = Plot;
        double x = minX + ((Math.Clamp(point.X, plot.Left, plot.Right) - plot.Left) / plot.Width * (maxX - minX));
        double y = minY + ((plot.Bottom - Math.Clamp(point.Y, plot.Top, plot.Bottom)) / plot.Height * (maxY - minY));
        return (x, y);
    }

    // ---- Drawing --------------------------------------------------------------------------------------------------------

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // takes the mouse everywhere
        if (_model is null || ActualWidth < 60 || ActualHeight < 60)
        {
            return;
        }

        var text = ChartColors.Theme("TextSecondary");
        var grid = Color.FromArgb(60, text.R, text.G, text.B);
        var accent = ChartColors.Theme("Accent");
        var (minX, maxX, minY, maxY) = Range();
        var plot = Plot;

        // Grid and labels.
        double xStep = Kind == TuningGraphKind.Fan ? 10 : 50;
        double yStep = Kind == TuningGraphKind.Fan ? 20 : 250;
        for (double x = Math.Ceiling(minX / xStep) * xStep; x <= maxX + 0.01; x += xStep)
        {
            var p = ToScreen(x, minY);
            dc.DrawLine(ChartColors.DottedPen(grid, 1), new Point(p.X, plot.Top), new Point(p.X, plot.Bottom));
            if (Kind == TuningGraphKind.Fan || (int)x % 100 == 0)
            {
                Label(dc, Kind == TuningGraphKind.Fan ? $"{x:0}°" : (x / 1000).ToString("0.0#", CultureInfo.InvariantCulture) + " V", new Point(p.X, plot.Bottom + 5), text, center: true);
            }
        }

        for (double y = Math.Ceiling(minY / yStep) * yStep; y <= maxY + 0.01; y += yStep)
        {
            var p = ToScreen(minX, y);
            dc.DrawLine(ChartColors.DottedPen(grid, 1), new Point(plot.Left, p.Y), new Point(plot.Right, p.Y));
            Label(dc, Kind == TuningGraphKind.Fan ? $"{y:0}%" : y.ToString("N0", CultureInfo.InvariantCulture), new Point(plot.Left - 6, p.Y - 7), text, center: false);
        }

        if (Kind == TuningGraphKind.Fan)
        {
            DrawFan(dc, accent, text, plot);
        }
        else
        {
            DrawCurve(dc, accent, text, plot);
        }
    }

    private void DrawCurve(DrawingContext dc, Color accent, Color text, Rect plot)
    {
        var model = _model!;
        if (model.StockCurve.Count < 2)
        {
            return;
        }

        dc.DrawGeometry(null, ChartColors.DashedPen(Color.FromArgb(170, text.R, text.G, text.B), 1.4), Line(model.StockCurve.Select(p => ToScreen(p.MilliVolts, p.MHz))));
        var tuned = model.TunedCurve.Count > 1 ? model.TunedCurve : model.StockCurve;
        var points = tuned.Select(p => ToScreen(p.MilliVolts, p.MHz)).ToList();
        var area = new StreamGeometry();
        using (var g = area.Open())
        {
            g.BeginFigure(new Point(points[0].X, plot.Bottom), true, true);
            g.PolyLineTo([.. points, new Point(points[^1].X, plot.Bottom)], true, true);
        }

        area.Freeze();
        dc.DrawGeometry(ChartColors.AreaFill(accent, 0.16), null, area);
        dc.DrawGeometry(null, ChartColors.Pen(accent, 2.2), Line(points));

        if (model.CurveHandle is { } handle)
        {
            var h = ToScreen(handle.MilliVolts, handle.MHz);
            if (model.Draft.MaxClockMHz > 0)
            {
                dc.DrawLine(ChartColors.DottedPen(accent, 1.2), new Point(plot.Left, h.Y), new Point(plot.Right, h.Y));
            }

            dc.DrawEllipse(ChartColors.Solid(accent), ChartColors.Pen(Colors.White, 2), h, 7, 7);
            Label(dc, $"{handle.MHz:N0} MHz · {handle.MilliVolts / 1000.0:0.000} V", new Point(Math.Min(h.X + 12, plot.Right - 120), h.Y - 22), ChartColors.Theme("Text"), center: false, leftAligned: true);
        }
    }

    private void DrawFan(DrawingContext dc, Color accent, Color text, Rect plot)
    {
        var model = _model!;
        var hot = ChartColors.Theme("Critical");
        var hotStart = ToScreen(FanCurves.HotCelsius, 0);
        dc.DrawRectangle(ChartColors.Solid(Color.FromArgb(22, hot.R, hot.G, hot.B)), null, new Rect(new Point(hotStart.X, plot.Top), new Point(plot.Right, plot.Bottom)));
        // Low in the zone: from 80 °C the curve itself is at 70 % or more, so the label never sits under a point.
        Label(dc, "safety floor", new Point(hotStart.X + 6, plot.Bottom - 36), hot, center: false, leftAligned: true);

        var curve = model.FanPoints;
        if (curve.Count < 2)
        {
            return;
        }

        var color = model.FanCurveEnabled ? accent : text;
        var points = new List<Point> { ToScreen(FanCurves.MinCelsius, curve[0].Percent) };
        points.AddRange(curve.Select(p => ToScreen(p.Celsius, p.Percent)));
        points.Add(ToScreen(FanCurves.MaxCelsius, curve[^1].Percent));
        dc.DrawGeometry(null, ChartColors.Pen(color, 2.2), Line(points));
        foreach (var p in curve)
        {
            dc.DrawEllipse(ChartColors.Solid(color), ChartColors.Pen(Colors.White, 2), ToScreen(p.Celsius, p.Percent), 6, 6);
        }

        if (model.Temperature is double t && t >= FanCurves.MinCelsius && t <= FanCurves.MaxCelsius)
        {
            var now = ToScreen(t, FanCurves.Evaluate(curve, t));
            dc.DrawLine(ChartColors.DottedPen(text, 1.2), new Point(now.X, plot.Top), new Point(now.X, plot.Bottom));
            dc.DrawEllipse(null, ChartColors.Pen(color, 2), now, 4, 4);
            Label(dc, $"{t:0}° now", new Point(now.X + 6, plot.Bottom - 18), ChartColors.Theme("Text"), center: false, leftAligned: true);
        }
    }

    private static StreamGeometry Line(IEnumerable<Point> points)
    {
        var list = points.ToList();
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(list[0], false, false);
            g.PolyLineTo(list.Skip(1).ToList(), true, true);
        }

        geometry.Freeze();
        return geometry;
    }

    private void Label(DrawingContext dc, string text, Point at, Color color, bool center, bool leftAligned = false)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ChartFonts.UiRegular, 10.5,
            ChartColors.Solid(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double x = center ? at.X - (formatted.Width / 2) : leftAligned ? at.X : at.X - formatted.Width;
        dc.DrawText(formatted, new Point(x, at.Y));
    }

    // ---- Dragging ------------------------------------------------------------------------------------------------------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_model is null)
        {
            return;
        }

        var at = e.GetPosition(this);
        if (Kind == TuningGraphKind.Fan)
        {
            var points = _model.FanPoints;
            int nearest = -1;
            double best = 18;
            for (int i = 0; i < points.Count; i++)
            {
                double d = (ToScreen(points[i].Celsius, points[i].Percent) - at).Length;
                if (d < best)
                {
                    best = d;
                    nearest = i;
                }
            }

            if (nearest < 0)
            {
                return;
            }

            _dragging = nearest;
        }
        else
        {
            if (_model.StockCurve.Count < 2)
            {
                return;
            }

            _dragging = 0;
            Move(at);
        }

        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging >= 0 && IsMouseCaptured)
        {
            Move(e.GetPosition(this));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _dragging = -1;
        ReleaseMouseCapture();
    }

    private void Move(Point at)
    {
        var (x, y) = FromScreen(at);
        if (Kind == TuningGraphKind.Fan)
        {
            _model?.MoveFanPoint(_dragging, (int)Math.Round(x), (int)Math.Round(y));
        }
        else
        {
            _model?.MoveCurveHandle((int)Math.Round(x / 5) * 5, (int)Math.Round(y / GpuTuneLimits.CoreStep) * GpuTuneLimits.CoreStep);
        }
    }
}
