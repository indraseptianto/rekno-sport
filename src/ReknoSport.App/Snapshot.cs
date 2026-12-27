using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReknoSport.App;

internal static class Snapshot
{
    public static void Save(FrameworkElement element, Brush? background, string path)
    {
        var margin = element.Margin;
        var width = (int)Math.Ceiling(element.ActualWidth + margin.Left + margin.Right);
        var height = (int)Math.Ceiling(element.ActualHeight + margin.Top + margin.Bottom);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(background ?? Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(element), null,
                new Rect(margin.Left, margin.Top, element.ActualWidth, element.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
