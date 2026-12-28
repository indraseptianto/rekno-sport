namespace ReknoSport.Domain;

/// <summary>Bagian gambar yang kena klik. Point -1 berarti seluruh bentuk.</summary>
public readonly record struct ShapeHit(int Shape, int Point);

/// <summary>Pilih dan seret bentuk telestrasi. Dihitung dalam piksel agar jarak klik konsisten.</summary>
public static class ShapeEditing
{
    public static ShapeHit? Hit(IReadOnlyList<Shape> shapes, FramePoint at, double width, double height)
    {
        var (x, y) = (at.X * width, at.Y * height);
        var grab = height * 0.025;
        // Yang digambar terakhir berada di atas.
        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            var shape = shapes[i];
            var points = shape.Points.Select(p => (X: p.X * width, Y: p.Y * height)).ToList();
            if (points.Count == 0) continue;

            // Coretan bebas dan cincin/lensa (titik pusat) hanya dipindah utuh.
            if (shape.Kind != ShapeKind.Free)
            {
                var first = shape.Kind is ShapeKind.Highlight or ShapeKind.Disc or ShapeKind.Beam or ShapeKind.Glow
                    or ShapeKind.Lens or ShapeKind.Caption or ShapeKind.Offside
                    or ShapeKind.Text or ShapeKind.Tag ? 1 : 0;
                for (var p = first; p < points.Count; p++)
                {
                    // Cincin formasi lebih besar dari titik biasa.
                    var reach = shape.Kind is ShapeKind.Formation or ShapeKind.Unit or ShapeKind.ZoneSolid or ShapeKind.ZoneStripes
                        ? height * 0.045 : grab;
                    if (Distance(x, y, points[p].X, points[p].Y) <= reach) return new(i, p);
                }
            }
            if (Body(shape, points, x, y, grab, height)) return new(i, -1);
        }
        return null;
    }

    /// <summary>Pindah satu titik atau seluruh bentuk, tetap di dalam frame.</summary>
    public static Shape Move(Shape shape, int point, double dx, double dy)
    {
        if (shape.Points.Count == 0 || point >= shape.Points.Count) return shape;
        if (point >= 0)
        {
            var moved = shape.Points.ToList();
            moved[point] = new(Math.Clamp(moved[point].X + dx, 0, 1), Math.Clamp(moved[point].Y + dy, 0, 1));
            return shape with { Points = moved };
        }
        // Batasi geserannya, bukan tiap titik, agar bentuk tidak berubah di tepi.
        dx = Math.Clamp(dx, -shape.Points.Min(p => p.X), 1 - shape.Points.Max(p => p.X));
        dy = Math.Clamp(dy, -shape.Points.Min(p => p.Y), 1 - shape.Points.Max(p => p.Y));
        return shape with { Points = [.. shape.Points.Select(p => new FramePoint(p.X + dx, p.Y + dy))] };
    }

    private static bool Body(Shape shape, List<(double X, double Y)> p, double x, double y, double grab, double height)
    {
        switch (shape.Kind)
        {
            case ShapeKind.Circle or ShapeKind.Spotlight when p.Count > 1:
                return InEllipse(x, y, (p[0].X + p[1].X) / 2, (p[0].Y + p[1].Y) / 2,
                    Math.Abs(p[1].X - p[0].X) / 2 + grab / 2, Math.Abs(p[1].Y - p[0].Y) / 2 + grab / 2);
            case ShapeKind.Highlight or ShapeKind.Disc or ShapeKind.Beam or ShapeKind.Glow when p.Count > 1:
                var r = Math.Max(Distance(p[0].X, p[0].Y, p[1].X, p[1].Y), height * 0.03);
                return InEllipse(x, y, p[0].X, p[0].Y, r + grab / 2, r * 0.38 + grab / 2);
            case ShapeKind.Lens when p.Count > 1:
                var radius = Math.Max(Distance(p[0].X, p[0].Y, p[1].X, p[1].Y), height * 0.048);
                return Distance(x, y, p[0].X, p[0].Y) <= radius;
            case ShapeKind.Text or ShapeKind.Tag:
                var size = height * (0.025 + 0.01 * shape.Size);
                var textWidth = Math.Max(1, shape.Text.Length) * size * 0.58;
                // Teks mulai di titiknya; label nama berpusat di titiknya.
                var left = shape.Kind == ShapeKind.Tag ? p[0].X - textWidth / 2 - size : p[0].X - grab / 2;
                var top = shape.Kind == ShapeKind.Tag ? p[0].Y - size : p[0].Y - grab / 2;
                return x >= left && x <= left + textWidth + 2 * size && y >= top && y <= top + size * 2;
            case ShapeKind.Caption:
                var half = Math.Max(1, shape.Text.Length) * height * (0.018 + 0.004 * shape.Size) * 0.3 + grab;
                return Math.Abs(x - p[0].X) <= half && Math.Abs(y - p[0].Y) <= height * 0.035;
            case ShapeKind.Offside:
                return Distance(x, y, p[0].X, p[0].Y) <= height * 0.045;
            case ShapeKind.GroundText:
                return NearPath(x, y, p, height * 0.045, closed: false);
            case ShapeKind.Area or ShapeKind.Unit or ShapeKind.ZoneSolid or ShapeKind.ZoneStripes when p.Count > 2:
                return InPolygon(x, y, p) || NearPath(x, y, p, grab / 2, closed: true);
            default:
                return NearPath(x, y, p, grab / 2, closed: false);
        }
    }

    private static double Distance(double ax, double ay, double bx, double by) =>
        Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    private static bool InEllipse(double x, double y, double cx, double cy, double rx, double ry) =>
        rx > 0 && ry > 0 && (x - cx) * (x - cx) / (rx * rx) + (y - cy) * (y - cy) / (ry * ry) <= 1;

    private static bool NearPath(double x, double y, List<(double X, double Y)> p, double within, bool closed)
    {
        for (var i = 0; i < p.Count - (closed ? 0 : 1); i++)
        {
            var (a, b) = (p[i], p[(i + 1) % p.Count]);
            var (vx, vy) = (b.X - a.X, b.Y - a.Y);
            var length = vx * vx + vy * vy;
            var t = length == 0 ? 0 : Math.Clamp(((x - a.X) * vx + (y - a.Y) * vy) / length, 0, 1);
            if (Distance(x, y, a.X + t * vx, a.Y + t * vy) <= within) return true;
        }
        return false;
    }

    private static bool InPolygon(double x, double y, List<(double X, double Y)> p)
    {
        var inside = false;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            if (p[i].Y > y != p[j].Y > y && x < (p[j].X - p[i].X) * (y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X)
                inside = !inside;
        return inside;
    }
}

