using System.IO;
using System.Windows.Media;

namespace ReknoSport.App;

/// <summary>Gambar kecil sepanjang video untuk timeline, diambil bertahap di latar.</summary>
internal static class Filmstrip
{
    public static async Task LoadAsync(
        string video, long durationMs, Action<IReadOnlyList<(long, ImageSource)>> update, CancellationToken token)
    {
        var path = Ffmpeg.Find();
        if (path.Length == 0 || durationMs <= 0) return;
        var exporter = Ffmpeg.Exporter(path);
        var folder = Ffmpeg.TempFolder();
        var images = new List<(long, ImageSource)>();
        // Sekitar satu gambar per 10 detik, antara 12 dan 120.
        var count = (int)Math.Clamp(durationMs / 10_000, 12, 120);
        try
        {
            Directory.CreateDirectory(folder);
            for (var i = 0; i < count; i++)
            {
                var ms = durationMs * i / count;
                var png = Path.Combine(folder, $"{i}.png");
                await exporter.ThumbnailAsync(video, ms, png, 76, token);
                images.Add((ms, DrawingRenderer.Load(png)));
                if (i % 8 == 7 || i == count - 1) update(images.ToList());
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // Strip hanya pelengkap; kegagalannya tidak mengganggu tagging.
            App.Log(ex);
            update(images.ToList());
        }
        finally
        {
            Ffmpeg.TryDelete(folder);
        }
    }
}
