using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Gawang dilihat dari penembak. Dipakai untuk memilih titik dan untuk peta gawang.</summary>
public sealed class GoalView : FrameworkElement
{
    private IReadOnlyList<(PitchPoint Point, Brush Color)> _shots = [];
    private bool _zones;

    public event Action<PitchPoint>? Picked;

    public void Show(PitchPoint? point) => Show(point is null ? [] : [(point, Brushes.Gold)], false);

    public void Show(IReadOnlyList<(PitchPoint Point, Brush Color)> shots, bool zones)
    {
        _shots = shots;
        _zones = zones;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 280 : availableSize.Width;
        if (!double.IsInfinity(availableSize.Height))
            width = Math.Min(width, availableSize.Height * GoalMouth.Aspect);
        return new Size(width, width / GoalMouth.Aspect);
    }

    private Point At(double x, double y) => new(
        (x - GoalMouth.Left) / (GoalMouth.Right - GoalMouth.Left) * ActualWidth,
        (y - GoalMouth.Top) / (GoalMouth.Bottom - GoalMouth.Top) * ActualHeight);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x22, 0x2E)), null,
            new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1F, 0x4D, 0x36)), null,
            new Rect(At(GoalMouth.Left, 1), At(GoalMouth.Right, GoalMouth.Bottom)));

        var net = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
        for (var i = 1; i < 18; i++) dc.DrawLine(net, At(i / 18.0, 0), At(i / 18.0, 1));
        for (var i = 1; i < 6; i++) dc.DrawLine(net, At(0, i / 6.0), At(1, i / 6.0));

        if (_zones)
        {
            var counts = new int[3, 3];
            foreach (var (p, _) in _shots.Where(s => GoalMouth.OnTarget(s.Point)))
            {
                var (column, row) = GoalMouth.Zone(p);
                counts[column, row]++;
            }
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (var column = 0; column < 3; column++)
                for (var row = 0; row < 3; row++)
                {
                    if (counts[column, row] == 0) continue;
                    var area = new Rect(At(column / 3.0, row / 3.0), At((column + 1) / 3.0, (row + 1) / 3.0));
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(45, 0xF9, 0x73, 0x16)), null, area);
                    dc.DrawText(new FormattedText(counts[column, row].ToString(), CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, Brushes.White, dpi),
                        new Point(area.X + 5, area.Y + 2));
                }
        }

        var post = new Pen(Brushes.White, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(post, At(0, 1), At(0, 0));
        dc.DrawLine(post, At(0, 0), At(1, 0));
        dc.DrawLine(post, At(1, 0), At(1, 1));

        // Tepat sasaran: titik penuh. Melenceng: cincin.
        foreach (var (p, color) in _shots)
            if (GoalMouth.OnTarget(p)) dc.DrawEllipse(color, new Pen(Brushes.White, 1), At(p.X, p.Y), 6, 6);
            else dc.DrawEllipse(Brushes.Transparent, new Pen(color, 2), At(p.X, p.Y), 5, 5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (ActualWidth > 0 && ActualHeight > 0)
            Picked?.Invoke(new PitchPoint(
                GoalMouth.Left + p.X / ActualWidth * (GoalMouth.Right - GoalMouth.Left),
                GoalMouth.Top + p.Y / ActualHeight * (GoalMouth.Bottom - GoalMouth.Top)));
    }
}
