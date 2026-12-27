using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Diagram lapangan 105x68; satu klik per titik (PRD TAG-03).</summary>
public sealed class PitchView : FrameworkElement
{
    private PitchPoint? _start;
    private PitchPoint? _end;

    public event Action<PitchPoint>? Picked;

    public void Show(PitchPoint? start, PitchPoint? end)
    {
        _start = start;
        _end = end;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 280 : availableSize.Width;
        return new Size(width, width * 68 / 105);
    }

    private Point At(double x, double y) => new(x * ActualWidth, y * ActualHeight);

    protected override void OnRender(DrawingContext dc)
    {
        var line = new Pen(Brushes.White, 1.5);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34)), line,
            new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawLine(line, At(0.5, 0), At(0.5, 1));
        dc.DrawEllipse(null, line, At(0.5, 0.5), ActualWidth * 9.15 / 105, ActualWidth * 9.15 / 105);
        foreach (var left in new[] { true, false })
        {
            double X(double metres) => left ? metres / 105 : 1 - metres / 105;
            dc.DrawRectangle(null, line, new Rect(At(X(0), 13.84 / 68), At(X(16.5), 54.16 / 68)));
            dc.DrawRectangle(null, line, new Rect(At(X(0), 24.84 / 68), At(X(5.5), 43.16 / 68)));
        }

        if (_start is null) return;
        var from = At(_start.X, _start.Y);
        if (_end is not null)
        {
            var to = At(_end.X, _end.Y);
            dc.DrawLine(new Pen(Brushes.Gold, 2), from, to);
            dc.DrawEllipse(null, new Pen(Brushes.Gold, 2), to, 5, 5);
        }
        dc.DrawEllipse(Brushes.Gold, null, from, 5, 5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (ActualWidth > 0 && ActualHeight > 0)
            Picked?.Invoke(new PitchPoint(p.X / ActualWidth, p.Y / ActualHeight));
    }
}
