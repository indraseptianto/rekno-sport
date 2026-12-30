using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReknoSport.App;

/// <summary>Slide judul untuk video presentasi, digambar pada 1920x1080.</summary>
internal static class SlideRenderer
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const double Left = 160;

    /// <param name="mark">Nomor klip; kosong untuk slide pembuka.</param>
    public static void Save(string path, string title, string detail, string note = "", string mark = "")
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var ink = Brush("#EDEFF2");
            var muted = Brush("#99A1AC");
            var accent = Brush("#FFC53D");
            dc.DrawRectangle(Brush("#141619"), null, new Rect(0, 0, Width, Height));

            var heading = Text(title, "Bahnschrift, Segoe UI", FontWeights.Bold, 96, ink, 3);
            var sub = Text(detail, "Segoe UI", FontWeights.Normal, 46, muted, 2);
            var body = Text(note, "Segoe UI", FontWeights.Normal, 42, ink, 5);
            var number = Text(mark, "Bahnschrift, Segoe UI", FontWeights.Bold, 56, accent, 1);

            double Gap(FormattedText text, double gap) => text.Text.Length == 0 ? 0 : text.Height + gap;
            var total = Gap(number, 16) + heading.Height + Gap(sub, 0) + (note.Length == 0 ? 0 : body.Height + 48);
            var y = (Height - total) / 2;
            dc.DrawRectangle(accent, null, new Rect(Left - 48, y, 10, total));

            if (mark.Length > 0)
            {
                dc.DrawText(number, new Point(Left, y));
                y += number.Height + 16;
            }
            dc.DrawText(heading, new Point(Left, y));
            y += heading.Height;
            if (detail.Length > 0)
            {
                dc.DrawText(sub, new Point(Left, y));
                y += sub.Height;
            }
            if (note.Length > 0) dc.DrawText(body, new Point(Left, y + 48));
        }
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        DrawingRenderer.SavePng(bitmap, path);
    }

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    private static FormattedText Text(
        string value, string family, FontWeight weight, double size, Brush brush, int lines) =>
        new(value, CultureInfo.GetCultureInfo("id-ID"), FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family), FontStyles.Normal, weight, FontStretches.Normal),
            size, brush, 1.0)
        {
            MaxTextWidth = Width - Left * 2, MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis
        };
}
