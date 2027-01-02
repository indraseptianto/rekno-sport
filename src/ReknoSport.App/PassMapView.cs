using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Lapangan dengan panah operan. Klik kiri menandai titik, klik kanan memilih panah.</summary>
public sealed class PassMapView : FrameworkElement
{
    private IReadOnlyList<Pass> _passes = [];
    private Pass? _selected;
    private PitchPoint? _start;

    public event Action<PitchPoint>? Picked;
    public event Action<Pass>? Chosen;

    public static Color ColorOf(string result) => result == PassMap.Key ? Color.FromRgb(0xE0, 0x2B, 0xE8)
        : result == PassMap.Failed ? Color.FromRgb(0xB4, 0xB4, 0xB8) : Color.FromRgb(0x2E, 0x8B, 0xFF);

    public void Show(IReadOnlyList<Pass> passes, Pass? selected, PitchPoint? start)
    {
        _passes = passes;
        _selected = selected;
        _start = start;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 700 : availableSize.Width;
        if (!double.IsInfinity(availableSize.Height)) width = Math.Min(width, availableSize.Height * 105 / 68);
        return new Size(width, width * 68 / 105);
    }

    private Point At(PitchPoint p) => new(p.X * ActualWidth, p.Y * ActualHeight);

    protected override void OnRender(DrawingContext dc)
    {
        PitchView.DrawPitch(dc, ActualWidth, ActualHeight);
        // Yang dipilih digambar terakhir agar di atas.
        foreach (var pass in _passes.OrderBy(p => ReferenceEquals(p, _selected)))
        {
            var chosen = ReferenceEquals(pass, _selected);
            var brush = new SolidColorBrush(chosen ? Colors.Gold : ColorOf(pass.Result));
            var pen = new Pen(brush, chosen ? 4 : 2.2);
            if (pass.Result == PassMap.Failed) pen.DashStyle = DashStyles.Dash;
            Point from = At(pass.From), to = At(pass.To);
            dc.DrawLine(pen, from, to);
            var back = from - to;
            if (back.Length == 0) continue;
            back.Normalize();
            var side = new Vector(-back.Y, back.X);
            var head = new StreamGeometry();
            using (var g = head.Open())
            {
                g.BeginFigure(to, true, true);
                g.LineTo(to + back * 11 + side * 5, true, false);
                g.LineTo(to + back * 11 - side * 5, true, false);
            }
            dc.DrawGeometry(brush, null, head);
        }
        if (_start is not null) dc.DrawEllipse(Brushes.Gold, new Pen(Brushes.White, 1), At(_start), 6, 6);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (ActualWidth > 0 && ActualHeight > 0)
            Picked?.Invoke(new PitchPoint(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1)));
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        double Distance(Pass pass)
        {
            Point a = At(pass.From), b = At(pass.To);
            var line = b - a;
            var t = line.LengthSquared == 0 ? 0 : Math.Clamp(Vector.Multiply(p - a, line) / line.LengthSquared, 0, 1);
            return (p - (a + line * t)).Length;
        }
        if (_passes.MinBy(Distance) is { } nearest && Distance(nearest) <= 10) Chosen?.Invoke(nearest);
    }
}
