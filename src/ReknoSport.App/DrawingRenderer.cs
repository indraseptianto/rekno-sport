using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Satu renderer untuk editor, presentasi, PNG, dan ekspor video, sehingga hasilnya sama.</summary>
internal static class DrawingRenderer
{
    private const double LensZoom = 2.2;

    /// <param name="frame">Null untuk lapisan transparan di atas video berjalan (lensa tidak digambar).</param>
    /// <param name="progress">0-1 untuk animasi masuk.</param>
    /// <param name="key">Frame untuk mengenali pemain, agar mereka tampil di atas grafis lapangan.</param>
    public static void Draw(DrawingContext dc, IReadOnlyList<Shape> shapes, BitmapSource? frame, Rect area,
        IReadOnlyList<Trail>? trails = null, double progress = 1, BitmapSource? key = null,
        PitchCalibration? pitch = null, IReadOnlyList<SpeedLabel>? speeds = null)
    {
        _pitch = pitch is { IsValid: true } ? pitch : null;
        var eased = 1 - Math.Pow(1 - Math.Clamp(progress, 0, 1), 3);
        dc.PushClip(new RectangleGeometry(area));
        if (frame is not null) dc.DrawImage(frame, area);
        dc.PushOpacity(eased);
        Spotlights(dc, shapes, area);
        dc.Pop();

        void Ground(DrawingContext target, Rect bounds)
        {
            foreach (var trail in trails ?? []) DrawTrail(target, trail, bounds);
            foreach (var shape in shapes.Where(s => !OnTop(s.Kind))) DrawShape(target, shape, frame, bounds, eased);
        }

        if (key is null) Ground(dc, area);
        else dc.DrawImage(Keyed(shapes, key, Ground), area);

        dc.PushOpacity(eased);
        foreach (var shape in shapes.Where(s => OnTop(s.Kind))) DrawShape(dc, shape, frame, area, 1);
        foreach (var speed in speeds ?? [])
            Pill(dc, $"{speed.KilometresPerHour.ToString("0", Indonesian)} km/j", Map(speed.At, area), area);
        dc.Pop();
        dc.Pop();
    }

    // Kalibrasi untuk satu kali gambar; renderer hanya dipakai dari satu thread per jendela.
    [ThreadStatic] private static PitchCalibration? _pitch;

    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");

    private static FramePoint Normalize(Point p, Rect area) =>
        new((p.X - area.X) / area.Width, (p.Y - area.Y) / area.Height);

    // Lingkaran di tanah: mengikuti perspektif bila sudah dikalibrasi, elips biasa bila belum.
    private static Geometry Flat(Point centre, double rx, double ry, Rect area)
    {
        if (rx > 0 && _pitch?.Circle(Normalize(centre, area), rx / area.Width) is { } circle)
            return Path_(circle.Select(p => Map(p, area)).ToList(), closed: true);
        return new EllipseGeometry(centre, rx, ry);
    }

    private static void Flat(DrawingContext dc, Brush? fill, Pen? pen, Point centre, double rx, double ry, Rect area) =>
        dc.DrawGeometry(fill, pen, Flat(centre, rx, ry, area));

    private static void Pill(DrawingContext dc, string value, Point centre, Rect area)
    {
        var text = new FormattedText(value, Indonesian, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            area.Height * 0.022, Brushes.White, 1.0);
        var pad = area.Height * 0.008;
        dc.DrawRoundedRectangle(Fill(Colors.Black, 200), null, new Rect(
            centre.X - text.Width / 2 - pad, centre.Y - text.Height / 2, text.Width + pad * 2, text.Height), pad, pad);
        dc.DrawText(text, new Point(centre.X - text.Width / 2, centre.Y - text.Height / 2));
    }

    private static bool OnTop(ShapeKind kind) => kind is ShapeKind.Tag or ShapeKind.Text or ShapeKind.Lens or ShapeKind.Caption;

