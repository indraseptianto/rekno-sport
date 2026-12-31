using System.IO.Compression;
using System.Text.Json;
using ReknoSport.Domain;

namespace ReknoSport.Data;

public sealed record ImportResult(Match Match, IReadOnlyList<string> Warnings);

/// <summary>
/// Satu pertandingan dalam satu file .zip (PRD PRJ-08): data, rekaman suara, logo, dan bila diminta video.
/// </summary>
public static class ProjectPackage
{
    private const string Format = "reknosport-project";
    private const int Version = 1;
    private const string ManifestName = "proyek.json";
    private const long MaximumManifest = 200_000_000;

    private static readonly string[] VideoTypes = [".mp4", ".mov", ".mkv", ".avi"];
    private static readonly string[] ImageTypes = [".png", ".jpg", ".jpeg", ".bmp"];

    private sealed record PackedVideo(Video Video, string Entry);

    private sealed record Manifest(
        string Format, int Version, Match Match, string Template, List<Team> Teams, List<Player> Players,
        List<PackedVideo> Videos, List<Period> Periods, List<LineupEntry> Lineup, List<MatchEvent> Events,
        List<Playlist> Playlists, Dictionary<Guid, VideoEdit> Edits, Dictionary<Guid, string> Logos,
        Dictionary<string, List<StatTable>>? Stats = null);

