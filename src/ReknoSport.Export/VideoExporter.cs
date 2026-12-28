using System.Diagnostics;
using System.Globalization;
using ReknoSport.Domain;

namespace ReknoSport.Export;

public sealed record ExportClip(PlaylistItem Item, string VideoPath)
{
    /// <summary>Gambar jadi (frame + telestrasi) per ID scene. Scene tanpa gambar di sini dilewati.</summary>
    public IReadOnlyDictionary<Guid, string> Stills { get; init; } = new Dictionary<Guid, string>();
    /// <summary>Folder frame animasi masuk (f00000.png, ...) per ID scene, diputar di awal frame beku.</summary>
    public IReadOnlyDictionary<Guid, string> Intros { get; init; } = new Dictionary<Guid, string>();
    /// <summary>Folder lapisan transparan f00000.png, ... per ID scene yang mengikuti pemain.</summary>
    public IReadOnlyDictionary<Guid, string> Layers { get; init; } = new Dictionary<Guid, string>();
}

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

    /// <summary>Ambil satu frame sebagai PNG: frame pertama pada atau setelah waktu tersebut.</summary>
    public async Task GrabFrameAsync(string video, long ms, string png, CancellationToken token)
    {
        var (code, log) = await RunAsync(
        [
            "-hide_banner", "-y", "-ss", Seconds(ms), "-i", Path.GetFullPath(video),
            "-frames:v", "1", "-vf", "scale=iw*sar:ih,setsar=1", Path.GetFullPath(png)
        ], null, token);
        if (code != 0 || !File.Exists(png))
            throw new InvalidOperationException("Frame tidak bisa diambil: " +
                string.Join('\n', log.TrimEnd().Split('\n').TakeLast(3)));
    }

    /// <summary>Gambar kecil untuk strip timeline.</summary>
    public async Task ThumbnailAsync(string video, long ms, string png, int height, CancellationToken token)
    {
        var (code, _) = await RunAsync(
        [
            "-hide_banner", "-y", "-ss", Seconds(ms), "-i", Path.GetFullPath(video),
            "-frames:v", "1", "-vf", $"scale=-2:{height}", Path.GetFullPath(png)
        ], null, token);
        if (code != 0 || !File.Exists(png)) throw new InvalidOperationException("Thumbnail tidak bisa diambil.");
    }

    /// <summary>Frame berurutan mulai waktu tertentu, sebagai v00000.png, ... pada ukuran asli.</summary>
    public async Task GrabFramesAsync(string video, long ms, int count, string folder, CancellationToken token)
    {
        await CheckAsync(
        [
            "-hide_banner", "-y", "-ss", Seconds(ms), "-i", Path.GetFullPath(video),
            "-frames:v", count.ToString(CultureInfo.InvariantCulture),
            "-vf", $"fps={1000 / Follow.StepMs},scale=iw*sar:ih,setsar=1", "-start_number", "0",
            Path.Combine(Path.GetFullPath(folder), "v%05d.png")
        ], null, token);
    }

    public async Task<TimeSpan> DurationAsync(string video, CancellationToken token)
    {
        var (_, log) = await RunAsync(["-hide_banner", "-i", Path.GetFullPath(video)], null, token);
        var found = System.Text.RegularExpressions.Regex.Match(log, @"Duration: (\d+:\d\d:\d\d\.\d+)");
        return found.Success
            ? TimeSpan.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture)
            : throw new InvalidOperationException("Durasi video tidak terbaca.");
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
                var segments = Segments.Build(clip.Item.StartMs, clip.Item.EndMs,
                    clip.Item.Drawings.Where(d => clip.Stills.ContainsKey(d.Id))
                        .Select(d => clip.Layers.ContainsKey(d.Id) ? d : d with { FollowMs = 0 }));
                var pieces = new List<string>();
                for (var n = 0; n < segments.Count; n++)
                {
                    var piece = segments.Count == 1 ? part : Path.Combine(work, $"{i:0000}-{n:00}.mp4");
                    await CheckAsync(ClipArguments(clip, segments[n], i, hasAudio, options.Height, encoder, piece),
                        work, token);
                    pieces.Add(piece);
                }
                if (pieces.Count > 1) await ConcatAsync(pieces, $"{i:0000}.txt-list", part, work, token);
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

    private Task ConcatAsync(
        IEnumerable<string> parts, string listName, string output, string work, CancellationToken token)
    {
        File.WriteAllLines(Path.Combine(work, listName), parts.Select(p => $"file '{Path.GetFileName(p)}'"));
        return CheckAsync(
            ["-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", listName, "-c", "copy", output], work, token);
    }

    private List<string> ClipArguments(
        ExportClip clip, Segment segment, int index, bool hasAudio, int height, string encoder, string output)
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

        var length = Seconds(segment.EndMs - segment.StartMs);
        var still = segment.Scene is null || segment.Follow ? null : clip.Stills[segment.Scene.Id];
        var layer = segment.Follow ? clip.Layers[segment.Scene!.Id] : null;
        var arguments = new List<string> { "-hide_banner", "-y" };
        var intro = still is null ? null : clip.Intros.GetValueOrDefault(segment.Scene!.Id);
        if (still is null)
            arguments.AddRange(["-ss", Seconds(segment.StartMs), "-t", length, "-i", clip.VideoPath]);
        else
        {
            if (intro is null)
                arguments.AddRange(["-loop", "1", "-framerate", "30", "-t", length, "-i", still]);
            else
            {
                // Animasi masuk, lalu frame terakhirnya ditahan.
                arguments.AddRange(["-framerate", (1000 / Follow.StepMs).ToString(CultureInfo.InvariantCulture),
                    "-i", Path.Combine(intro, "f%05d.png")]);
                filter = $"tpad=stop_mode=clone:stop_duration={length},{filter}";
            }
            hasAudio = false; // frame beku tanpa suara
        }
        if (layer is not null)
            arguments.AddRange(["-framerate", (1000 / Follow.StepMs).ToString(CultureInfo.InvariantCulture),
                "-i", Path.Combine(layer, "f%05d.png")]);
        if (!hasAudio) arguments.AddRange(["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]);
        // Lapisan dibuat pada ukuran frame asli, jadi ditumpuk sebelum diskalakan.
        arguments.AddRange(layer is null
            ? ["-map", "0:v:0", "-vf", filter]
            : ["-filter_complex", $"[0:v]scale=iw*sar:ih,setsar=1[b];[b][1:v]overlay=eof_action=repeat,{filter}[v]",
                "-map", "[v]"]);
        arguments.AddRange(
        [
            "-map", hasAudio ? "0:a:0" : layer is null ? "1:a:0" : "2:a:0",
            "-c:v", encoder, "-b:v", height >= 2160 ? "35M" : height >= 1080 ? "8M" : "4M",
            "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "160k",
            "-shortest", "-t", length, output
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
            var merged = Unique(Path.Combine(options.OutputFolder, SafeName(options.Name) + ".mp4"));
            await ConcatAsync(parts, "list.txt", merged, work, token);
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

    /// <summary>Video contoh: lapangan hijau dengan titik-titik bergerak, untuk mencoba aplikasi.</summary>
    public async Task MakeSampleAsync(string output, int seconds, CancellationToken token)
    {
        var encoder = Encoder ??= await FindEncoderAsync(token);
        var inputs = new List<string>
        {
            "-hide_banner", "-y",
            "-f", "lavfi", "-i", $"color=c=0x2e7d4f:s=1280x720:r=25:d={seconds}",
            "-f", "lavfi", "-i", $"sine=frequency=220:r=48000:d={seconds}"
        };
        var filter = new List<string>
        {
            "[0:v]drawbox=x=40:y=40:w=1200:h=640:color=white:t=4," +
            "drawbox=x=638:y=40:w=4:h=640:color=white:t=fill[v0]"
        };
        for (var i = 0; i < 11; i++)
        {
            var color = i == 10 ? "white" : i % 2 == 0 ? "0x1d4ed8" : "0xdc2626";
            var size = i == 10 ? 14 : 28;
            inputs.AddRange(["-f", "lavfi", "-i", $"color=c={color}:s={size}x{size}:r=25:d={seconds}"]);
            filter.Add(FormattableString.Invariant(
                $"[v{i}][{i + 2}:v]overlay=x='{120 + i * 95}+90*sin(t*{0.2 + i * 0.03:0.00}+{i})'") +
                FormattableString.Invariant(
                $":y='{360 - size / 2}+{80 + i * 18}*cos(t*{0.15 + i * 0.02:0.00}+{i * 2})'[v{i + 1}]"));
        }
        inputs.AddRange(
        [
            "-filter_complex", string.Join(';', filter),
            "-map", "[v11]", "-map", "1:a", "-pix_fmt", "yuv420p", "-c:v", encoder, "-b:v", "3M",
            "-c:a", "aac", "-t", seconds.ToString(CultureInfo.InvariantCulture), Path.GetFullPath(output)
        ]);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        await CheckAsync(inputs, Path.GetTempPath(), token);
    }

    /// <summary>Posisi kaki pemain 0-9 di video contoh (dinormalisasi), sama dengan rumus di atas.</summary>
    public static FramePoint SampleFeet(int player, double seconds)
    {
        var x = 120 + player * 95 + 90 * Math.Sin(seconds * (0.2 + player * 0.03) + player) + 14;
        var y = 346 + (80 + player * 18) * Math.Cos(seconds * (0.15 + player * 0.02) + player * 2) + 28;
        return new(x / 1280, y / 720);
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
