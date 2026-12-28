using System.IO;
using System.Windows.Media.Imaging;
using ReknoSport.Domain;
using ReknoSport.Export;

namespace ReknoSport.App;

/// <summary>Lokasi ffmpeg.exe dan penyiapan gambar beku.</summary>
internal static class Ffmpeg
{
    private static string SettingsFile => Path.Combine(App.DataFolder, "ffmpeg.txt");

    /// <summary>Pilihan pengguna, lalu yang dibundel bersama aplikasi, lalu PATH. Kosong bila tidak ada.</summary>
    public static string Find()
    {
        var candidates = new List<string?>
        {
            File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile).Trim() : null,
            Environment.GetEnvironmentVariable("REKNO_FFMPEG"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe")
        };
        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            // Hanya folder dengan path penuh.
            .Where(Path.IsPathFullyQualified)
            .Select(folder => Path.Combine(folder, "ffmpeg.exe")));
        return candidates.FirstOrDefault(c => c is not null && File.Exists(c)) ?? "";
    }

    public static void Remember(string path)
    {
        Directory.CreateDirectory(App.DataFolder);
        File.WriteAllText(SettingsFile, path);
    }

    public static VideoExporter Exporter(string path) =>
        new(path, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"));

    public const string Missing = "FFmpeg tidak ditemukan. Pakai paket unduhan Rekno Sport, atau pilih ffmpeg.exe di layar Ekspor video.";

    /// <summary>Membuat gambar jadi untuk setiap frame beku pada klip. Dipanggil dari thread UI.</summary>
    public static async Task<List<ExportClip>> PrepareStillsAsync(
        IReadOnlyList<ExportClip> clips, string folder, CancellationToken token = default, bool layers = true)
    {
        if (clips.All(c => c.Item.Drawings.Count == 0)) return [.. clips];
        var path = Find();
        if (path.Length == 0) throw new InvalidOperationException(Missing);
        var exporter = Exporter(path);
        Directory.CreateDirectory(folder);
        var result = new List<ExportClip>();
        foreach (var clip in clips)
        {
            var stills = new Dictionary<Guid, string>();
            var intros = new Dictionary<Guid, string>();
            var moving = new Dictionary<Guid, string>();
            foreach (var scene in clip.Item.Drawings)
            {
                var name = Path.Combine(folder, $"{Guid.NewGuid():N}");
                await exporter.GrabFrameAsync(clip.VideoPath, scene.TimeMs, name + "-frame.png", token);
                var frame = DrawingRenderer.Load(name + "-frame.png");
                var composed = DrawingRenderer.Compose(
                    frame, scene.Shapes, scene.BehindPlayers, 1, scene.Pitch);
                DrawingRenderer.SavePng(composed, name + ".png");
                stills[scene.Id] = name + ".png";

                if (scene.Animate)
                {
                    var intro = Directory.CreateDirectory(name + "-masuk").FullName;
                    var count = (int)(Math.Min(IntroMs, scene.FreezeMs) / Follow.StepMs);
                    for (var i = 0; i < count; i++)
                    {
                        DrawingRenderer.SavePng(
                            DrawingRenderer.Compose(
                                frame, scene.Shapes, scene.BehindPlayers, (i + 1.0) / count, scene.Pitch),
                            Path.Combine(intro, $"f{i:00000}.png"));
                        await Pause(token);
                    }
                    intros[scene.Id] = intro;
                }

                if (!layers || !scene.Follows) continue;
                var follow = Directory.CreateDirectory(name + "-ikut").FullName;
                var steps = (int)(scene.FollowMs / Follow.StepMs) + 1;
                if (scene.BehindPlayers)
                    await exporter.GrabFramesAsync(clip.VideoPath, scene.TimeMs, steps, follow, token);
                BitmapSource? key = null;
                for (var i = 0; i < steps; i++)
                {
                    var offset = i * Follow.StepMs;
                    // Video bisa habis lebih dulu; frame terakhir dipakai terus.
                    var video = Path.Combine(follow, $"v{i:00000}.png");
                    if (scene.BehindPlayers && File.Exists(video)) key = DrawingRenderer.Load(video);
                    var layer = DrawingRenderer.Layer(frame.PixelWidth, frame.PixelHeight,
                        Follow.At(scene, offset), Follow.Trails(scene, offset), key,
                        Follow.PitchAt(scene, offset), Follow.Speeds(scene, offset));
                    DrawingRenderer.SavePng(layer, Path.Combine(follow, $"f{i:00000}.png"));
                    await Pause(token);
                }
                moving[scene.Id] = follow;
            }
            result.Add(clip with { Stills = stills, Intros = intros, Layers = moving });
        }
        return result;
    }

    public const long IntroMs = 800;

    // Beri jeda agar tampilan tetap merespons.
    private static async Task Pause(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
    }

    public static string TempFolder() => Path.Combine(Path.GetTempPath(), "rekno-gambar", $"{Guid.NewGuid():N}");

    public static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { /* dibersihkan Windows nanti */ }
    }
}
