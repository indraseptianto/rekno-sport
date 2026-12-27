using System.Windows;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

public enum PitchMapMode { Titik, Umpan, Heatmap }

/// <summary>Peta lokasi, umpan atau tembakan, dan heatmap (PRD STA-03).</summary>
public sealed class PitchMap : FrameworkElement
{
    private const int Columns = 12;
    private const int Rows = 8;

    private IReadOnlyList<MatchEvent> _events = [];
    private Dictionary<string, Brush> _colors = [];
    private PitchMapMode _mode;

    public void Show(IReadOnlyList<MatchEvent> events, IReadOnlyList<CodeButton> codes, PitchMapMode mode)
    {
        _events = events;
        _colors = codes.ToDictionary(c => c.Name, c => (Brush)new BrushConverter().ConvertFromString(c.Color)!);
        _mode = mode;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 700 : availableSize.Width;
        if (!double.IsInfinity(availableSize.Height)) width = Math.Min(width, availableSize.Height * 105 / 68);
        return new Size(width, width * 68 / 105);
    }

    protected override void OnRender(DrawingContext dc)
    {
        PitchView.DrawPitch(dc, ActualWidth, ActualHeight);
        Point At(PitchPoint p) => new(p.X * ActualWidth, p.Y * ActualHeight);
        var located = _events.Where(e => e.Location is not null).ToList();

        if (_mode == PitchMapMode.Heatmap)
        {
            var counts = new int[Columns, Rows];
            foreach (var e in located)
                counts[Math.Min(Columns - 1, (int)(e.Location!.X * Columns)),
                       Math.Min(Rows - 1, (int)(e.Location.Y * Rows))]++;
            var max = counts.Cast<int>().DefaultIfEmpty(0).Max();
            for (var x = 0; x < Columns && max > 0; x++)
                for (var y = 0; y < Rows; y++)
                    if (counts[x, y] > 0)
                        dc.DrawRectangle(
                            new SolidColorBrush(Color.FromArgb((byte)(60 + 180 * counts[x, y] / max), 0xF9, 0x73, 0x16)),
                            null, new Rect(x * ActualWidth / Columns, y * ActualHeight / Rows,
                                ActualWidth / Columns, ActualHeight / Rows));
            return;
        }

        foreach (var e in located)
        {
            var brush = _colors.GetValueOrDefault(e.Code, Brushes.Gold);
            var from = At(e.Location!);
            if (_mode == PitchMapMode.Umpan)
            {
                if (e.EndLocation is null) continue;
                var to = At(e.EndLocation);
                var pen = new Pen(Brushes.White, 1.5);
                dc.DrawLine(pen, from, to);
                var direction = from - to;
                if (direction.Length > 0)
                {
                    direction.Normalize();
                    var side = new Vector(-direction.Y, direction.X);
                    dc.DrawLine(pen, to, to + direction * 9 + side * 4);
                    dc.DrawLine(pen, to, to + direction * 9 - side * 4);
                }
            }
            dc.DrawEllipse(brush, new Pen(Brushes.White, 1), from, 6, 6);
        }
    }
}
