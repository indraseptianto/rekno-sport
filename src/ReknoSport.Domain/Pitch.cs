namespace ReknoSport.Domain;

/// <summary>Transformasi proyektif 3x3 (baris demi baris).</summary>
public sealed record Homography(double[] M)
{
    public static Homography Identity { get; } = new([1, 0, 0, 0, 1, 0, 0, 0, 1]);

    /// <summary>Null bila titiknya berada di balik cakrawala.</summary>
    public FramePoint? Map(FramePoint p)
    {
        var w = M[6] * p.X + M[7] * p.Y + M[8];
        return w <= 1e-9 ? null : new((M[0] * p.X + M[1] * p.Y + M[2]) / w, (M[3] * p.X + M[4] * p.Y + M[5]) / w);
    }

    /// <summary>Terapkan <paramref name="first"/> lebih dulu, lalu yang ini.</summary>
    public Homography After(Homography first)
    {
        var r = new double[9];
        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
                for (var k = 0; k < 3; k++)
                    r[row * 3 + column] += M[row * 3 + k] * first.M[k * 3 + column];
        return new(r);
    }

    public Homography Inverse()
    {
        double a = M[0], b = M[1], c = M[2], d = M[3], e = M[4], f = M[5], g = M[6], h = M[7], i = M[8];
        var det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-12) return Identity;
        return new(
        [
            (e * i - f * h) / det, (c * h - b * i) / det, (b * f - c * e) / det,
            (f * g - d * i) / det, (a * i - c * g) / det, (c * d - a * f) / det,
            (d * h - e * g) / det, (b * g - a * h) / det, (a * e - b * d) / det
        ]);
    }

    /// <summary>Homografi yang memetakan empat titik <paramref name="from"/> ke <paramref name="to"/>.</summary>
    public static Homography? From(IReadOnlyList<FramePoint> from, IReadOnlyList<FramePoint> to)
    {
        // 8 persamaan linear, diselesaikan dengan eliminasi Gauss.
        var a = new double[8, 9];
        for (var i = 0; i < 4; i++)
        {
            double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            double[] first = [x, y, 1, 0, 0, 0, -u * x, -u * y, u];
            double[] second = [0, 0, 0, x, y, 1, -v * x, -v * y, v];
            for (var c = 0; c < 9; c++) (a[i * 2, c], a[i * 2 + 1, c]) = (first[c], second[c]);
        }
        for (var column = 0; column < 8; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < 8; row++)
                if (Math.Abs(a[row, column]) > Math.Abs(a[pivot, column])) pivot = row;
            if (Math.Abs(a[pivot, column]) < 1e-10) return null;
            for (var c = 0; c < 9; c++) (a[column, c], a[pivot, c]) = (a[pivot, c], a[column, c]);
            for (var row = 0; row < 8; row++)
            {
                if (row == column) continue;
                var factor = a[row, column] / a[column, column];
                for (var c = column; c < 9; c++) a[row, c] -= factor * a[column, c];
            }
        }
        var m = new double[9];
        for (var i = 0; i < 8; i++) m[i] = a[i, 8] / a[i, i];
        m[8] = 1;
        return new(m);
    }
}

/// <summary>Empat sudut sebuah persegi lapangan pada frame: garis A sisi jauh, garis A sisi dekat,
/// garis B sisi dekat, garis B sisi jauh. Ukuran dalam meter: lebar melintang, kedalaman memanjang.</summary>
public sealed record PitchCalibration(IReadOnlyList<FramePoint> Corners, double Width, double Depth)
{
    public const double PitchWidth = 68;

    public static readonly IReadOnlyList<(string Name, double Width, double Depth)> References =
    [
        ("Kotak penalti", 40.32, 16.5),
        ("Kotak gawang", 18.32, 5.5),
        ("Setengah lapangan", PitchWidth, 52.5)
    ];

    private IReadOnlyList<FramePoint> World => [new(0, 0), new(0, Width), new(Depth, Width), new(Depth, 0)];

    // Disimpan agar tidak dihitung ulang di tiap gambar. "with" ikut menyalinnya, jadi dicek asalnya.
    private IReadOnlyList<FramePoint>? _solvedFor;
    private (Homography? ToWorld, Homography? ToImage) _maps;

    private (Homography? ToWorld, Homography? ToImage) Maps
    {
        get
        {
            if (!ReferenceEquals(_solvedFor, Corners)) (_maps, _solvedFor) = (Solve(), Corners);
            return _maps;
        }
    }

    private (Homography?, Homography?) Solve()
    {
        if (!IsConvex(Corners)) return (null, null);
        var world = Homography.From(Corners, World);
        if (world is null) return (null, null);
        // Tandanya diatur agar w positif di dalam persegi.
        if (world.M[6] * Corners[0].X + world.M[7] * Corners[0].Y + world.M[8] < 0)
            world = new(world.M.Select(v => -v).ToArray());
        var image = world.Inverse();
        if (image.M[8] < 0) image = new(image.M.Select(v => -v).ToArray());
        return (world, image);
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Maps.ToWorld is not null;

    /// <summary>Titik frame ke meter di lapangan.</summary>
    public FramePoint? ToWorld(FramePoint image) => Maps.ToWorld?.Map(image);

    public FramePoint? ToImage(FramePoint world) => Maps.ToImage?.Map(world);

    public double? Metres(FramePoint a, FramePoint b) => ToWorld(a) is { } x && ToWorld(b) is { } y
        ? Math.Sqrt((x.X - y.X) * (x.X - y.X) + (x.Y - y.Y) * (x.Y - y.Y))
        : null;

    /// <summary>Lingkaran di atas rumput dengan jari-jari mendatar seperti di layar.</summary>
    public IReadOnlyList<FramePoint>? Circle(FramePoint centre, double imageRadius, int count = 48)
    {
        if (ToWorld(centre) is not { } middle || Metres(centre, centre with { X = centre.X + imageRadius }) is not { } r)
            return null;
        var points = new List<FramePoint>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = i * Math.Tau / count;
            if (ToImage(new(middle.X + r * Math.Cos(angle), middle.Y + r * Math.Sin(angle))) is not { } point) return null;
            points.Add(point);
        }
        return points;
    }

    /// <summary>Garis sejajar garis gawang melewati pemain, selebar lapangan.</summary>
    public IReadOnlyList<FramePoint> OffsideLine(FramePoint player)
    {
        if (ToWorld(player) is not { } at) return [];
        var from = Width / 2 - PitchWidth / 2;
        return Enumerable.Range(0, 69).Select(i => ToImage(new(at.X, from + i))).OfType<FramePoint>().ToList();
    }

    private static bool IsConvex(IReadOnlyList<FramePoint> p)
    {
        if (p.Count != 4) return false;
        var sign = 0;
        for (var i = 0; i < 4; i++)
        {
            var (a, b, c) = (p[i], p[(i + 1) % 4], p[(i + 2) % 4]);
            var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (Math.Abs(cross) < 1e-6 || (sign != 0 && Math.Sign(cross) != sign)) return false;
            sign = Math.Sign(cross);
        }
        return true;
    }
}

public sealed record SpeedLabel(FramePoint At, double KilometresPerHour);