    // Grafis lapangan pada ukuran frame, lalu dilubangi di tempat pemain berdiri.
    private static BitmapSource Keyed(IReadOnlyList<Shape> shapes, BitmapSource frame, Action<DrawingContext, Rect> ground)
    {
        var (width, height) = (frame.PixelWidth, frame.PixelHeight);
        var layer = Render(width, height, dc => ground(dc, new Rect(0, 0, width, height)));
        var stride = width * 4;
        var pixels = new byte[stride * height];
        layer.CopyPixels(pixels, stride, 0);
        var feet = Follow.Anchors(shapes).Select(a => Follow.Anchor(shapes[a.Shape], a.Point));
        PlayerKey.Cut(Pixels(frame), pixels, width, height, feet);
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    // Disimpan per frame: editor menggambar ulang di tiap gerakan mouse.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, byte[]> FramePixels = new();

    private static byte[] Pixels(BitmapSource frame) => FramePixels.GetValue(frame, source =>
    {
        var data = new byte[source.PixelWidth * source.PixelHeight * 4];
        new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0).CopyPixels(data, source.PixelWidth * 4, 0);
        return data;
    });

    private static BitmapSource Render(int width, int height, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Frame beserta gambarnya pada ukuran asli frame.</summary>
    public static BitmapSource Compose(BitmapSource frame, IReadOnlyList<Shape> shapes,
        bool behindPlayers = false, double progress = 1, PitchCalibration? pitch = null) =>
        Render(frame.PixelWidth, frame.PixelHeight, dc => Draw(dc, shapes, frame,
            new Rect(0, 0, frame.PixelWidth, frame.PixelHeight), null, progress, behindPlayers ? frame : null, pitch));

    /// <summary>Lapisan transparan berisi gambar saja, untuk ditumpuk ke video saat ekspor.</summary>
    public static BitmapSource Layer(int width, int height, IReadOnlyList<Shape> shapes, IReadOnlyList<Trail> trails,
        BitmapSource? key = null, PitchCalibration? pitch = null, IReadOnlyList<SpeedLabel>? speeds = null) =>
        Render(width, height,
            dc => Draw(dc, shapes, null, new Rect(0, 0, width, height), trails, 1, key, pitch, speeds));

    private static void DrawTrail(DrawingContext dc, Trail trail, Rect area)
    {
        if (trail.Points.Count < 2) return;
        var color = (Color)ColorConverter.ConvertFromString(trail.Color);
        var pen = new Pen(Fill(color, 210), area.Height * 0.007)
        {
            DashStyle = new DashStyle([1.5, 1.5], 0), LineJoin = PenLineJoin.Round
        };
        dc.DrawGeometry(null, pen, Path_(trail.Points.Select(p => Map(p, area)).ToList(), closed: false));
    }

    public static void SavePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Dibaca penuh ke memori agar file tidak terkunci.</summary>
    public static BitmapSource Load(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(Path.GetFullPath(path));
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static Point Map(FramePoint p, Rect area) => new(area.X + p.X * area.Width, area.Y + p.Y * area.Height);

    private static Color ColorOf(Shape shape) => (Color)ColorConverter.ConvertFromString(shape.Color);

    private static Brush Fill(Color color, byte alpha) =>
        new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));

