using System.IO;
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
        IReadOnlyList<ExportClip> clips, string folder, CancellationToken token = default)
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
            foreach (var scene in clip.Item.Drawings)
            {
                var name = Path.Combine(folder, $"{Guid.NewGuid():N}");
                await exporter.GrabFrameAsync(clip.VideoPath, scene.TimeMs, name + "-frame.png", token);
                var composed = DrawingRenderer.Compose(DrawingRenderer.Load(name + "-frame.png"), scene.Shapes);
                DrawingRenderer.SavePng(composed, name + ".png");
                stills[scene.Id] = name + ".png";
            }
            result.Add(clip with { Stills = stills });
        }
        return result;
    }

    public static string TempFolder() => Path.Combine(Path.GetTempPath(), "rekno-gambar", $"{Guid.NewGuid():N}");

    public static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { /* dibersihkan Windows nanti */ }
    }
}
