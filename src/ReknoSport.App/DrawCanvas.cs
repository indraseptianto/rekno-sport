using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Kanvas telestrasi: seret untuk bentuk dua titik, klik untuk area dan formasi.</summary>
public sealed class DrawCanvas : FrameworkElement
{
    private readonly List<Shape> _shapes = [];
    private Shape? _draft;

    public BitmapSource? Frame { get; set; }
    public ShapeKind Tool { get; set; } = ShapeKind.Arrow;
    public string Color { get; set; } = "#FFC53D";
    public int Thickness { get; set; } = 2;
    public string Label { get; set; } = "";

    public IReadOnlyList<Shape> Shapes => _shapes;

    public void Load(IEnumerable<Shape> shapes)
    {
        _shapes.Clear();
        _shapes.AddRange(shapes);
        InvalidateVisual();
    }

    /// <summary>Area dan formasi yang belum ditutup ikut disimpan.</summary>
    public void Finish()
    {
        if (_draft is { Kind: ShapeKind.Area or ShapeKind.Formation })
        {
            var points = _draft.Points.Take(_draft.Points.Count - 1).ToList();
            if (points.Count > 1) _shapes.Add(_draft with { Points = points });
        }
        _draft = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    public void Undo()
    {
        if (_draft is not null) _draft = null;
        else if (_shapes.Count > 0) _shapes.RemoveAt(_shapes.Count - 1);
        InvalidateVisual();
    }

    private Rect Area
    {
        get
        {
            if (Frame is null || ActualWidth <= 0 || ActualHeight <= 0) return Rect.Empty;
            var scale = Math.Min(ActualWidth / Frame.PixelWidth, ActualHeight / Frame.PixelHeight);
            var size = new Size(Frame.PixelWidth * scale, Frame.PixelHeight * scale);
            return new Rect((ActualWidth - size.Width) / 2, (ActualHeight - size.Height) / 2, size.Width, size.Height);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
        if (Frame is null || Area.IsEmpty) return;
        DrawingRenderer.Draw(dc, _draft is null ? _shapes : [.. _shapes, _draft], Frame, Area);
    }

    private FramePoint At(MouseEventArgs e)
    {
        var area = Area;
        var p = e.GetPosition(this);
        return new(Math.Clamp((p.X - area.X) / area.Width, 0, 1), Math.Clamp((p.Y - area.Y) / area.Height, 0, 1));
    }

    private bool Multi => Tool is ShapeKind.Area or ShapeKind.Formation;

    private Shape New(FramePoint point) =>
        new() { Kind = Tool, Color = Color, Size = Thickness, Points = [point, point] };

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Frame is null) return;
        var point = At(e);
        if (Tool == ShapeKind.Text)
        {
            if (Label.Trim().Length > 0) _shapes.Add(New(point) with { Points = [point], Text = Label.Trim() });
        }
        else if (Multi)
        {
            if (_draft is null) _draft = New(point);
            else if (e.ClickCount > 1) Finish();
            else _draft = _draft with { Points = [.. _draft.Points.Take(_draft.Points.Count - 1), point, point] };
        }
        else
        {
            _draft = New(point);
            CaptureMouse();
        }
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) => Finish();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_draft is null) return;
        var point = At(e);
        _draft = _draft.Kind == ShapeKind.Free
            ? _draft with { Points = [.. _draft.Points, point] }
            : _draft with { Points = [.. _draft.Points.Take(_draft.Points.Count - 1), point] };
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_draft is null || Multi) return;
        // Klik tanpa seret tidak membuat bentuk, kecuali cincin dan lensa yang punya ukuran minimum.
        var moved = _draft.Points[0] != _draft.Points[^1];
        if (moved || _draft.Kind is ShapeKind.Highlight or ShapeKind.Lens) _shapes.Add(_draft);
        _draft = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }
}
