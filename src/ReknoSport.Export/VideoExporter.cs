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
    /// <summary>Kecepatan putar; 0,5 = slow motion setengah. Frame beku tidak terpengaruh.</summary>
    public double Speed { get; init; } = 1;
    /// <summary>Zoom dan geser dari keyframe video.</summary>
    public VideoEdit? Zoom { get; init; }
    /// <summary>Gambar yang mengikuti pemain tidak boleh melewati akhir klip.</summary>
    public bool Clamp { get; init; }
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

/// <summary>Rekaman suara pada waktu tertentu di video hasil.</summary>
public sealed record VoiceTrack(string File, long AtMs, long LengthMs);

/// <summary>Satu klip presentasi: slide pengantar (boleh kosong), lalu potongan-potongannya.</summary>
public sealed record ReelClip(IReadOnlyList<ExportClip> Parts, string? Card)
{
    /// <summary>Waktu relatif terhadap awal potongan pertama.</summary>
    public IReadOnlyList<VoiceTrack> Voices { get; init; } = [];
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

    public const int ProxyHeight = 540;

    /// <summary>
    /// Salinan ringan untuk diputar: tinggi paling banyak 540 dan keyframe rapat agar lancar di-scrub.
    /// Waktunya sama dengan file asli; ekspor tetap memakai file asli.
    /// </summary>
    public async Task ProxyAsync(string video, string output, IProgress<int>? progress, CancellationToken token)
    {
        var encoder = Encoder ??= await FindEncoderAsync(token);
        var duration = progress is null ? TimeSpan.Zero : await DurationAsync(video, token);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        // Ditulis ke file sementara, sehingga salinan yang setengah jadi tidak pernah dipakai.
        var part = Path.GetFullPath(output) + ".part.mp4";
        try
        {
            var (code, log) = await RunAsync(
            [
                "-hide_banner", "-y", "-i", Path.GetFullPath(video), "-map", "0:v:0", "-map", "0:a:0?",
                "-vf", $"scale=iw*sar:ih,scale=-2:'min({ProxyHeight},trunc(ih/2)*2)',setsar=1,format=yuv420p",
                "-c:v", encoder, "-b:v", "2M", "-g", "15",
                "-c:a", "aac", "-b:a", "96k", "-movflags", "+faststart", part
            ], null, token, progress is null || duration <= TimeSpan.Zero ? null : line =>
            {
                var found = System.Text.RegularExpressions.Regex.Match(line, @"time=(\d+:\d\d:\d\d\.\d+)");
                if (found.Success)
                    progress.Report((int)Math.Clamp(100 * TimeSpan.Parse(found.Groups[1].Value,
                        CultureInfo.InvariantCulture) / duration, 0, 99));
            });
            if (code != 0)
                throw new InvalidOperationException("Salinan ringan gagal dibuat: " +
                    string.Join('\n', log.TrimEnd().Split('\n').TakeLast(3)));
            File.Move(part, Path.GetFullPath(output), overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }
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
            var sources = new Dictionary<string, (bool Sound, int Width, int Height)>();
            var parts = new List<string>();
            for (var i = 0; i < clips.Count; i++)
            {
                var part = Path.Combine(work, $"{i:0000}.mp4");
                await RenderClipAsync(clips[i], i, part, sources, options, encoder, work, false, false, token);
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

    private async Task RenderClipAsync(
        ExportClip clip, int i, string part, Dictionary<string, (bool Sound, int Width, int Height)> sources,
        ExportOptions options, string encoder, string work, bool fadeIn, bool fadeOut, CancellationToken token)
    {
        if (!sources.TryGetValue(clip.VideoPath, out var source))
        {
            var (_, log) = await RunAsync(["-hide_banner", "-i", clip.VideoPath], null, token);
            var size = System.Text.RegularExpressions.Regex.Match(log, @"Video:.*?, (\d{2,5})x(\d{2,5})");
            sources[clip.VideoPath] = source = (log.Contains("Audio:"),
                size.Success ? int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) : 16,
                size.Success ? int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture) : 9);
        }
        File.WriteAllText(Path.Combine(work, $"{i}.txt"), Overlay(clip.Item, options));
        var segments = Segments.Build(clip.Item.StartMs, clip.Item.EndMs,
            clip.Item.Drawings.Where(d => clip.Stills.ContainsKey(d.Id))
                .Select(d => clip.Layers.ContainsKey(d.Id) ? d : d with { FollowMs = 0 }));
        if (clip.Clamp)
            segments = segments
                .Select(s => s.Scene is null || s.Follow ? s with { EndMs = Math.Min(s.EndMs, clip.Item.EndMs) } : s)
                .Where(s => s.EndMs - s.StartMs >= 40).ToList();
        var name = Path.GetFileNameWithoutExtension(part);
        var pieces = new List<string>();
        for (var n = 0; n < segments.Count; n++)
        {
            var piece = segments.Count == 1 ? part : Path.Combine(work, $"{name}-{n:00}.mp4");
            await CheckAsync(ClipArguments(clip, segments[n], i, source, options.Height, encoder, piece,
                fadeIn && n == 0, fadeOut && n == segments.Count - 1), work, token);
            pieces.Add(piece);
        }
        if (pieces.Count > 1) await ConcatAsync(pieces, $"{name}.txt-list", part, work, token);
    }

    public const long FadeMs = 350;

    /// <summary>
    /// Video presentasi satu file (PRD EXP-05): slide pembuka, slide tiap klip, potongan klip, dengan
    /// transisi pudar dan rekaman suara. Mengembalikan path file yang dibuat.
    /// </summary>
    public async Task<string> ExportReelAsync(
        string? opening, IReadOnlyList<ReelClip> clips, ExportOptions options, long cardMs, bool fade,
        IProgress<(int Done, int Total)>? progress, CancellationToken token)
    {
        if (clips.Count == 0 || clips.Any(c => c.Parts.Count == 0))
            throw new InvalidOperationException("Tidak ada klip.");
        foreach (var part in clips.SelectMany(c => c.Parts))
            if (!File.Exists(part.VideoPath)) throw new FileNotFoundException("Video tidak ditemukan.", part.VideoPath);

        var encoder = Encoder ??= await FindEncoderAsync(token);
        var work = Directory.CreateTempSubdirectory("rekno-reel").FullName;
        try
        {
            var sources = new Dictionary<string, (bool Sound, int Width, int Height)>();
            var files = new List<string>();
            var voices = new List<VoiceTrack>();
            long position = 0;
            var number = 0;

            async Task Add(string file)
            {
                files.Add(file);
                position += (long)(await DurationAsync(file, token)).TotalMilliseconds;
            }

            async Task Card(string image)
            {
                var file = Path.Combine(work, $"slide{files.Count:0000}.mp4");
                await CheckAsync(CardArguments(image, cardMs, fade, options.Height, encoder, file), work, token);
                await Add(file);
            }

            if (opening is not null) await Card(opening);
            for (var i = 0; i < clips.Count; i++)
            {
                var clip = clips[i];
                if (clip.Card is not null) await Card(clip.Card);
                var start = position;
                for (var n = 0; n < clip.Parts.Count; n++, number++)
                {
                    var file = Path.Combine(work, $"{number:0000}.mp4");
                    await RenderClipAsync(clip.Parts[n], number, file, sources, options, encoder, work,
                        fade && n == 0, fade && n == clip.Parts.Count - 1, token);
                    await Add(file);
                }
                // Suara tidak boleh meluber ke slide atau klip berikutnya.
                voices.AddRange(clip.Voices.Where(v => start + v.AtMs < position).Select(v =>
                    new VoiceTrack(v.File, start + v.AtMs, Math.Min(v.LengthMs, position - start - v.AtMs))));
                progress?.Report((i + 1, clips.Count));
            }

            Directory.CreateDirectory(options.OutputFolder);
            var target = Unique(Path.Combine(Path.GetFullPath(options.OutputFolder), SafeName(options.Name) + ".mp4"));
            var merged = voices.Count == 0 ? target : Path.Combine(work, "gabungan.mp4");
            await ConcatAsync(files, "list.txt", merged, work, token);
            if (voices.Count > 0)
                await MixVoiceoversAsync(merged, voices.Select(v => (v.File, v.AtMs, v.LengthMs)).ToList(), target, token);
            return target;
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { /* sisa file sementara tidak menggagalkan ekspor */ }
        }
    }

    private static string Fades(long lengthMs, bool fadeIn, bool fadeOut, string filter)
    {
        var parts = new List<string>();
        if (fadeIn) parts.Add($"{filter}=t=in:st=0:d={Seconds(FadeMs)}");
        if (fadeOut) parts.Add($"{filter}=t=out:st={Seconds(Math.Max(0, lengthMs - FadeMs))}:d={Seconds(FadeMs)}");
        return string.Join(',', parts);
    }

    private static List<string> CardArguments(
        string image, long ms, bool fade, int height, string encoder, string output)
    {
        var width = height * 16 / 9;
        var filter = $"scale={width}:{height}:force_original_aspect_ratio=decrease," +
                     $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p";
        if (fade) filter += "," + Fades(ms, true, true, "fade");
        return
        [
            "-hide_banner", "-y", "-loop", "1", "-framerate", "30", "-t", Seconds(ms), "-i", Path.GetFullPath(image),
            "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo", "-map", "0:v:0", "-map", "1:a:0", "-vf", filter,
            "-c:v", encoder, "-b:v", Bitrate(height), "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "160k",
            "-shortest", "-t", Seconds(ms), output
        ];
    }

    private static string Bitrate(int height) => height >= 2160 ? "35M" : height >= 1080 ? "8M" : "4M";

    private Task ConcatAsync(
        IEnumerable<string> parts, string listName, string output, string work, CancellationToken token)
    {
        File.WriteAllLines(Path.Combine(work, listName), parts.Select(p => $"file '{Path.GetFileName(p)}'"));
        return CheckAsync(
            ["-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", listName, "-c", "copy", output], work, token);
    }

    private List<string> ClipArguments(
        ExportClip clip, Segment segment, int index, (bool Sound, int Width, int Height) source,
        int height, string encoder, string output, bool fadeIn, bool fadeOut)
    {
        var hasAudio = source.Sound;
        var width = height * 16 / 9;
        var still = segment.Scene is null || segment.Follow ? null : clip.Stills[segment.Scene.Id];
        var speed = still is null ? clip.Speed : 1;
        // Teks dan font dibaca dari file di folder kerja, sehingga tidak perlu escaping path Windows.
        var filter =
            $"scale={width}:{height}:force_original_aspect_ratio=decrease," +
            $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30,format=yuv420p";
        if (clip.Zoom is { } zoom && Zooms(zoom, segment, still is not null))
        {
            // Ukuran gambar di dalam bingkai, agar pusat zoom sama dengan pratinjau.
            var fit = Math.Min((double)width / source.Width, (double)height / source.Height);
            var (w, h) = ((int)Math.Round(source.Width * fit / 2) * 2, (int)Math.Round(source.Height * fit / 2) * 2);
            // Diperbesar dua kali dulu supaya gerak zoom tidak bergetar.
            filter = $"scale={w * 2}:{h * 2},setsar=1,fps=30," + ZoomFilter(zoom, segment.StartMs, still is not null, w, h) +
                     $",pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p";
        }
        var work = Path.GetDirectoryName(output)!;
        if (new FileInfo(Path.Combine(work, $"{index}.txt")).Length > 0)
        {
            File.Copy(fontFile, Path.Combine(work, "font.ttf"), overwrite: true);
            filter += $",drawtext=fontfile=font.ttf:textfile={index}.txt:expansion=none:fontcolor=white:" +
                      $"fontsize={height / 28}:box=1:boxcolor=black@0.6:boxborderw=8:x=20:y=h-th-24";
        }

        var length = Seconds(segment.EndMs - segment.StartMs);
        var outputLength = Seconds((long)Math.Round((segment.EndMs - segment.StartMs) / speed));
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
        // Slow motion: waktu frame diregangkan sesudah semua lapisan dan zoom.
        var retime = speed == 1
            ? ""
            : $",setpts=(PTS-STARTPTS)/{speed.ToString("0.###", CultureInfo.InvariantCulture)},fps=30";
        var text = filter.IndexOf(",drawtext=", StringComparison.Ordinal);
        filter = text < 0 ? filter + retime : filter.Insert(text, retime);
        var outputMs = (long)Math.Round((segment.EndMs - segment.StartMs) / speed);
        if (fadeIn || fadeOut) filter += "," + Fades(outputMs, fadeIn, fadeOut, "fade");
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
            "-c:v", encoder, "-b:v", Bitrate(height),
            "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "160k",
            "-shortest", "-t", outputLength, output
        ]);
        var sound = new List<string>();
        if (speed != 1) sound.Add(Tempo(speed));
        if (fadeIn || fadeOut) sound.Add(Fades(outputMs, fadeIn, fadeOut, "afade"));
        if (hasAudio && sound.Count > 0)
            arguments.InsertRange(arguments.Count - 1 - 2, ["-af", string.Join(',', sound)]);
        return arguments;
    }

    // atempo hanya menerima 0,5 ke atas per langkah.
    private static string Tempo(double speed)
    {
        var parts = new List<double>();
        for (; speed < 0.5; speed /= 0.5) parts.Add(0.5);
        parts.Add(speed);
        return string.Join(',', parts.Select(p => "atempo=" + p.ToString("0.###", CultureInfo.InvariantCulture)));
    }

    private static bool Zooms(VideoEdit edit, Segment segment, bool still) => still
        ? edit.ZoomAt(segment.StartMs).Scale > 1.001
        : edit.Zooms.Count > 0 && (edit.ZoomAt(segment.StartMs).Scale > 1.001 ||
            edit.ZoomAt(segment.EndMs).Scale > 1.001 ||
            edit.Zooms.Any(k => k.Scale > 1.001 && k.AtMs >= segment.StartMs && k.AtMs <= segment.EndMs));

    /// <summary>Keyframe diterjemahkan menjadi ekspresi zoompan; rumus halusnya sama dengan pratinjau.</summary>
    private static string ZoomFilter(VideoEdit edit, long startMs, bool still, int width, int height)
    {
        static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
        string Expression(Func<ZoomKey, double> value)
        {
            if (still)
            {
                var (s, x, y) = edit.ZoomAt(startMs);
                return Number(value(new(startMs, s, x, y)));
            }
            var keys = edit.Zooms;
            var time = $"(it+{Number(startMs / 1000.0)})";
            var result = Number(value(keys[^1]));
            for (var i = keys.Count - 2; i >= 0; i--)
            {
                var (a, b) = (keys[i], keys[i + 1]);
                var u = $"clip(({time}-{Number(a.AtMs / 1000.0)})/{Number(Math.Max(1, b.AtMs - a.AtMs) / 1000.0)},0,1)";
                var mix = $"({Number(value(a))}+({Number(value(b) - value(a))})*{u}*{u}*(3-2*{u}))";
                result = $"if(lt({time},{Number(b.AtMs / 1000.0)}),{mix},{result})";
            }
            return result;
        }
        return $"zoompan=z='{Expression(k => k.Scale)}'" +
               $":x='clip(iw*({Expression(k => k.X)})-iw/zoom/2,0,iw-iw/zoom)'" +
               $":y='clip(ih*({Expression(k => k.Y)})-ih/zoom/2,0,ih-ih/zoom)'" +
               $":d=1:s={width}x{height}:fps=30";
    }

    /// <summary>Mencampur rekaman suara ke video; suara asli dikecilkan selama narasi.</summary>
    public Task MixVoiceoversAsync(
        string video, IReadOnlyList<(string File, long AtMs, long LengthMs)> voices, string output,
        CancellationToken token)
    {
        var arguments = new List<string> { "-hide_banner", "-y", "-i", Path.GetFullPath(video) };
        var filters = new List<string>();
        for (var i = 0; i < voices.Count; i++)
        {
            arguments.AddRange(["-i", Path.GetFullPath(voices[i].File)]);
            filters.Add($"[{i + 1}:a]aresample=48000,aformat=channel_layouts=stereo," +
                        $"atrim=end={Seconds(voices[i].LengthMs)},adelay={voices[i].AtMs}:all=1[v{i}]");
        }
        var during = string.Join('+', voices.Select(v => $"between(t,{Seconds(v.AtMs)},{Seconds(v.AtMs + v.LengthMs)})"));
        filters.Add($"[0:a]volume='if(gt({during},0),0.25,1)':eval=frame[base]");
        filters.Add("[base]" + string.Concat(voices.Select((_, i) => $"[v{i}]")) +
                    $"amix=inputs={voices.Count + 1}:duration=first:normalize=0[a]");
        arguments.AddRange(
        [
            "-filter_complex", string.Join(';', filters), "-map", "0:v:0", "-map", "[a]",
            "-c:v", "copy", "-c:a", "aac", "-b:a", "160k", Path.GetFullPath(output)
        ]);
        return CheckAsync(arguments, Path.GetTempPath(), token);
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
        IReadOnlyList<string> arguments, string? work, CancellationToken token, Action<string>? onLine = null)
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
        var log = onLine is null
            ? process.StandardError.ReadToEndAsync(CancellationToken.None)
            : ReadLinesAsync(process.StandardError, onLine);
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

    // Baris kemajuan FFmpeg diakhiri \r; ReadLine menganggapnya ganti baris juga.
    private static async Task<string> ReadLinesAsync(StreamReader reader, Action<string> onLine)
    {
        var log = new System.Text.StringBuilder();
        while (await reader.ReadLineAsync() is { } line)
        {
            log.Append(line).Append('\n');
            onLine(line);
        }
        return log.ToString();
    }
}
