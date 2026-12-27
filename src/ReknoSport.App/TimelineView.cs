using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Satu baris per kode; geser tepi klip untuk mengubah awal atau akhir (PRD TAG-06).</summary>
public sealed class TimelineView : FrameworkElement
{
    private const double LabelWidth = 190;
    private const double RowHeight = 20;
    private const double EdgeGrip = 5;

    private IReadOnlyList<MatchEvent> _events = [];
    private List<string> _rows = [];
    private Dictionary<string, Brush> _colors = [];
    private long _durationMs = 1;
    private long _positionMs;
    private Guid? _selected;
    private double _labelOffset;

    private MatchEvent? _drag;
    private bool _dragStart;
    private long _dragDeltaMs;
    private double _dragOriginX;

    public event Action<Guid>? Selected;
    public event Action<long>? SeekRequested;
    public event Action<Guid, long, long>? Adjusted;

    public void Show(IReadOnlyList<MatchEvent> events, IReadOnlyList<CodeButton> codes, long durationMs, Guid? selected)
    {
        _events = events;
        _rows = codes.Select(c => c.Name).Where(n => events.Any(e => e.Code == n))
            .Union(events.Select(e => e.Code)).ToList();
        _colors = codes.ToDictionary(c => c.Name, c => (Brush)new BrushConverter().ConvertFromString(c.Color)!);
        _durationMs = Math.Max(1, durationMs);
        _selected = selected;
        _drag = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void Select(Guid? id)
    {
        _selected = id;
        InvalidateVisual();
    }

    public long PositionMs
    {
        set
        {
            if (_positionMs == value) return;
            _positionMs = value;
            InvalidateVisual();
        }
    }

    /// <summary>Posisi gulir horizontal, agar nama baris tetap terlihat.</summary>
    public double LabelOffset
    {
        set { _labelOffset = value; InvalidateVisual(); }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(0, Math.Max(1, _rows.Count) * RowHeight);

    private double Scale => Math.Max(1, ActualWidth - LabelWidth) / _durationMs;
    private double X(long ms) => LabelWidth + ms * Scale;
    private long Ms(double x) => (long)Math.Clamp((x - LabelWidth) / Scale, 0, _durationMs);

    private Rect Bounds(MatchEvent e, long startMs, long endMs) =>
        new(X(startMs), _rows.IndexOf(e.Code) * RowHeight + 3,
            Math.Max(3, (endMs - startMs) * Scale), RowHeight - 6);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)), null,
            new Rect(0, 0, ActualWidth, ActualHeight));
        var rows = _rows.Select((name, index) => (name, index)).ToDictionary(r => r.name, r => r.index);
        var outline = new Pen(Brushes.White, 2);

        foreach (var e in _events)
        {
            var (start, end) = (e.StartMs, e.EndMs);
            if (_drag?.Id == e.Id)
            {
                if (_dragStart) start = Math.Clamp(start + _dragDeltaMs, 0, end - 1);
                else end = Math.Clamp(end + _dragDeltaMs, start + 1, _durationMs);
            }
            var bounds = new Rect(X(start), rows[e.Code] * RowHeight + 3,
                Math.Max(3, (end - start) * Scale), RowHeight - 6);
            dc.DrawRectangle(_colors.GetValueOrDefault(e.Code, Brushes.Gray),
                e.Id == _selected ? outline : null, bounds);
        }

        var playhead = X(Math.Min(_positionMs, _durationMs));
        dc.DrawLine(new Pen(Brushes.Red, 1), new Point(playhead, 0), new Point(playhead, ActualHeight));

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27)), null,
            new Rect(_labelOffset, 0, LabelWidth, ActualHeight));
        for (var i = 0; i < _rows.Count; i++)
        {
            var text = new FormattedText(_rows[i], CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, Brushes.White, dpi)
            { MaxTextWidth = LabelWidth - 8, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(text, new Point(_labelOffset + 4, i * RowHeight + 2));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var point = e.GetPosition(this);
        if (point.X < _labelOffset + LabelWidth) return;
        var hit = _events.LastOrDefault(x =>
        {
            var b = Bounds(x, x.StartMs, x.EndMs);
            b.Inflate(2, 0);
            return b.Contains(point);
        });
        if (hit is null)
        {
            SeekRequested?.Invoke(Ms(point.X));
            return;
        }

        var bounds = Bounds(hit, hit.StartMs, hit.EndMs);
        var nearStart = Math.Abs(point.X - bounds.Left) <= EdgeGrip;
        var nearEnd = Math.Abs(point.X - bounds.Right) <= EdgeGrip;
        _selected = hit.Id;
        Selected?.Invoke(hit.Id);
        if (e.ClickCount == 2) SeekRequested?.Invoke(hit.StartMs);
        else if (nearStart || nearEnd)
        {
            (_drag, _dragStart, _dragDeltaMs, _dragOriginX) = (hit, nearStart && !nearEnd, 0, point.X);
            CaptureMouse();
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is null) return;
        _dragDeltaMs = (long)((e.GetPosition(this).X - _dragOriginX) / Scale);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag is not { } drag) return;
        var delta = _dragDeltaMs;
        _drag = null;
        ReleaseMouseCapture();
        if (delta != 0) Adjusted?.Invoke(drag.Id, _dragStart ? delta : 0, _dragStart ? 0 : delta);
    }
}
