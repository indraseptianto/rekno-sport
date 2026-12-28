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
    private readonly Stack<List<Shape>> _history = new();
    private Shape? _draft;
    private int _selected = -1;
    private ShapeHit? _drag;
    private Shape? _dragOriginal;
    private FramePoint? _dragFrom;
    private bool _dragged;

    public BitmapSource? Frame { get; set; }
    public ShapeKind Tool { get; set; } = ShapeKind.Arrow;
    /// <summary>Mode pilih: seret bentuk atau titiknya.</summary>
    public bool Selecting { get; set; }
    public string Color { get; set; } = "#FFC53D";
    public int Thickness { get; set; } = 2;
    public string Label { get; set; } = "";
    public bool BehindPlayers { get; set; }

    public IReadOnlyList<Shape> Shapes => _shapes;

    public void Load(IEnumerable<Shape> shapes)
    {
        _shapes.Clear();
        _shapes.AddRange(shapes);
        _history.Clear();
        _selected = -1;
        InvalidateVisual();
    }

    private void Remember() => _history.Push([.. _shapes]);

    private void Add(Shape shape)
    {
        Remember();
        _shapes.Add(shape);
    }

    /// <summary>Area dan formasi yang belum ditutup ikut disimpan.</summary>
    public void Finish()
    {
        if (_draft is not null && IsMulti(_draft.Kind))
        {
            var points = _draft.Points.Take(_draft.Points.Count - 1).ToList();
            if (points.Count > 1) Add(_draft with { Points = points });
        }
        _draft = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    public void Undo()
    {
        if (_draft is not null) _draft = null;
        else if (_history.TryPop(out var before))
        {
            _shapes.Clear();
            _shapes.AddRange(before);
        }
        _selected = -1;
        InvalidateVisual();
    }

    public void Clear()
    {
        Finish();
        if (_shapes.Count == 0) return;
        Remember();
        _shapes.Clear();
        _selected = -1;
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (_selected < 0 || _selected >= _shapes.Count) return;
        Remember();
        _shapes.RemoveAt(_selected);
        _selected = -1;
        InvalidateVisual();
    }

    public void Deselect()
    {
        _selected = -1;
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
        var area = Area;
        DrawingRenderer.Draw(dc, _draft is null ? _shapes : [.. _shapes, _draft], Frame, area,
            key: BehindPlayers ? Frame : null);
        if (!Selecting || _selected < 0 || _selected >= _shapes.Count) return;

        // Pegangan hanya tampil di editor, tidak ikut diekspor.
        var shape = _shapes[_selected];
        var outline = new Pen(Brushes.Black, 1);
        foreach (var point in shape.Kind == ShapeKind.Free ? shape.Points.Take(1) : shape.Points)
            dc.DrawRectangle(Brushes.White, outline,
                new Rect(area.X + point.X * area.Width - 5, area.Y + point.Y * area.Height - 5, 10, 10));
    }

    private FramePoint At(MouseEventArgs e)
    {
        var area = Area;
        var p = e.GetPosition(this);
        return new(Math.Clamp((p.X - area.X) / area.Width, 0, 1), Math.Clamp((p.Y - area.Y) / area.Height, 0, 1));
    }

    private static bool IsMulti(ShapeKind kind) => kind is ShapeKind.Area or ShapeKind.Formation or ShapeKind.Unit
        or ShapeKind.ZoneSolid or ShapeKind.ZoneStripes;

    private bool Multi => IsMulti(Tool);

    private Shape New(FramePoint point) =>
        new() { Kind = Tool, Color = Color, Size = Thickness, Points = [point, point] };

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Frame is null) return;
        var point = At(e);
        if (Selecting)
        {
            _drag = ShapeEditing.Hit(_shapes, point, Frame.PixelWidth, Frame.PixelHeight);
            _selected = _drag?.Shape ?? -1;
            if (_drag is { } hit)
            {
                (_dragOriginal, _dragFrom, _dragged) = (_shapes[hit.Shape], point, false);
                CaptureMouse();
            }
        }
        else if (Tool is ShapeKind.Text or ShapeKind.Tag or ShapeKind.Caption)
        {
            if (Label.Trim().Length > 0) Add(New(point) with { Points = [point], Text = Label.Trim() });
        }
        else if (Multi)
        {
            if (_draft is null) _draft = New(point);
            else if (e.ClickCount > 1) Finish();
            else _draft = _draft with { Points = [.. _draft.Points.Take(_draft.Points.Count - 1), point, point] };
        }
        else if (Tool != ShapeKind.GroundText || Label.Trim().Length > 0)
        {
            _draft = New(point) with { Text = Tool == ShapeKind.GroundText ? Label.Trim() : "" };
            CaptureMouse();
        }
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) => Finish();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is { } drag && _dragOriginal is not null && _dragFrom is { } from)
        {
            var to = At(e);
            if (!_dragged && to == from) return;
            if (!_dragged) Remember();
            _dragged = true;
            _shapes[drag.Shape] = ShapeEditing.Move(_dragOriginal, drag.Point, to.X - from.X, to.Y - from.Y);
            InvalidateVisual();
            return;
        }
        if (Selecting && Frame is not null)
        {
            Cursor = ShapeEditing.Hit(_shapes, At(e), Frame.PixelWidth, Frame.PixelHeight) is null
                ? Cursors.Arrow : Cursors.SizeAll;
            return;
        }
        Cursor = Cursors.Cross;
        if (_draft is null) return;
        var point = At(e);
        _draft = _draft.Kind == ShapeKind.Free
            ? _draft with { Points = [.. _draft.Points, point] }
            : _draft with { Points = [.. _draft.Points.Take(_draft.Points.Count - 1), point] };
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag is not null)
        {
            _drag = null;
            ReleaseMouseCapture();
            return;
        }
        if (_draft is null || Multi) return;
        // Klik tanpa seret tidak membuat bentuk, kecuali cincin, cakram, sorot, dan lensa yang punya ukuran minimum.
        var moved = _draft.Points[0] != _draft.Points[^1];
        if (moved || _draft.Kind is ShapeKind.Highlight or ShapeKind.Disc or ShapeKind.Beam
                or ShapeKind.Glow or ShapeKind.Lens) Add(_draft);
        _draft = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }
}
