using System.Windows;
using System.Windows.Media;

namespace DriverUpdater.App.Controls;

/// <summary>Anel que mostra a fatia de drivers com atualização e de dispositivos com problema.</summary>
public sealed class DriverRing : FrameworkElement
{
    private const double Thickness = 12;
    private const double MinSweep = 8;   // graus: uma fatia pequena ainda precisa ser visível

    private static DependencyProperty Reg<T>(string name, T value) => DependencyProperty.Register(
        name, typeof(T), typeof(DriverRing), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TotalProperty = Reg(nameof(Total), 0);
    public static readonly DependencyProperty UpdatesProperty = Reg(nameof(Updates), 0);
    public static readonly DependencyProperty ProblemsProperty = Reg(nameof(Problems), 0);
    public static readonly DependencyProperty BaseBrushProperty = Reg<Brush>(nameof(BaseBrush), Brushes.Gray);
    public static readonly DependencyProperty UpdatesBrushProperty = Reg<Brush>(nameof(UpdatesBrush), Brushes.White);
    public static readonly DependencyProperty ProblemsBrushProperty = Reg<Brush>(nameof(ProblemsBrush), Brushes.White);

    public int Total { get => (int)GetValue(TotalProperty); set => SetValue(TotalProperty, value); }
    public int Updates { get => (int)GetValue(UpdatesProperty); set => SetValue(UpdatesProperty, value); }
    public int Problems { get => (int)GetValue(ProblemsProperty); set => SetValue(ProblemsProperty, value); }
    public Brush BaseBrush { get => (Brush)GetValue(BaseBrushProperty); set => SetValue(BaseBrushProperty, value); }
    public Brush UpdatesBrush { get => (Brush)GetValue(UpdatesBrushProperty); set => SetValue(UpdatesBrushProperty, value); }
    public Brush ProblemsBrush { get => (Brush)GetValue(ProblemsBrushProperty); set => SetValue(ProblemsBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(BaseBrush, Thickness), center, radius, radius);
        if (Total <= 0) return;

        double start = 0;
        foreach (var (count, brush) in new[] { (Updates, UpdatesBrush), (Problems, ProblemsBrush) })
        {
            if (count <= 0) continue;
            double sweep = Math.Clamp(360.0 * count / Total, MinSweep, 175);
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(At(start), false, false);
                g.ArcTo(At(start + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(brush, Thickness), arc);
            start += sweep + 2;
        }

        Point At(double degrees)
        {
            double a = (degrees - 90) * Math.PI / 180;
            return new Point(center.X + radius * Math.Cos(a), center.Y + radius * Math.Sin(a));
        }
    }
}