public enum ClipDragMode { Move, Start, End }

/// <summary>Hasil menyeret klip di timeline, dengan tempel otomatis ke titik terdekat.</summary>
public static class ClipDrag
{
    public const long MinimumMs = 200;

    public static (long StartMs, long EndMs) Apply(
        long startMs, long endMs, ClipDragMode mode, long deltaMs, long durationMs,
        IReadOnlyCollection<long> snapPoints, long snapMs)
    {
        // Selisih ke titik tempel terdekat dalam jangkauan.
        long? Snap(long value) => snapPoints
            .Select(p => (long?)(p - value))
            .Where(d => Math.Abs(d!.Value) <= snapMs)
            .MinBy(d => Math.Abs(d!.Value));

        var length = endMs - startMs;
        var minimum = Math.Min(MinimumMs, length);
        switch (mode)
        {
            case ClipDragMode.Move:
                var start = startMs + deltaMs;
                var (a, b) = (Snap(start), Snap(start + length));
                if (a is not null && (b is null || Math.Abs(a.Value) <= Math.Abs(b.Value))) start += a.Value;
                else if (b is not null) start += b.Value;
                start = Math.Clamp(start, 0, Math.Max(0, durationMs - length));
                return (start, start + length);
            case ClipDragMode.Start:
                var from = startMs + deltaMs;
                from += Snap(from) ?? 0;
                return (Math.Clamp(from, 0, endMs - minimum), endMs);
            default:
                var to = endMs + deltaMs;
                to += Snap(to) ?? 0;
                return (startMs, Math.Clamp(to, startMs + minimum, Math.Max(startMs + minimum, durationMs)));
        }
    }
}
