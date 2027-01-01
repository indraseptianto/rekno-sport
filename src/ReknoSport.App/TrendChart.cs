using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ReknoSport.App;

/// <summary>Batang per pertandingan untuk satu kode. Nilai kosong ditulis tanpa batang.</summary>
public sealed class TrendChart : FrameworkElement
{
    private IReadOnlyList<(string Title, double? Value)> _bars = [];
    private double _max;

    /// <summary><paramref name="max"/> nol berarti mengikuti nilai tertinggi.</summary>
    public void Show(IReadOnlyList<(string Title, double? Value)> bars, double max)
    {
        _bars = bars;
        _max = max > 0 ? max : bars.Select(b => b.Value ?? 0).DefaultIfEmpty(0).Max();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_bars.Count == 0) return;
        var text = (Brush?)TryFindResource("Muted") ?? Brushes.Gray;
        var fill = (Brush?)TryFindResource("Accent") ?? Brushes.Orange;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Label(string value, double width) => new(value, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, text, dpi)
        {
            MaxTextWidth = Math.Max(1, width), MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center
        };

        var slot = Math.Min(140, ActualWidth / _bars.Count);
        var bar = Math.Min(56, slot * 0.6);
        var ground = ActualHeight - 20;
        dc.DrawLine(new Pen(text, 1), new Point(0, ground), new Point(slot * _bars.Count, ground));
        for (var i = 0; i < _bars.Count; i++)
        {
            var (title, value) = _bars[i];
            var left = i * slot;
            var height = value is { } v && _max > 0 ? (ground - 20) * v / _max : 0;
            if (height > 0)
                dc.DrawRectangle(fill, null, new Rect(left + (slot - bar) / 2, ground - height, bar, height));
            dc.DrawText(Label(value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "tanpa hasil", slot),
                new Point(left, ground - height - 18));
            dc.DrawText(Label(title, slot - 4), new Point(left + 2, ground + 3));
        }
    }
}
