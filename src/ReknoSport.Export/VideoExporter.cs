using System.Diagnostics;
using System.Globalization;
using ReknoSport.Domain;

namespace ReknoSport.Export;

public sealed record ExportClip(PlaylistItem Item, string VideoPath);

public sealed record ExportOptions
{
    public required string OutputFolder { get; init; }
    public string Name { get; init; } = "ekspor";
    public int Height { get; init; } = 720;
    /// <summary>Satu file gabungan; bila false, satu file per klip.</summary>
    public bool Merge { get; init; } = true;
    public bool FoldersByPlayer { get; init; }
    public bool FoldersByCode { get; init; }
    public bool ShowCode { get; init; } = true;
    public bool ShowPlayers { get; init; } = true;
    public bool ShowMinute { get; init; } = true;
    public bool ShowNote { get; init; }
}

/// <summary>Ekspor H.264 lewat ffmpeg.exe (PRD EXP-01..03). Tanpa libx264.</summary>
public sealed class VideoExporter(string ffmpeg, string fontFile)
{
    public static readonly string[] Encoders = ["h264_nvenc", "h264_qsv", "h264_amf", "h264_mf"];

    public string? Encoder { get; set; }

    public async Task<string> FindEncoderAsync(CancellationToken token)
    {
        foreach (var encoder in Encoders)
        {
            var (code, _) = await RunAsync(
            [
                "-hide_banner", "-f", "lavfi", "-i", "color=c=black:s=640x360:d=0.2",
                "-pix_fmt", "yuv420p", "-c:v", encoder, "-f", "null", "-"
            ], null, token);
            if (code == 0) return encoder;
        }
        throw new InvalidOperationException("Tidak ada encoder H.264 yang berfungsi di PC ini.");
    }

    public static string Overlay(PlaylistItem item, ExportOptions options)
    {
        var parts = new List<string>();
        if (options.ShowMinute && item.Minute is { } minute) parts.Add($"{minute}'");
        if (options.ShowCode && item.Title.Length > 0) parts.Add(item.Title);
        if (options.ShowPlayers && item.Players.Length > 0) parts.Add(item.Players);
        var lines = new List<string> { string.Join("  |  ", parts) };
        if (options.ShowNote && item.Note.Length > 0) lines.Add(item.Note);
        return string.Join('\n', lines.Where(l => l.Length > 0));
    }

    /// <summary>Nama file yang aman di Windows.</summary>
    public static string SafeName(string name)
    {
        var clean = new string(name.Select(c => c < 32 || "<>:\"/\\|?*".Contains(c) ? '_' : c).ToArray())
            .Trim().TrimEnd('.');
        if (clean.Length > 80) clean = clean[..80].TrimEnd(' ', '.');
        return clean.Length == 0 ? "klip" : clean;
    }

    public async Task<List<string>> ExportAsync(
        IReadOnlyList<ExportClip> clips, ExportOptions options,
        IProgress<(int Done, int Total)>? progress, CancellationToken token)
    {
        if (clips.Count == 0) throw new InvalidOperationException("Tidak ada klip.");
        foreach (var clip in clips)
            if (!File.Exists(clip.VideoPath)) throw new FileNotFoundException("Video tidak ditemukan.", clip.VideoPath);

        var encoder = Encoder ??= await FindEncoderAsync(token);
        var work = Directory.CreateTempSubdirectory("rekno-export").FullName;
        try
        {
            var audio = new Dictionary<string, bool>();
            var parts = new List<string>();
            for (var i = 0; i < clips.Count; i++)
            {
                var clip = clips[i];
                if (!audio.TryGetValue(clip.VideoPath, out var hasAudio))
                {
                    var (_, log) = await RunAsync(["-hide_banner", "-i", clip.VideoPath], null, token);
                    audio[clip.VideoPath] = hasAudio = log.Contains("Audio:");
                }
                File.WriteAllText(Path.Combine(work, $"{i}.txt"), Overlay(clip.Item, options));
                var part = Path.Combine(work, $"{i:0000}.mp4");
                await CheckAsync(ClipArguments(clip, i, hasAudio, options.Height, encoder, part), work, token);
                parts.Add(part);
                progress?.Report((i + 1, clips.Count));
            }
            return await PublishAsync(clips, parts, options, work, token);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { /* sisa file sementara tidak menggagalkan ekspor */ }
        }
    }

