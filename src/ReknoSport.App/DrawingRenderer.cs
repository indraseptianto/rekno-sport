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
    public static void Draw(DrawingContext dc, IReadOnlyList<Shape> shapes, BitmapSource? frame, Rect area,
        IReadOnlyList<Trail>? trails = null)
    {
        dc.PushClip(new RectangleGeometry(area));
        if (frame is not null) dc.DrawImage(frame, area);
        Spotlights(dc, shapes, area);
        foreach (var trail in trails ?? []) DrawTrail(dc, trail, area);
        foreach (var shape in shapes) DrawShape(dc, shape, frame, area);
        dc.Pop();
    }

    /// <summary>Frame beserta gambarnya pada ukuran asli frame.</summary>
    public static BitmapSource Compose(BitmapSource frame, IReadOnlyList<Shape> shapes)
    {
        var area = new Rect(0, 0, frame.PixelWidth, frame.PixelHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) Draw(dc, shapes, frame, area);
        var bitmap = new RenderTargetBitmap(frame.PixelWidth, frame.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Lapisan transparan berisi gambar saja, untuk ditumpuk ke video saat ekspor.</summary>
    public static BitmapSource Layer(int width, int height, IReadOnlyList<Shape> shapes, IReadOnlyList<Trail> trails)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) Draw(dc, shapes, null, new Rect(0, 0, width, height), trails);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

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

    private static void DrawShape(DrawingContext dc, Shape shape, BitmapSource? frame, Rect area)
    {
        if (shape.Points.Count == 0) return;
        var color = ColorOf(shape);
        var width = area.Height * 0.004 * shape.Size;
        var pen = new Pen(new SolidColorBrush(color), width)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };
        var points = shape.Points.Select(p => Map(p, area)).ToList();
        var first = points[0];
        var last = points[^1];

        switch (shape.Kind)
        {
            case ShapeKind.Line:
            case ShapeKind.Free:
                dc.DrawGeometry(null, pen, Path_(points, closed: false));
                break;
            case ShapeKind.Arrow:
                Arrow(dc, pen, first, last, width);
                break;
            case ShapeKind.Circle:
                var box = new Rect(first, last);
                dc.DrawEllipse(null, pen, Center(box), box.Width / 2, box.Height / 2);
                break;
            case ShapeKind.Highlight:
                // Cincin di kaki pemain: pusat di titik pertama.
                Ring(dc, color, first, Math.Max((last - first).Length, area.Height * 0.03), area);
                break;
            case ShapeKind.Area:
                dc.DrawGeometry(Fill(color, 60), pen, Path_(points, closed: true));
                break;
            case ShapeKind.Formation:
                // Garis penghubung bertepi hitam, lalu cincin di tiap pemain.
                if (points.Count > 1)
                {
                    var link = Path_(points, closed: false);
                    var edge = new Pen(Brushes.Black, width * 2)
                    {
                        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                    };
                    dc.DrawGeometry(null, edge, link);
                    dc.DrawGeometry(null, new Pen(pen.Brush, width * 1.2)
                    {
                        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                    }, link);
                }
                foreach (var point in points) Ring(dc, color, point, area.Height * (0.032 + 0.007 * shape.Size), area);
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

    private static void Ring(DrawingContext dc, Color color, Point center, double radius, Rect area)
    {
        var flat = radius * 0.38;
        var glow = new RadialGradientBrush(Color.FromArgb(170, color.R, color.G, color.B),
            Color.FromArgb(0, color.R, color.G, color.B));
        dc.DrawEllipse(glow, null, center, radius * 1.7, flat * 2.2);
        dc.DrawEllipse(Fill(color, 245), null, center, radius, flat);
        dc.DrawEllipse(null, new Pen(Brushes.Black, area.Height * 0.006)
        {
            DashStyle = new DashStyle([3.2, 1.4], 0)
        }, center, radius, flat);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(color), area.Height * 0.003), center, radius * 1.18, flat * 1.18);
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
