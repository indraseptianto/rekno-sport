using System.Windows;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Gambar bergerak di atas MediaElement, mengikuti posisi video.</summary>
public sealed class FollowOverlay : FrameworkElement
{
    private (Scene Scene, long Offset)? _current;
    private Size _video;

    /// <summary>Scene yang aktif, jarak dari waktunya, dan ukuran asli video. Null = kosong.</summary>
    public Func<(Scene Scene, long Offset, Size Video)?>? Source { get; set; }

    public FollowOverlay()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => CompositionTarget.Rendering += OnFrame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var next = Source?.Invoke();
        (Scene, long)? current = next is { } n ? (n.Scene, n.Offset) : null;
        var video = next?.Video ?? default;
        if (Equals(current, _current) && video == _video) return;
        (_current, _video) = (current, video);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_current is not { } c || _video.Width <= 0 || _video.Height <= 0) return;
        // Sama dengan Stretch="Uniform" pada video.
        var scale = Math.Min(ActualWidth / _video.Width, ActualHeight / _video.Height);
        var (w, h) = (_video.Width * scale, _video.Height * scale);
        var area = new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        DrawingRenderer.Draw(dc, Follow.At(c.Scene, c.Offset), null, area, Follow.Trails(c.Scene, c.Offset),
            pitch: Follow.PitchAt(c.Scene, c.Offset), speeds: Follow.Speeds(c.Scene, c.Offset));
    }
}
