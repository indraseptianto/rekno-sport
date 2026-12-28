using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Frame dengan gambar bergerak dan bulatan yang bisa diseret di tiap pemain.</summary>
public sealed class CorrectCanvas : FrameworkElement
{
    private BitmapSource? _frame;
    private Scene? _scene;
    private int _step;
    private int _drag = -1;
    private FramePoint? _to;

    /// <summary>Indeks jalur dan posisi barunya.</summary>
    public event Action<int, FramePoint>? Corrected;

    public void Show(BitmapSource frame, Scene scene, int step)
    {
        (_frame, _scene, _step, _drag, _to) = (frame, scene, step, -1, null);
        InvalidateVisual();
    }

    private Rect Area
    {
        get
        {
            if (_frame is null || ActualWidth <= 0 || ActualHeight <= 0) return Rect.Empty;
            var scale = Math.Min(ActualWidth / _frame.PixelWidth, ActualHeight / _frame.PixelHeight);
            var (w, h) = (_frame.PixelWidth * scale, _frame.PixelHeight * scale);
            return new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        }
    }

    private Point Screen(FramePoint p, Rect area) => new(area.X + p.X * area.Width, area.Y + p.Y * area.Height);

    private FramePoint Position(Track track) => track.Positions[Math.Min(_step, track.Positions.Count - 1)];

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
        if (_frame is null || _scene is null || Area.IsEmpty) return;
        var area = Area;
        var offset = _step * Follow.StepMs;
        DrawingRenderer.Draw(dc, Follow.At(_scene, offset), _frame, area, Follow.Trails(_scene, offset),
            pitch: Follow.PitchAt(_scene, offset), speeds: Follow.Speeds(_scene, offset));
        var pen = new Pen(Brushes.Black, 2);
        for (var i = 0; i < _scene.Tracks.Count; i++)
        {
            var at = i == _drag && _to is not null ? _to : Position(_scene.Tracks[i]);
            dc.DrawEllipse(Brushes.Orange, pen, Screen(at, area), 8, 8);
        }
    }

    private FramePoint At(MouseEventArgs e)
    {
        var area = Area;
        var p = e.GetPosition(this);
        return new(Math.Clamp((p.X - area.X) / area.Width, 0, 1), Math.Clamp((p.Y - area.Y) / area.Height, 0, 1));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_scene is null || Area.IsEmpty) return;
        var area = Area;
        var mouse = e.GetPosition(this);
        // Bulatan terdekat dalam jangkauan.
        _drag = Enumerable.Range(0, _scene.Tracks.Count)
            .Select(i => (Index: i, Distance: (Screen(Position(_scene.Tracks[i]), area) - mouse).Length))
            .Where(x => x.Distance <= 24)
            .OrderBy(x => x.Distance)
            .Select(x => (int?)x.Index)
            .FirstOrDefault() ?? -1;
        _to = null;
        if (_drag >= 0) CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag < 0 || e.LeftButton != MouseButtonState.Pressed) return;
        _to = At(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag < 0) return;
        var (track, to) = (_drag, _to);
        ReleaseMouseCapture();
        _drag = -1;
        if (to is not null) Corrected?.Invoke(track, to);
    }
}