    private List<string> ClipArguments(
        ExportClip clip, int index, bool hasAudio, int height, string encoder, string output)
    {
        var width = height * 16 / 9;
        // Teks dan font dibaca dari file di folder kerja, sehingga tidak perlu escaping path Windows.
        var filter =
            $"scale={width}:{height}:force_original_aspect_ratio=decrease," +
            $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30,format=yuv420p";
        var work = Path.GetDirectoryName(output)!;
        if (new FileInfo(Path.Combine(work, $"{index}.txt")).Length > 0)
        {
            File.Copy(fontFile, Path.Combine(work, "font.ttf"), overwrite: true);
            filter += $",drawtext=fontfile=font.ttf:textfile={index}.txt:expansion=none:fontcolor=white:" +
                      $"fontsize={height / 28}:box=1:boxcolor=black@0.6:boxborderw=8:x=20:y=h-th-24";
        }

        var arguments = new List<string>
        {
            "-hide_banner", "-y",
            "-ss", Seconds(clip.Item.StartMs), "-t", Seconds(clip.Item.EndMs - clip.Item.StartMs),
            "-i", clip.VideoPath
        };
        if (!hasAudio) arguments.AddRange(["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]);
        arguments.AddRange(
        [
            "-map", "0:v:0", "-map", hasAudio ? "0:a:0" : "1:a:0", "-vf", filter,
            "-c:v", encoder, "-b:v", height >= 1080 ? "8M" : "4M",
            "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "160k",
            "-shortest", output
        ]);
        return arguments;
    }

    private async Task<List<string>> PublishAsync(
        IReadOnlyList<ExportClip> clips, List<string> parts, ExportOptions options,
        string work, CancellationToken token)
    {
        Directory.CreateDirectory(options.OutputFolder);
        var outputs = new List<string>();
        if (options.Merge)
        {
            File.WriteAllLines(Path.Combine(work, "list.txt"), parts.Select(p => $"file '{Path.GetFileName(p)}'"));
            var merged = Unique(Path.Combine(options.OutputFolder, SafeName(options.Name) + ".mp4"));
            await CheckAsync(["-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", "list.txt", "-c", "copy", merged],
                work, token);
            outputs.Add(merged);
        }

        for (var i = 0; i < clips.Count; i++)
        {
            var item = clips[i].Item;
            var file = SafeName($"{i + 1:000} {item.Title}") + ".mp4";
            var folders = new List<string>();
            if (!options.Merge) folders.Add(options.OutputFolder);
            if (options.FoldersByCode)
                folders.Add(Path.Combine(options.OutputFolder, "per kode", SafeName(item.Code)));
            if (options.FoldersByPlayer)
                folders.AddRange(item.Players.Split(", ", StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => Path.Combine(options.OutputFolder, "per pemain", SafeName(p))));
            foreach (var folder in folders)
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(folder);
                var target = Unique(Path.Combine(folder, file));
                File.Copy(parts[i], target);
                outputs.Add(target);
            }
        }
        return outputs;
    }

    // Tidak menimpa file yang sudah ada.
    private static string Unique(string path)
    {
        var result = path;
        for (var i = 2; File.Exists(result); i++)
            result = Path.Combine(Path.GetDirectoryName(path)!,
                $"{Path.GetFileNameWithoutExtension(path)} ({i}){Path.GetExtension(path)}");
        return result;
    }

    private static string Seconds(long ms) => (ms / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);

    private async Task CheckAsync(IReadOnlyList<string> arguments, string work, CancellationToken token)
    {
        var (code, log) = await RunAsync(arguments, work, token);
        if (code != 0)
            throw new InvalidOperationException("FFmpeg gagal: " + string.Join('\n', log.TrimEnd().Split('\n').TakeLast(6)));
    }

    private async Task<(int Code, string Log)> RunAsync(
        IReadOnlyList<string> arguments, string? work, CancellationToken token)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = work ?? Path.GetTempPath()
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg tidak bisa dijalankan.");
        var log = process.StandardError.ReadToEndAsync(CancellationToken.None);
        // Dibunuh langsung saat dibatalkan, juga ketika aplikasi sedang ditutup.
        using var kill = token.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* sudah selesai */ }
        });
        try
        {
            await process.WaitForExitAsync(token);
        }
        catch (OperationCanceledException)
        {
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        token.ThrowIfCancellationRequested();
        return (process.ExitCode, await log);
    }
}