    // Semua sorot digabung: satu lapisan gelap dengan lubang di tiap sorotan.
    private static void Spotlights(DrawingContext dc, IReadOnlyList<Shape> shapes, Rect area)
    {
        Geometry? holes = null;
        foreach (var shape in shapes.Where(s => s.Kind == ShapeKind.Spotlight && s.Points.Count > 1))
        {
            var hole = new EllipseGeometry(new Rect(Map(shape.Points[0], area), Map(shape.Points[1], area)));
            holes = holes is null ? hole : new CombinedGeometry(GeometryCombineMode.Union, holes, hole);
        }
        if (holes is null) return;
        dc.DrawGeometry(Fill(Colors.Black, 150), null,
            new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(area), holes));
    }

    private static Pen Rounded(Brush brush, double width) => new(brush, width)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
    };

    // Sebagian jalur, untuk animasi garis yang memanjang.
    private static List<Point> Partial(List<Point> points, double fraction)
    {
        if (fraction >= 1 || points.Count < 2) return points;
        var left = fraction * points.Zip(points.Skip(1), (a, b) => (b - a).Length).Sum();
        var result = new List<Point> { points[0] };
        for (var i = 1; i < points.Count; i++)
        {
            var step = points[i] - points[i - 1];
            if (step.Length >= left)
            {
                if (step.Length > 0) result.Add(points[i - 1] + step * (left / step.Length));
                break;
            }
            left -= step.Length;
            result.Add(points[i]);
        }
        return result.Count > 1 ? result : [points[0], points[0]];
    }

    private static void DrawShape(DrawingContext dc, Shape shape, BitmapSource? frame, Rect area, double grow)
    {
        if (shape.Points.Count == 0 || grow <= 0) return;
        var color = ColorOf(shape);
        var width = area.Height * 0.004 * shape.Size;
        var pen = Rounded(new SolidColorBrush(color), width);
        var points = shape.Points.Select(p => Map(p, area)).ToList();
        var first = points[0];
        var last = points[^1];
        var tip = first + (last - first) * grow;
        // Jari-jari dari seretan, dengan ukuran minimum.
        double Radius(double minimum) => Math.Max((last - first).Length, area.Height * minimum) * grow;

        switch (shape.Kind)
        {
            case ShapeKind.Line:
            case ShapeKind.Free:
                dc.DrawGeometry(null, pen, Path_(Partial(points, grow), closed: false));
                break;
            case ShapeKind.Arrow:
                Arrow(dc, pen, first, tip, width);
                break;
            case ShapeKind.Run:
                var dashed = new Pen(pen.Brush, width * 1.2) { DashStyle = new DashStyle([2.6, 1.6], 0) };
                Arrow(dc, dashed, first, tip, width * 1.2);
                break;
            case ShapeKind.BlockArrow:
                BlockArrow(dc, color, first, tip, width, area);
                break;
            case ShapeKind.Circle:
            case ShapeKind.Area:
                dc.PushOpacity(grow);
                if (shape.Kind == ShapeKind.Area)
                    dc.DrawGeometry(Fill(color, 60), pen, Path_(points, closed: true));
                else
                {
                    var box = new Rect(first, last);
                    dc.DrawEllipse(null, pen, Center(box), box.Width / 2, box.Height / 2);
                }
                dc.Pop();
                break;
            case ShapeKind.Highlight:
                // Cincin di kaki pemain: pusat di titik pertama.
                Ring(dc, color, first, Radius(0.03), area);
                break;
            case ShapeKind.Disc:
                Disc(dc, color, first, Radius(0.045), area, grow);
                break;
            case ShapeKind.Beam:
                Beam(dc, color, first, Radius(0.04), area, grow);
                break;
            case ShapeKind.Formation:
                // Garis penghubung berpendar, lalu penanda di tiap pemain.
                if (points.Count > 1)
                {
                    var link = Path_(Partial(points, grow), closed: false);
                    dc.DrawGeometry(null, Rounded(Fill(color, 70), width * 3.2), link);
                    dc.DrawGeometry(null, Rounded(new SolidColorBrush(color), width * 1.3), link);
                    dc.DrawGeometry(null, Rounded(Fill(Colors.White, 150), width * 0.35), link);
                }
                foreach (var point in points)
                    Marker(dc, color, point, area.Height * (0.02 + 0.006 * shape.Size) * grow, area);
                break;
            case ShapeKind.ZoneSolid:
            case ShapeKind.ZoneStripes:
                Zone(dc, color, points, width, area, grow, shape.Kind == ShapeKind.ZoneStripes);
                break;
            case ShapeKind.Glow:
                var radius = Radius(0.05);
                Flat(dc, new RadialGradientBrush(
                    Color.FromArgb(230, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B)),
                    null, first, radius * 1.4, radius * 0.55, area);
                break;
            case ShapeKind.Offside:
                Offside(dc, color, shape.Points[0], width, area, grow);
                break;
            case ShapeKind.Distance:
                dc.DrawGeometry(null, new Pen(Brushes.Black, width * 2), Path_([first, tip], closed: false));
                dc.DrawGeometry(null, pen, Path_([first, tip], closed: false));
                dc.DrawEllipse(pen.Brush, null, first, width * 1.6, width * 1.6);
                dc.DrawEllipse(pen.Brush, null, tip, width * 1.6, width * 1.6);
                if (_pitch?.Metres(shape.Points[0], shape.Points[^1]) is { } metres)
                    Pill(dc, $"{metres.ToString("0.0", Indonesian)} m", first + (tip - first) / 2, area);
                break;
            case ShapeKind.GroundText:
                GroundText(dc, color, shape, first, last, area, grow);
                break;
            case ShapeKind.Caption:
                Caption(dc, color, shape, first, area);
                break;
            case ShapeKind.Unit:
                Unit(dc, color, points, width, area, grow);
                break;
            case ShapeKind.Tag:
                Tag(dc, color, shape, first, area);
                break;
            case ShapeKind.Lens when frame is not null:
                Lens(dc, pen, frame, area, shape.Points[0], first, Math.Max((last - first).Length, width * 6));
                break;
            case ShapeKind.Text:
                var text = new FormattedText(shape.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold,
                        FontStretches.Normal),
                    area.Height * (0.025 + 0.01 * shape.Size), new SolidColorBrush(color), 1.0);
                var pad = area.Height * 0.008;
                dc.DrawRectangle(Fill(Colors.Black, 170), null,
                    new Rect(first.X - pad, first.Y - pad, text.Width + 2 * pad, text.Height + 2 * pad));
                dc.DrawText(text, first);
                break;
        }
    }

    private static void Offside(DrawingContext dc, Color color, FramePoint player, double width, Rect area,
        double grow)
    {
        var line = _pitch?.OffsideLine(player).Select(p => Map(p, area)).ToList();
        if (line is not { Count: > 1 }) return;
        var path = Path_(Partial(line, grow), closed: false);
        dc.DrawGeometry(null, Rounded(Fill(color, 80), width * 3.5), path);
        dc.DrawGeometry(null, Rounded(new SolidColorBrush(color), width * 1.2), path);
    }

    // Cincin putih berpendar dengan isi berwarna, gepeng seperti di tanah.
    private static void Marker(DrawingContext dc, Color color, Point center, double radius, Rect area)
    {
        var flat = radius * 0.45;
        var glow = new RadialGradientBrush(Color.FromArgb(190, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        Flat(dc, glow, null, center, radius * 1.8, flat * 2.1, area);
        Flat(dc, Fill(color, 110), new Pen(Brushes.White, area.Height * 0.006), center, radius, flat, area);
        Flat(dc, null, new Pen(new SolidColorBrush(color), area.Height * 0.0035), center, radius * 0.62, flat * 0.62, area);
    }

    // Cakram gelap bertepi dengan tiga titik yang berputar saat muncul.
    private static void Disc(DrawingContext dc, Color color, Point center, double radius, Rect area, double grow)
    {
        var flat = radius * 0.4;
        var stroke = area.Height * 0.006;
        Flat(dc, Fill(Colors.Black, 80), null, center + new Vector(0, stroke), radius * 1.12, flat * 1.12, area);
        Flat(dc, Fill(Colors.Black, 160), new Pen(new SolidColorBrush(color), stroke), center, radius, flat, area);
        Flat(dc, null, new Pen(Fill(color, 130), stroke * 0.4), center, radius * 0.74, flat * 0.74, area);
        var ring = _pitch?.Circle(Normalize(center, area), radius / area.Width);
        for (var i = 0; i < 3; i++)
        {
            var angle = (90 + i * 120 + (1 - grow) * 240) * Math.PI / 180;
            var at = ring is null
                ? center + new Vector(Math.Cos(angle) * radius, Math.Sin(angle) * flat)
                : Map(ring[(int)(angle / Math.Tau * ring.Count) % ring.Count], area);
            dc.DrawEllipse(new SolidColorBrush(color), null, at, radius * 0.14, flat * 0.16);
        }
    }

    // Sorot cahaya dari atas frame ke pemain, dengan cincin ganda di kakinya.
    private static void Beam(DrawingContext dc, Color color, Point feet, double radius, Rect area, double grow)
    {
        var flat = radius * 0.4;
        var bottom = area.Top + (feet.Y - area.Top) * grow;
        var light = new LinearGradientBrush(
            Color.FromArgb(25, 255, 255, 255), Color.FromArgb(125, 255, 255, 255), 90);
        dc.DrawRectangle(light, null, new Rect(feet.X - radius, area.Top, radius * 2, Math.Max(0, bottom - area.Top)));
        var stripe = new Pen(new LinearGradientBrush(
            Color.FromArgb(30, color.R, color.G, color.B), Color.FromArgb(120, color.R, color.G, color.B), 90),
            area.Height * 0.003);
        for (var i = 0; i <= 6; i++)
        {
            var x = feet.X - radius + radius * i / 3;
            dc.DrawLine(stripe, new Point(x, area.Top), new Point(x, bottom));
        }
        Flat(dc, null, new Pen(Brushes.White, area.Height * 0.007), feet, radius * grow, flat * grow, area);
        Flat(dc, null, new Pen(Fill(Colors.White, 200), area.Height * 0.003), feet, radius * 1.25 * grow, flat * 1.25 * grow, area);
    }

    // Panah tebal melebar dengan bayangan, seperti dicat di lapangan.
    private static void BlockArrow(DrawingContext dc, Color color, Point from, Point to, double width, Rect area)
    {
        var direction = to - from;
        if (direction.Length < 1) return;
        var head = Math.Min(width * 6, direction.Length * 0.5);
        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        var neck = to - direction * head;
        List<Point> outline =
        [
            from + normal * width * 0.7, neck + normal * width * 1.4, neck + normal * head * 0.55, to,
            neck - normal * head * 0.55, neck - normal * width * 1.4, from - normal * width * 0.7
        ];
        var shadow = new Vector(0, area.Height * 0.009);
        dc.DrawGeometry(Fill(Colors.Black, 110), null, Path_(outline.Select(p => p + shadow).ToList(), closed: true));
        dc.DrawGeometry(new SolidColorBrush(color), new Pen(Fill(Colors.White, 90), area.Height * 0.0015),
            Path_(outline, closed: true));
    }

    // Bidang antar pemain: blok warna bergaris gelap, atau arsiran bergaris putih.
    private static void Zone(DrawingContext dc, Color color, List<Point> points, double width, Rect area,
        double grow, bool striped)
    {
        var edge = striped ? Brushes.White : Fill(Color.FromRgb(17, 17, 17), 255);
        if (points.Count > 2)
        {
            var shape = Path_(points, closed: true);
            dc.PushOpacity(grow);
            dc.DrawGeometry(Fill(color, striped ? (byte)35 : (byte)165), null, shape);
            if (striped)
            {
                dc.PushClip(shape);
                var bounds = shape.Bounds;
                var stripe = new Pen(Fill(color, 120), area.Height * 0.006);
                var gap = area.Height * 0.02;
                for (var x = bounds.Left - bounds.Height; x < bounds.Right; x += gap)
                    dc.DrawLine(stripe, new Point(x, bounds.Bottom), new Point(x + bounds.Height, bounds.Top));
                dc.Pop();
            }
            dc.Pop();
        }
        if (points.Count > 1)
        {
            var path = points.Count > 2 ? [.. points, points[0]] : points;
            dc.DrawGeometry(null, Rounded(edge, width * 1.2), Path_(Partial(path, grow), closed: false));
        }
        var marker = striped ? Color.FromRgb(255, 255, 255) : Color.FromRgb(59, 130, 246);
        foreach (var point in points)
            Marker(dc, marker, point, area.Height * 0.03 * grow, area);
    }

    // Tulisan yang rebah di lapangan, sepanjang garis yang ditarik.
    private static void GroundText(DrawingContext dc, Color color, Shape shape, Point from, Point to, Rect area,
        double grow)
    {
        var direction = to - from;
        if (direction.Length < area.Height * 0.05) direction = new Vector(area.Height * 0.4, 0);
        // Selalu terbaca dari kiri ke kanan.
        if (direction.X < 0) (from, direction) = (from + direction, -direction);
        var length = direction.Length;
        direction.Normalize();
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        FormattedText Text(double size) => new(shape.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, size, new SolidColorBrush(color), 1.0);
        var probe = Text(100);
        var text = Text(Math.Clamp(100 * length / Math.Max(1, probe.Width), area.Height * 0.02, area.Height * 0.16));

        if (PitchText(dc, text, color, from, from + direction * length, area, grow)) return;

        dc.PushOpacity(grow);
        dc.PushTransform(new MatrixTransform(direction.X, direction.Y, -0.32, 0.68, from.X, from.Y));
        dc.DrawText(text, new Point(0, -text.Baseline));
        dc.Pop();
        dc.Pop();
    }

    // Bentuk huruf dipetakan titik demi titik ke bidang lapangan.
    private static bool PitchText(DrawingContext dc, FormattedText text, Color color, Point from, Point to, Rect area,
        double grow)
    {
        if (_pitch is not { } pitch || pitch.ToWorld(Normalize(from, area)) is not { } a ||
            pitch.ToWorld(Normalize(to, area)) is not { } b) return false;
        var (ux, uy) = (b.X - a.X, b.Y - a.Y);
        var length = Math.Sqrt(ux * ux + uy * uy);
        if (length < 0.5) return false;
        (ux, uy) = (ux / length, uy / length);
        // "Bawah" huruf mengarah ke kamera, yaitu ke bawah layar.
        var (nx, ny) = (-uy, ux);
        if (pitch.ToImage(new(a.X + nx, a.Y + ny)) is not { } below || below.Y < Normalize(from, area).Y)
            (nx, ny) = (-nx, -ny);
        var scale = length / Math.Max(1, text.Width);

        var flat = text.BuildGeometry(new Point(0, -text.Baseline)).GetFlattenedPathGeometry();
        var mapped = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var path = mapped.Open())
        {
            foreach (var figure in flat.Figures)
            {
                var points = new List<Point> { figure.StartPoint };
                foreach (var segment in figure.Segments)
                    if (segment is PolyLineSegment many) points.AddRange(many.Points);
                    else if (segment is LineSegment one) points.Add(one.Point);
                var ground = new List<Point>(points.Count);
                foreach (var p in points)
                {
                    // Sedikit ditinggikan agar tetap terbaca walau rebah.
                    var (x, y) = (p.X * scale, p.Y * scale * 1.5);
                    if (pitch.ToImage(new(a.X + ux * x + nx * y, a.Y + uy * x + ny * y)) is not { } image) return false;
                    ground.Add(Map(image, area));
                }
                if (ground.Count < 2) continue;
                path.BeginFigure(ground[0], true, true);
                path.PolyLineTo(ground.Skip(1).ToList(), true, false);
            }
        }
        dc.PushOpacity(grow);
        dc.DrawGeometry(new SolidColorBrush(color), null, mapped);
        dc.Pop();
        return true;
    }

    // Keterangan di atas layar: kotak gelap dengan teks, berpusat di titiknya.
    private static void Caption(DrawingContext dc, Color color, Shape shape, Point center, Rect area)
    {
        var text = new FormattedText(shape.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            area.Height * (0.026 + 0.006 * shape.Size), new SolidColorBrush(color), 1.0);
        var pad = area.Height * 0.016;
        var box = new Rect(center.X - text.Width / 2 - pad * 1.4, center.Y - text.Height / 2 - pad * 0.6,
            text.Width + pad * 2.8, text.Height + pad * 1.2);
        dc.DrawRoundedRectangle(Fill(Colors.Black, 190), null, box, pad * 0.4, pad * 0.4);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    // Zona beberapa pemain: bidang tembus pandang, garis putih, dan cakram bertepi putus-putus.
    private static void Unit(DrawingContext dc, Color color, List<Point> points, double width, Rect area, double grow)
    {
        if (points.Count > 2)
        {
            dc.PushOpacity(grow);
            dc.DrawGeometry(Fill(Color.FromRgb(20, 45, 30), 120), null, Path_(points, closed: true));
            dc.Pop();
        }
        if (points.Count > 1)
        {
            var path = points.Count > 2 ? [.. points, points[0]] : points;
            dc.DrawGeometry(null, Rounded(Brushes.White, width * 1.2), Path_(Partial(path, grow), closed: false));
        }
        var radius = area.Height * 0.033 * grow;
        foreach (var point in points)
        {
            Flat(dc, Fill(Colors.Black, 90), null, point + new Vector(0, area.Height * 0.008), radius, radius * 0.45, area);
            Flat(dc, Fill(Colors.Black, 230), new Pen(new SolidColorBrush(color), area.Height * 0.009)
            {
                DashStyle = new DashStyle([2.6, 0.9], 0)
            }, point, radius, radius * 0.45, area);
        }
    }

    private static void Ring(DrawingContext dc, Color color, Point center, double radius, Rect area)
    {
        var flat = radius * 0.38;
        var glow = new RadialGradientBrush(Color.FromArgb(170, color.R, color.G, color.B),
            Color.FromArgb(0, color.R, color.G, color.B));
        Flat(dc, glow, null, center, radius * 1.7, flat * 2.2, area);
        Flat(dc, Fill(color, 245), null, center, radius, flat, area);
        Flat(dc, null, new Pen(Brushes.Black, area.Height * 0.006)
        {
            DashStyle = new DashStyle([3.2, 1.4], 0)
        }, center, radius, flat, area);
        Flat(dc, null, new Pen(new SolidColorBrush(color), area.Height * 0.003), center, radius * 1.18, flat * 1.18, area);
    }

    // Label nama: kotak hitam miring dengan penanda dan garis bawah berwarna.
    private static void Tag(DrawingContext dc, Color color, Shape shape, Point center, Rect area)
    {
        var size = area.Height * (0.022 + 0.008 * shape.Size);
        var text = new FormattedText(shape.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            size, Brushes.White, 1.0);
        var height = text.Height * 1.15;
        var slant = height * 0.3;
        var width = text.Width + height * 1.5;
        var left = center.X - width / 2;
        var top = center.Y - height / 2;
        var accent = new SolidColorBrush(color);

        dc.DrawGeometry(Brushes.Black, null, Path_(
            [new(left + slant, top), new(left + width + slant, top), new(left + width, top + height), new(left, top + height)],
            closed: true));
        dc.DrawGeometry(accent, null, Path_(
            [new(left + slant, top + height * 0.12), new(left + height * 0.66, top + height * 0.5),
                new(left + height * 0.06, top + height * 0.88)], closed: true));
        dc.DrawRectangle(accent, null, new Rect(left, top + height, width, height * 0.09));
        dc.DrawText(text, new Point(left + height * 0.95, top + (height - text.Height) / 2));
    }

    private static Point Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    private static Geometry Path_(List<Point> points, bool closed)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], closed, closed);
            path.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        return geometry;
    }

    private static void Arrow(DrawingContext dc, Pen pen, Point from, Point to, double width)
    {
        var direction = to - from;
        if (direction.Length < 1) return;
        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        var head = width * 4.5;
        var back = to - direction * head;
        dc.DrawLine(pen, from, back);
        dc.DrawGeometry(pen.Brush, null,
            Path_([to, back + normal * head * 0.55, back - normal * head * 0.55], closed: true));
    }

    private static void Lens(
        DrawingContext dc, Pen pen, BitmapSource frame, Rect area, FramePoint at, Point center, double radius)
    {
        // Bagian frame di sekitar titik, diperbesar di dalam lingkaran.
        var w = radius * 2 / LensZoom / area.Width;
        var h = radius * 2 / LensZoom / area.Height;
        var brush = new ImageBrush(frame)
        {
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(at.X - w / 2, at.Y - h / 2, w, h)
        };
        dc.DrawEllipse(Brushes.Black, null, center, radius, radius);
        dc.DrawEllipse(brush, pen, center, radius, radius);
    }
}
