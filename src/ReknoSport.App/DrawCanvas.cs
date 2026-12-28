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

    public PitchCalibration? Pitch { get; set; }
    /// <summary>Mode kalibrasi: klik empat sudut.</summary>
    public bool Calibrating { get; set; }
    public (double Width, double Depth) Reference { get; set; } =
        (PitchCalibration.References[0].Width, PitchCalibration.References[0].Depth);
    private readonly List<FramePoint> _corners = [];
    /// <summary>Petunjuk untuk pengguna selama kalibrasi.</summary>
    public event Action<string>? Message;

    public static readonly string[] CornerNames =
    [
        "1/4: sudut di garis gawang, sisi JAUH dari kamera",
        "2/4: sudut di garis gawang, sisi DEKAT kamera",
        "3/4: sudut di garis depan kotak, sisi DEKAT",
        "4/4: sudut di garis depan kotak, sisi JAUH"
    ];

    public void StartCalibration()
    {
        Finish();
        Calibrating = true;
        _corners.Clear();
        Message?.Invoke(CornerNames[0]);
        InvalidateVisual();
    }

    public void StopCalibration()
    {
        Calibrating = false;
        _corners.Clear();
        InvalidateVisual();
    }

    private void AddCorner(FramePoint point)
    {
        if (_corners.Count == 4) _corners.Clear();
        _corners.Add(point);
        if (_corners.Count < 4)
        {
            Message?.Invoke(CornerNames[_corners.Count]);
        }
        else
        {
            var pitch = new PitchCalibration([.. _corners], Reference.Width, Reference.Depth);
            if (pitch.IsValid)
            {
                Pitch = pitch;
                Message?.Invoke("Kalibrasi jadi. Garis biru harus pas dengan garis lapangan; bila meleset, klik ulang dari sudut 1.");
            }
            else
            {
                _corners.Clear();
                Message?.Invoke("Urutan sudut tidak membentuk kotak. Ulangi. " + CornerNames[0]);
            }
        }
        InvalidateVisual();
    }

    // Kotak acuan dan garis bantu, hanya di editor.
    private void DrawGrid(DrawingContext dc, Rect area)
    {
        Point Screen(FramePoint p) => new(area.X + p.X * area.Width, area.Y + p.Y * area.Height);
        var pen = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)), 2);
        if (Pitch is { IsValid: true } pitch)
        {
            void Line(double x0, double y0, double x1, double y1)
            {
                if (pitch.ToImage(new(x0, y0)) is { } a && pitch.ToImage(new(x1, y1)) is { } b)
                    dc.DrawLine(pen, Screen(a), Screen(b));
            }
            for (var i = 0; i <= 2; i++)
            {
                Line(pitch.Depth * i / 2, 0, pitch.Depth * i / 2, pitch.Width);
                Line(0, pitch.Width * i / 2, pitch.Depth, pitch.Width * i / 2);
            }
        }
        for (var i = 0; i < _corners.Count; i++)
        {
            var at = Screen(_corners[i]);
            dc.DrawEllipse(Brushes.White, pen, at, 9, 9);
            dc.DrawText(new FormattedText($"{i + 1}", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.Black, 1.0),
                new Point(at.X - 3.5, at.Y - 8));
        }
    }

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
            key: BehindPlayers ? Frame : null, pitch: Pitch);
        dc.PushClip(new RectangleGeometry(area));
        if (Calibrating) DrawGrid(dc, area);
        dc.Pop();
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
        if (Calibrating)
        {
            AddCorner(point);
            return;
        }
        if (Tool is ShapeKind.Offside or ShapeKind.Distance && !Selecting && Pitch is null)
        {
            Message?.Invoke("Kalibrasi lapangan dulu.");
            return;
        }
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
        else if (Tool == ShapeKind.Offside)
        {
            Add(New(point) with { Points = [point] });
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
        if (Calibrating || _draft is null) return;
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
