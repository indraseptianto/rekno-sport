using System.IO;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;

namespace ReknoSport.App;

internal sealed record ReelSettings(
    string Title, string Subtitle, bool ClipCards, bool Fade, bool Drawings, bool Labels, int Height);

/// <summary>Menyusun playlist menjadi satu video presentasi, lengkap dengan editan videonya.</summary>
internal static class Reel
{
    private const long CardMs = 3_000;

    /// <summary>
    /// Dipanggil dari thread UI (gambar dan slide dibuat di sana). Mengembalikan path file dan jumlah
    /// klip yang dilewati.
    /// </summary>
    public static async Task<(string File, int Skipped)> RenderAsync(
        Library library, Playlist playlist, ReelSettings settings, string folder, string ffmpeg,
        IProgress<string> progress, CancellationToken token)
    {
        var videos = library.Videos(playlist.MatchId).ToDictionary(v => v.Id);
        var edits = videos.Keys.ToDictionary(id => id, library.LoadVideoEdit);
        var temporary = Ffmpeg.TempFolder();
        Directory.CreateDirectory(temporary);
        try
        {
            var opening = Path.Combine(temporary, "pembuka.png");
            SlideRenderer.Save(opening, settings.Title, settings.Subtitle);

            var clips = new List<ReelClip>();
            var skipped = 0;
            foreach (var item in playlist.Items)
            {
                if (!videos.TryGetValue(item.VideoId, out var video) || !File.Exists(video.Path))
                {
                    skipped++;
                    continue;
                }
                var edit = edits[video.Id];
                var duration = video.DurationMs > 0 ? video.DurationMs : long.MaxValue;
                var source = settings.Drawings ? item : item with { Drawings = [] };
                var parts = edit.Apply(source, duration);
                if (parts.Count == 0)
                {
                    skipped++;
                    continue;
                }
                progress.Report($"Menyiapkan klip {clips.Count + 1}…");
                var prepared = await Ffmpeg.PrepareStillsAsync(parts.Select(p => new ExportClip(p, video.Path)
                {
                    Speed = edit.SpeedAt(p.StartMs),
                    Zoom = edit.Zooms.Count > 0 ? edit : null,
                    Clamp = true
                }).ToList(), Path.Combine(temporary, $"{clips.Count}"), token);

                string? card = null;
                if (settings.ClipCards)
                {
                    card = Path.Combine(temporary, $"slide{clips.Count}.png");
                    var detail = string.Join(", ", new[]
                    {
                        item.Minute is { } minute ? $"Menit {minute}" : "", item.Players
                    }.Where(t => t.Length > 0));
                    SlideRenderer.Save(card, item.Title, detail, item.Note, $"{clips.Count + 1}");
                }
                clips.Add(new ReelClip(prepared, card)
                {
                    Voices = edit.Voiceovers
                        .Where(v => File.Exists(v.File) && parts.Any(p => v.AtMs >= p.StartMs && v.AtMs < p.EndMs))
                        .Select(v => new VoiceTrack(v.File, edit.OutputMs(parts, v.AtMs), v.LengthMs)).ToList()
                });
            }
            if (clips.Count == 0)
                throw new InvalidOperationException("Tidak ada klip yang bisa dipakai. Periksa file videonya.");

            var exporter = Ffmpeg.Exporter(ffmpeg);
            var report = new Progress<(int Done, int Total)>(p =>
                progress.Report($"Membuat video… klip {p.Done} dari {p.Total}"));
            var options = new ExportOptions
            {
                OutputFolder = folder, Name = playlist.Name, Height = settings.Height,
                ShowCode = settings.Labels, ShowPlayers = settings.Labels, ShowMinute = settings.Labels
            };
            var file = await Task.Run(() => exporter.ExportReelAsync(
                opening, clips, options, CardMs, settings.Fade, report, token), token);
            return (file, skipped);
        }
        finally
        {
            Ffmpeg.TryDelete(temporary);
        }
    }
}
