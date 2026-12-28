namespace ReknoSport.Domain;

/// <summary>Posisi satu jangkar tiap <see cref="Follow.StepMs"/> sejak waktu scene.
/// Point = -1 berarti jangkarnya titik tengah bentuk.</summary>
public sealed record Track(int Shape, int Point, IReadOnlyList<FramePoint> Positions);

public sealed record Trail(string Color, IReadOnlyList<FramePoint> Points);

/// <summary>Menggerakkan gambar mengikuti hasil pelacakan pemain.</summary>
public static class Follow
{
    public const long StepMs = 40;

    // Label, panah, dan garis menempel pada pemain terdekat dalam jarak ini (satuan tinggi frame).
    private const double AttachDistance = 0.2;

    /// <summary>Titik yang menunjuk seorang pemain dan karena itu dilacak.</summary>
    public static IEnumerable<(int Shape, int Point)> Anchors(IReadOnlyList<Shape> shapes)
    {
        for (var i = 0; i < shapes.Count; i++)
        {
            var shape = shapes[i];
            if (shape.Points.Count == 0) continue;
            if (EachPoint(shape.Kind))
                for (var p = 0; p < shape.Points.Count; p++)
                    yield return (i, p);
            else if (shape.Kind is ShapeKind.Highlight or ShapeKind.Lens or ShapeKind.Disc or ShapeKind.Beam or ShapeKind.Glow)
                yield return (i, 0);
            else if (shape.Kind is ShapeKind.Spotlight or ShapeKind.Circle && shape.Points.Count > 1)
                yield return (i, -1);
        }
    }

    // Bentuk yang tiap titiknya adalah seorang pemain.
    private static bool EachPoint(ShapeKind kind) => kind is ShapeKind.Formation or ShapeKind.Area or ShapeKind.Unit
        or ShapeKind.ZoneSolid or ShapeKind.ZoneStripes;

    public static FramePoint Anchor(Shape shape, int point) => point >= 0
        ? shape.Points[point]
        : new((shape.Points[0].X + shape.Points[1].X) / 2, (shape.Points[0].Y + shape.Points[1].Y) / 2);

    private static FramePoint Sample(Track track, long offsetMs)
    {
        var at = Math.Clamp(offsetMs / (double)StepMs, 0, track.Positions.Count - 1);
        var index = (int)at;
        var next = Math.Min(index + 1, track.Positions.Count - 1);
        var (a, b, t) = (track.Positions[index], track.Positions[next], at - index);
        return new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    /// <summary>Bentuk pada <paramref name="offsetMs"/> setelah waktu scene.</summary>
    public static IReadOnlyList<Shape> At(Scene scene, long offsetMs)
    {
        var moves = scene.Tracks.Where(t => t.Positions.Count > 0).Select(t =>
        {
            var now = Sample(t, offsetMs);
            var start = t.Positions[0];
            return (t.Shape, t.Point, Start: start, Dx: now.X - start.X, Dy: now.Y - start.Y);
        }).ToList();
        if (moves.Count == 0) return scene.Shapes;

        FramePoint Attached(FramePoint p, FramePoint near)
        {
            // Frame dianggap 16:9 supaya jarak mendatar dan tegak sebanding.
            double Distance(FramePoint a) => Math.Sqrt(Math.Pow((a.X - near.X) * 16 / 9, 2) + Math.Pow(a.Y - near.Y, 2));
            var best = moves.MinBy(m => Distance(m.Start));
            return Distance(best.Start) <= AttachDistance ? new(p.X + best.Dx, p.Y + best.Dy) : p;
        }

        return scene.Shapes.Select((shape, i) =>
        {
            var own = moves.Where(m => m.Shape == i).ToList();
            IReadOnlyList<FramePoint> points;
            if (shape.Kind == ShapeKind.Caption) // menempel di layar, bukan di lapangan
                points = shape.Points;
            else if (EachPoint(shape.Kind))
                points = shape.Points.Select((p, n) =>
                    own.Where(m => m.Point == n).Select(m => new FramePoint(p.X + m.Dx, p.Y + m.Dy))
                        .FirstOrDefault() ?? p).ToList();
            else if (own.Count > 0)
                points = shape.Points.Select(p => new FramePoint(p.X + own[0].Dx, p.Y + own[0].Dy)).ToList();
            else if (shape.Kind == ShapeKind.Free && shape.Points.Count > 0)
                points = shape.Points.Select(p => Attached(p, shape.Points[0])).ToList();
            else
                points = shape.Points.Select(p => Attached(p, p)).ToList();
            return shape with { Points = points };
        }).ToList();
    }

    /// <summary>Jalur yang sudah dilalui tiap pemain sampai saat ini.</summary>
    public static IReadOnlyList<Trail> Trails(Scene scene, long offsetMs)
    {
        if (!scene.Trail) return [];
        return scene.Tracks.Where(t => t.Positions.Count > 1 && t.Shape < scene.Shapes.Count).Select(t =>
        {
            var count = (int)Math.Clamp(offsetMs / StepMs + 1, 1, t.Positions.Count);
            return new Trail(scene.Shapes[t.Shape].Color, [.. t.Positions.Take(count), Sample(t, offsetMs)]);
        }).ToList();
    }
}
