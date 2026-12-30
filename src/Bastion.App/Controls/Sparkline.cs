using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Bastion.App.Controls;

/// <summary>
/// A small trend line: the values from left to right, evenly spaced, scaled between their
/// lowest and highest, with a dot on the latest. A line of equal values sits in the middle;
/// fewer than two values draw nothing. With <see cref="AreaFill"/> set, the space under the
/// line is filled, for a larger chart.
/// </summary>
public sealed partial class Sparkline : Grid
{
    #region Constants
    private const double Inset = 3;
    private const double DotSize = 6;
    #endregion

    #region Static Fields
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline), new PropertyMetadata(null, OnValuesChanged));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Sparkline), new PropertyMetadata(null, OnStrokeChanged));
    public static readonly DependencyProperty AreaFillProperty = DependencyProperty.Register(nameof(AreaFill), typeof(Brush), typeof(Sparkline), new PropertyMetadata(null, OnAreaFillChanged));
    #endregion

    #region Fields
    private readonly Polygon area = new Polygon { Opacity = 0.14 };
    private readonly Polyline line = new Polyline { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly Ellipse dot = new Ellipse { Width = DotSize, Height = DotSize, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    #endregion

    #region Properties
    public IReadOnlyList<double>? Values
    {
        get
        {
            return (IReadOnlyList<double>?)GetValue(ValuesProperty);
        }
        set
        {
            SetValue(ValuesProperty, value);
        }
    }

    /// <summary>
    /// The line's and the dot's colour; set it with a theme resource so it follows the theme.
    /// </summary>
    public Brush? Stroke
    {
        get
        {
            return (Brush?)GetValue(StrokeProperty);
        }
        set
        {
            SetValue(StrokeProperty, value);
        }
    }

    /// <summary>
    /// The colour under the line, drawn faintly; leave it unset for a plain line.
    /// </summary>
    public Brush? AreaFill
    {
        get
        {
            return (Brush?)GetValue(AreaFillProperty);
        }
        set
        {
            SetValue(AreaFillProperty, value);
        }
    }
    #endregion

    public Sparkline()
    {
        Children.Add(area);
        Children.Add(line);
        Children.Add(dot);
        SizeChanged += OnSizeChanged;
    }

    #region Private Methods
    private void Draw()
    {
        PointCollection points = new PointCollection();
        IReadOnlyList<double>? values = Values;
        double width = ActualWidth - 2 * Inset;
        double height = ActualHeight - 2 * Inset;
        if (values == null || values.Count < 2 || width <= 0 || height <= 0)
        {
            line.Points = points;
            area.Points = new PointCollection();
            dot.Visibility = Visibility.Collapsed;
            return;
        }

        double lowest = values.Min();
        double highest = values.Max();
        double range = highest - lowest;
        for (int index = 0; index < values.Count; index++)
        {
            double x = Inset + width * index / (values.Count - 1);
            double share = range == 0 ? 0.5 : (values[index] - lowest) / range;
            double y = Inset + height * (1 - share);
            points.Add(new Point(x, y));
        }

        line.Points = points;
        Point last = points[points.Count - 1];
        PointCollection shape = new PointCollection();

        foreach (Point point in points)
            shape.Add(point);

        shape.Add(new Point(last.X, ActualHeight));
        shape.Add(new Point(points[0].X, ActualHeight));
        area.Points = shape;
        dot.Margin = new Thickness(last.X - DotSize / 2, last.Y - DotSize / 2, 0, 0);
        dot.Visibility = Visibility.Visible;
    }
    #endregion

    #region Event Handlers
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Draw();
    }
    #endregion

    #region Static Methods
    private static void OnValuesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((Sparkline)sender).Draw();
    }

    private static void OnStrokeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        Sparkline sparkline = (Sparkline)sender;
        sparkline.line.Stroke = (Brush?)e.NewValue;
        sparkline.dot.Fill = (Brush?)e.NewValue;
    }

    private static void OnAreaFillChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((Sparkline)sender).area.Fill = (Brush?)e.NewValue;
    }
    #endregion
}