    /// <summary>Menulis paket; mengembalikan daftar hal yang tidak ikut.</summary>
    public static IReadOnlyList<string> Export(
        Library library, Guid matchId, string path, bool includeVideo,
        IProgress<int>? progress, CancellationToken token)
    {
        var warnings = new List<string>();
        var files = new List<(string Source, string Entry)>();
        var match = library.Matches().Single(m => m.Id == matchId);
        var teams = library.Teams().Where(t => t.Id == match.OurTeamId || t.Id == match.OpponentTeamId).ToList();

        var logos = new Dictionary<Guid, string>();
        foreach (var team in teams.Where(t => File.Exists(t.LogoPath)))
        {
            var entry = $"logo/{team.Id:N}{Path.GetExtension(team.LogoPath).ToLowerInvariant()}";
            logos[team.Id] = entry;
            files.Add((team.LogoPath, entry));
        }

        var videos = new List<PackedVideo>();
        var edits = new Dictionary<Guid, VideoEdit>();
        foreach (var video in library.Videos(matchId))
        {
            var entry = "";
            if (includeVideo && File.Exists(video.Path))
            {
                entry = $"video/{video.Id:N}{Path.GetExtension(video.Path).ToLowerInvariant()}";
                files.Add((video.Path, entry));
            }
            else if (includeVideo) warnings.Add($"Video tidak ditemukan, tidak ikut: {video.Path}");
            videos.Add(new(video, entry));

            var edit = library.LoadVideoEdit(video.Id);
            var voices = new List<Voiceover>();
            foreach (var voice in edit.Voiceovers)
            {
                if (!File.Exists(voice.File))
                {
                    warnings.Add("Satu rekaman suara filenya hilang, tidak ikut.");
                    continue;
                }
                var sound = $"suara/{voice.Id:N}.wav";
                files.Add((voice.File, sound));
                voices.Add(voice with { File = sound });
            }
            if (!edit.IsEmpty) edits[video.Id] = edit with { Voiceovers = voices };
        }

        var manifest = new Manifest(
            Format, Version, match, CodeTemplate.Serialize(library.LoadTemplate(matchId)), teams,
            [.. teams.SelectMany(t => library.Players(t.Id))], videos, library.Periods(matchId),
            library.Lineup(matchId), library.LoadEvents(matchId), library.Playlists(matchId), edits, logos,
            library.LoadStats(matchId));

        // Ditulis ke file sementara agar paket lama tidak rusak bila gagal di tengah.
        var temporary = path + ".tmp";
        try
        {
            using (var zip = new ZipArchive(File.Create(temporary), ZipArchiveMode.Create))
            {
                using (var stream = zip.CreateEntry(ManifestName).Open())
                    JsonSerializer.Serialize(stream, manifest);
                var total = files.Sum(f => new FileInfo(f.Source).Length);
                var meter = new Meter(total, progress);
                foreach (var (source, entry) in files)
                {
                    // Video dan gambar sudah terkompresi.
                    using var input = File.OpenRead(source);
                    using var output = zip.CreateEntry(entry, CompressionLevel.NoCompression).Open();
                    meter.Copy(input, output, token);
                }
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return warnings;
    }

    /// <summary>
    /// Selalu menjadi pertandingan baru, sehingga data yang sudah ada tidak tertimpa. Tim dan pemain
    /// yang namanya sama dipakai bersama.
    /// </summary>
    public static ImportResult Import(
        Library library, string path, string dataFolder, IProgress<int>? progress, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(path);
        var manifest = Read(zip);
        var codes = CodeTemplate.Parse(manifest.Template);
        var warnings = new List<string>();
        var rows = new List<object>();
        var created = new List<string>();
        var matchId = Guid.NewGuid();
        var meter = new Meter(zip.Entries.Sum(e => e.Length), progress);

        // Nama file di disk dibuat sendiri; nama di dalam zip hanya dipakai untuk mencari isinya.
        string Extract(ZipArchiveEntry entry, string folder, string name)
        {
            var directory = Path.Combine(dataFolder, folder);
            Directory.CreateDirectory(directory);
            var target = Path.Combine(directory, name);
            using var input = entry.Open();
            using var output = new FileStream(target, FileMode.CreateNew);
            created.Add(target);
            meter.Copy(input, output, token);
            return Path.GetFullPath(target);
        }

        try
        {
            var existing = library.Teams();
            var teamIds = new Dictionary<Guid, Guid>();
            var playerIds = new Dictionary<Guid, Guid>();
            foreach (var team in manifest.Teams)
            {
                var same = existing.FirstOrDefault(
                    t => string.Equals(t.Name, team.Name, StringComparison.OrdinalIgnoreCase));
                var id = same?.Id ?? Guid.NewGuid();
                teamIds[team.Id] = id;
                if (same is null)
                {
                    var logo = "";
                    if (manifest.Logos.TryGetValue(team.Id, out var name) && zip.GetEntry(name) is { } entry)
                        logo = Extract(entry, "logo", $"{id:N}{Extension(name, ImageTypes)}");
                    rows.Add(team with { Id = id, LogoPath = logo });
                }
                var known = same is null ? [] : library.Players(id);
                foreach (var player in manifest.Players.Where(p => p.TeamId == team.Id))
                {
                    var match = known.FirstOrDefault(p => p.Number == player.Number &&
                        string.Equals(p.Name, player.Name, StringComparison.OrdinalIgnoreCase));
                    playerIds[player.Id] = match?.Id ?? Guid.NewGuid();
                    if (match is null) rows.Add(player with { Id = playerIds[player.Id], TeamId = id });
                }
            }

            var imported = manifest.Match with
            {
                Id = matchId,
                OurTeamId = teamIds[manifest.Match.OurTeamId],
                OpponentTeamId = teamIds[manifest.Match.OpponentTeamId]
            };
            if (library.Matches().Any(m => m.Date == imported.Date && m.OurTeamId == imported.OurTeamId &&
                                           m.OpponentTeamId == imported.OpponentTeamId))
                warnings.Add("Pertandingan dengan tim dan tanggal yang sama sudah ada; paket ini masuk sebagai salinan.");
            rows.Add(imported);
            rows.Add(new MatchTemplate { MatchId = matchId, Json = CodeTemplate.Serialize(codes) });

            var videoIds = manifest.Videos.ToDictionary(v => v.Video.Id, _ => Guid.NewGuid());
            Guid VideoId(Guid old) => videoIds.GetValueOrDefault(old, old);
            var missing = 0;
            foreach (var (video, name) in manifest.Videos)
            {
                var id = videoIds[video.Id];
                string local;
                if (name.Length > 0)
                {
                    var entry = zip.GetEntry(name) ?? throw new InvalidDataException("Video di dalam paket hilang.");
                    local = Extract(entry, Path.Combine("proyek", matchId.ToString("N")),
                        $"{video.Order}-{id.ToString("N")[..6]}-{SafeName(video.Path)}{Extension(name, VideoTypes)}");
                }
                else
                {
                    // Alamat jaringan dari laptop lain tidak dibuka otomatis.
                    local = video.Path.StartsWith(@"\\") || video.Path.StartsWith("//")
                        ? SafeName(video.Path) : video.Path;
                    if (!File.Exists(local)) missing++;
                }
                rows.Add(video with { Id = id, MatchId = matchId, Path = local });
            }
            if (missing > 0)
                warnings.Add($"{missing} video tidak ikut di paket. Buka pertandingannya lalu cari filenya.");

            rows.AddRange(manifest.Periods.Where(p => videoIds.ContainsKey(p.VideoId))
                .Select(p => p with { VideoId = videoIds[p.VideoId] }));
            rows.AddRange(manifest.Lineup.Where(l => playerIds.ContainsKey(l.PlayerId))
                .Select(l => l with { MatchId = matchId, PlayerId = playerIds[l.PlayerId] })
                .DistinctBy(l => l.PlayerId));

            var eventIds = manifest.Events.ToDictionary(e => e.Id, _ => Guid.NewGuid());
            foreach (var old in manifest.Events)
            {
                var e = old with
                {
                    Id = eventIds[old.Id],
                    VideoId = VideoId(old.VideoId),
                    PlayerIds = [.. old.PlayerIds.Where(playerIds.ContainsKey).Select(p => playerIds[p])]
                };
                rows.Add(new EventRecord
                {
                    Id = e.Id, MatchId = matchId, VideoId = e.VideoId, StartMs = e.StartMs,
                    Json = JsonSerializer.Serialize(e)
                });
            }

            foreach (var old in manifest.Playlists)
            {
                var playlist = old with
                {
                    Id = Guid.NewGuid(),
                    MatchId = matchId,
                    Items = [.. old.Items.Select(i => i with
                    {
                        VideoId = VideoId(i.VideoId),
                        SourceEventId = eventIds.GetValueOrDefault(i.SourceEventId, i.SourceEventId)
                    })]
                };
                rows.Add(new PlaylistRecord
                {
                    Id = playlist.Id, MatchId = matchId, Json = JsonSerializer.Serialize(playlist)
                });
            }

            foreach (var (oldId, edit) in manifest.Edits.Where(e => videoIds.ContainsKey(e.Key)))
            {
                var voices = new List<Voiceover>();
                foreach (var voice in edit.Voiceovers)
                {
                    if (zip.GetEntry(voice.File) is not { } entry)
                    {
                        warnings.Add("Satu rekaman suara tidak ada di paket.");
                        continue;
                    }
                    var id = Guid.NewGuid();
                    voices.Add(voice with { Id = id, File = Extract(entry, "voiceover", $"{id:N}.wav") });
                }
                rows.Add(new VideoEditRecord
                {
                    VideoId = videoIds[oldId],
                    Json = JsonSerializer.Serialize(edit with { Voiceovers = voices })
                });
            }

            rows.AddRange((manifest.Stats ?? []).Select(s => StatRecord.For(matchId, s.Key, s.Value)));

            token.ThrowIfCancellationRequested();
            library.AddAll(rows);
            return new(imported, warnings);
        }
        catch
        {
            foreach (var file in created) File.Delete(file);
            throw;
        }
    }

    private static Manifest Read(ZipArchive zip)
    {
        var entry = zip.GetEntry(ManifestName);
        if (entry is null || entry.Length > MaximumManifest)
            throw new InvalidDataException("Ini bukan paket proyek Rekno Sport.");
        using var stream = entry.Open();
        var manifest = JsonSerializer.Deserialize<Manifest>(stream);
        if (manifest is not { Format: Format, Match: not null, Teams: not null, Players: not null,
                Videos: not null, Periods: not null, Lineup: not null, Events: not null,
                Playlists: not null, Edits: not null, Logos: not null, Template: not null })
            throw new InvalidDataException("Ini bukan paket proyek Rekno Sport.");
        if (manifest.Version != Version)
            throw new InvalidDataException("Paket ini dibuat oleh versi Rekno Sport yang lebih baru.");
        if (manifest.Teams.All(t => t.Id != manifest.Match.OurTeamId) ||
            manifest.Teams.All(t => t.Id != manifest.Match.OpponentTeamId))
            throw new InvalidDataException("Data tim di paket tidak lengkap.");
        return manifest;
    }

    private static string Extension(string name, string[] allowed)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return allowed.Contains(extension) ? extension : allowed[0];
    }

    private static string SafeName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path.Split('\\', '/')[^1]);
        name = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        return name.Length > 60 ? name[..60] : name;
    }

    /// <summary>Menyalin sambil melaporkan persen dan memeriksa pembatalan.</summary>
    private sealed class Meter(long total, IProgress<int>? progress)
    {
        private long _done;
        private int _percent = -1;

        public void Copy(Stream input, Stream output, CancellationToken token)
        {
            var buffer = new byte[1 << 20];
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                token.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
                _done += read;
                var percent = total > 0 ? (int)Math.Min(100, _done * 100 / total) : 100;
                if (percent != _percent) progress?.Report(_percent = percent);
            }
        }
    }
}
