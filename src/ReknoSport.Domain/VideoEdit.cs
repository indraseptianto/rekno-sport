namespace ReknoSport.Domain;

public sealed record Span(long StartMs, long EndMs);

/// <summary>Frame ditahan selama <paramref name="DurationMs"/> saat video sampai di <paramref name="AtMs"/>.</summary>
public sealed record Freeze(long AtMs, long DurationMs);

/// <summary>Bagian video yang diputar lebih lambat atau cepat; 0,5 = setengah kecepatan.</summary>
public sealed record SpeedSpan(long StartMs, long EndMs, double Factor);

/// <summary>Keyframe zoom: pembesaran dan titik pusat (0-1 pada frame video).</summary>
public sealed record ZoomKey(long AtMs, double Scale, double X, double Y);

/// <summary>Rekaman suara yang mulai saat video sampai di <paramref name="AtMs"/>.</summary>
public sealed record Voiceover(Guid Id, string File, long AtMs, long LengthMs);

/// <summary>Catatan editor pada satu momen video.</summary>
public sealed record MomentNote(Guid Id, long AtMs, string Text);

/// <summary>Satu bagian video di antara dua potongan.</summary>
public sealed record VideoPiece(long StartMs, long EndMs, bool Removed);

/// <summary>
/// Potongan dan frame beku pada satu video. File asli tidak diubah, dan waktu event tetap
/// mengacu ke video asli; hasilnya baru diterapkan saat diputar atau diekspor.
/// </summary>
public sealed record VideoEdit
{
    public const long MinimumFreezeMs = 2_000;
    public const long MaximumFreezeMs = 30_000;
    /// <summary>Potongan lebih pendek dari ini tidak dibuat.</summary>
    public const long MinimumPieceMs = 200;

    public IReadOnlyList<long> Splits { get; init; } = [];
    public IReadOnlyList<Span> Removed { get; init; } = [];
    public IReadOnlyList<Freeze> Freezes { get; init; } = [];

    public const double MaximumZoom = 4;
    /// <summary>Lama gerakan masuk dan keluar pada zoom otomatis.</summary>
    public const long ZoomRampMs = 800;

    public IReadOnlyList<SpeedSpan> Speeds { get; init; } = [];
    public IReadOnlyList<ZoomKey> Zooms { get; init; } = [];
    public IReadOnlyList<Voiceover> Voiceovers { get; init; } = [];

    /// <summary>Catatan momen; tidak mengubah hasil video, jadi tidak dihitung di <see cref="IsEmpty"/>.</summary>
    public IReadOnlyList<MomentNote> Notes { get; init; } = [];

    public VideoEdit SetNote(MomentNote note) => this with
    {
        Notes = [.. Notes.Where(n => n.Id != note.Id)
            .Concat(note.Text.Trim().Length > 0 ? [note with { Text = note.Text.Trim() }] : Array.Empty<MomentNote>())
            .OrderBy(n => n.AtMs)]
    };

    public VideoEdit RemoveNote(Guid id) => this with { Notes = [.. Notes.Where(n => n.Id != id)] };

    // ---- Waktu timeline: bagian yang dihapus tidak memakan tempat ----

    /// <summary>Posisi di timeline untuk waktu video asli; waktu di bagian terhapus jatuh di sambungannya.</summary>
    public long ToTimeline(long sourceMs) =>
        sourceMs - Removed.Sum(r => Math.Clamp(sourceMs - r.StartMs, 0, r.EndMs - r.StartMs));

    /// <summary>Kebalikan <see cref="ToTimeline"/>; tepat di sambungan menunjuk bagian sesudahnya.</summary>
    public long FromTimeline(long timelineMs)
    {
        var source = timelineMs;
        foreach (var removed in Removed.OrderBy(r => r.StartMs))
        {
            if (source < removed.StartMs) break;
            source += removed.EndMs - removed.StartMs;
        }
        return source;
    }

    /// <summary>Apakah rentang ini seluruhnya sudah dihapus dari video.</summary>
    public bool IsGone(long startMs, long endMs) => Removed.Any(r => startMs >= r.StartMs && endMs <= r.EndMs);

    public bool IsEmpty => Splits.Count == 0 && Removed.Count == 0 && Freezes.Count == 0 &&
                           Speeds.Count == 0 && Zooms.Count == 0 && Voiceovers.Count == 0;

    public double SpeedAt(long ms) => Speeds.FirstOrDefault(s => ms >= s.StartMs && ms < s.EndMs)?.Factor ?? 1;

    public VideoEdit SetSpeed(Span span, double factor, long durationMs)
    {
        factor = Math.Clamp(factor, 0.25, 2);
        var rest = Speeds.SelectMany(s => s.EndMs <= span.StartMs || s.StartMs >= span.EndMs
            ? [s]
            : new[] { s with { EndMs = span.StartMs }, s with { StartMs = span.EndMs } }
                .Where(p => p.EndMs > p.StartMs));
        if (factor != 1) rest = rest.Append(new SpeedSpan(span.StartMs, span.EndMs, factor));
        // Batas kecepatan menjadi potongan agar terlihat dan bisa dipilih.
        var splits = Splits.Append(span.StartMs).Append(span.EndMs)
            .Where(c => c > 0 && c < durationMs).Distinct().Order().ToList();
        return this with { Speeds = [.. rest.OrderBy(s => s.StartMs)], Splits = splits };
    }

    /// <summary>Pembesaran dan pusat pada waktu itu; gerak antar keyframe dihaluskan.</summary>
    public (double Scale, double X, double Y) ZoomAt(long ms)
    {
        if (Zooms.Count == 0) return (1, 0.5, 0.5);
        var next = Zooms.FirstOrDefault(k => k.AtMs >= ms) ?? Zooms[^1];
        var previous = Zooms.LastOrDefault(k => k.AtMs <= ms) ?? Zooms[0];
        var u = next.AtMs == previous.AtMs ? 0 : Math.Clamp((ms - previous.AtMs) / (double)(next.AtMs - previous.AtMs), 0, 1);
        u = u * u * (3 - 2 * u);
        var scale = previous.Scale + (next.Scale - previous.Scale) * u;
        var half = 0.5 / scale;
        // Jendela zoom tidak boleh keluar dari frame.
        return (scale,
            Math.Clamp(previous.X + (next.X - previous.X) * u, half, 1 - half),
            Math.Clamp(previous.Y + (next.Y - previous.Y) * u, half, 1 - half));
    }

    public VideoEdit SetZoomKey(ZoomKey key)
    {
        key = key with
        {
            AtMs = Math.Max(0, key.AtMs), Scale = Math.Clamp(key.Scale, 1, MaximumZoom),
            X = Math.Clamp(key.X, 0, 1), Y = Math.Clamp(key.Y, 0, 1)
        };
        return this with
        {
            Zooms = [.. Zooms.Where(k => Math.Abs(k.AtMs - key.AtMs) >= 100).Append(key).OrderBy(k => k.AtMs)]
        };
    }

    public VideoEdit RemoveZoomKey(long atMs) => this with { Zooms = [.. Zooms.Where(k => k.AtMs != atMs)] };

    /// <summary>Empat keyframe: masuk halus, tahan, lalu kembali ke tampilan penuh.</summary>
    public VideoEdit AddZoom(long atMs, long holdMs, double scale, double x, double y)
    {
        var start = Math.Max(0, atMs - ZoomRampMs);
        var peak = start + ZoomRampMs;
        var release = peak + holdMs;
        var end = release + ZoomRampMs;
        var result = this with { Zooms = [.. Zooms.Where(k => k.AtMs < start - 100 || k.AtMs > end + 100)] };
        return result.SetZoomKey(new(start, 1, x, y)).SetZoomKey(new(peak, scale, x, y))
            .SetZoomKey(new(release, scale, x, y)).SetZoomKey(new(end, 1, x, y));
    }

    /// <summary>
    /// Mengubah satu keyframe. Keyframe di sebelahnya yang nilainya sama (awal dan akhir masa tahan)
    /// ikut berubah.
    /// </summary>
    public VideoEdit ChangeZoom(long atMs, double scale, double x, double y)
    {
        var list = Zooms.ToList();
        var index = list.FindIndex(k => k.AtMs == atMs);
        if (index < 0) return this;
        var old = list[index];
        bool Twin(int i) => i >= 0 && i < list.Count && old.Scale > 1 &&
            (list[i].Scale, list[i].X, list[i].Y) == (old.Scale, old.X, old.Y);
        var targets = new[] { index - 1, index + 1 }.Where(Twin).Append(index).ToList();
        foreach (var i in targets)
            list[i] = list[i] with
            {
                Scale = Math.Clamp(scale, 1, MaximumZoom), X = Math.Clamp(x, 0, 1), Y = Math.Clamp(y, 0, 1)
            };
        return this with { Zooms = list };
    }

    public VideoEdit AddVoiceover(Voiceover voice) =>
        this with { Voiceovers = [.. Voiceovers.Append(voice).OrderBy(v => v.AtMs)] };

    public VideoEdit RemoveVoiceover(Guid id) => this with { Voiceovers = [.. Voiceovers.Where(v => v.Id != id)] };

    /// <summary>
    /// Waktu di hasil ekspor untuk suatu waktu video asli: bagian dibuang tidak dihitung, slow motion
    /// memanjangkan, frame beku menambah.
    /// </summary>
    public long OutputMs(IReadOnlyList<PlaylistItem> items, long sourceMs)
    {
        double total = 0;
        foreach (var item in items)
        {
            if (sourceMs < item.StartMs) break;
            var speed = SpeedAt(item.StartMs);
            if (sourceMs >= item.EndMs)
                total += (item.EndMs - item.StartMs) / speed + item.Drawings.Sum(s => s.FreezeMs);
            else
                return (long)Math.Round(total + (sourceMs - item.StartMs) / speed +
                    item.Drawings.Where(s => s.TimeMs < sourceMs).Sum(s => s.FreezeMs));
        }
        return (long)Math.Round(total);
    }

    private IEnumerable<long> Cuts => Splits.Concat(Removed.SelectMany(r => new[] { r.StartMs, r.EndMs }));

    public VideoEdit Split(long ms, long durationMs) =>
        ms < MinimumPieceMs || ms > durationMs - MinimumPieceMs || Cuts.Any(c => Math.Abs(c - ms) < MinimumPieceMs)
            ? this
            : this with { Splits = [.. Splits.Append(ms).Order()] };

    public List<VideoPiece> Pieces(long durationMs)
    {
        var bounds = Cuts.Where(c => c > 0 && c < durationMs).Append(0).Append(durationMs).Distinct().Order().ToList();
        return bounds.Zip(bounds.Skip(1))
            .Select(p => new VideoPiece(p.First, p.Second, RemovedAt(p.First) is not null))
            .ToList();
    }

    public Span? RemovedAt(long ms) => Removed.FirstOrDefault(r => ms >= r.StartMs && ms < r.EndMs);

    /// <summary>Membuang satu bagian. Ditolak bila tidak ada video yang tersisa.</summary>
    public VideoEdit Remove(Span span, long durationMs)
    {
        var merged = span;
        var rest = new List<Span>();
        foreach (var other in Removed)
        {
            if (other.EndMs < merged.StartMs || other.StartMs > merged.EndMs) rest.Add(other);
            else merged = new(Math.Min(merged.StartMs, other.StartMs), Math.Max(merged.EndMs, other.EndMs));
        }
        if (merged.StartMs <= 0 && merged.EndMs >= durationMs) return this;
        // Batas lama tetap diingat agar bagiannya bisa dikembalikan satu per satu.
        var splits = Cuts.Append(span.StartMs).Append(span.EndMs)
            .Where(c => c > 0 && c < durationMs).Distinct().Order().ToList();
        return this with { Splits = splits, Removed = [.. rest.Append(merged).OrderBy(r => r.StartMs)] };
    }

    public VideoEdit Restore(Span span) => this with
    {
        Removed = [.. Removed.SelectMany(r =>
            r.EndMs <= span.StartMs || r.StartMs >= span.EndMs
                ? [r]
                : new[] { new Span(r.StartMs, span.StartMs), new Span(span.EndMs, r.EndMs) }
                    .Where(p => p.EndMs > p.StartMs))]
    };

    /// <summary>Menghapus potongan di waktu itu sehingga dua bagian di kiri-kanannya menyatu.</summary>
    public VideoEdit Join(long ms) => this with { Splits = [.. Splits.Where(s => s != ms)] };

    public Freeze? FreezeNear(long ms, long reachMs = 200) =>
        Freezes.Where(f => Math.Abs(f.AtMs - ms) <= reachMs).MinBy(f => Math.Abs(f.AtMs - ms));

    /// <summary>Tambah frame beku, atau ubah lamanya bila sudah ada di dekat situ.</summary>
    public VideoEdit SetFreeze(long atMs, long durationMs)
    {
        var old = FreezeNear(atMs);
        var freeze = new Freeze(old?.AtMs ?? Math.Max(0, atMs),
            Math.Clamp(durationMs, MinimumFreezeMs, MaximumFreezeMs));
        return this with { Freezes = [.. Freezes.Where(f => f != old).Append(freeze).OrderBy(f => f.AtMs)] };
    }

    public VideoEdit RemoveFreeze(long atMs) => this with { Freezes = [.. Freezes.Where(f => f.AtMs != atMs)] };

    /// <summary>
    /// Klip untuk mengekspor hasil edit (seluruhnya, atau <paramref name="only"/> saja). Gambar ikut
    /// tampil, dan frame beku memakai gambar di waktu yang sama bila ada.
    /// </summary>
    public List<PlaylistItem> ExportItems(
        Guid videoId, long durationMs, IEnumerable<MatchEvent> events, Span? only = null)
    {
        var scenes = WithFreezes(
            events.Where(e => e.VideoId == videoId).SelectMany(e => e.Drawings), durationMs);

        // Bagian bersebelahan yang sama-sama dipakai digabung agar tidak ada sambungan yang tak perlu.
        var ranges = new List<Span>();
        if (only is not null)
        {
            // Satu bagian pun bisa berisi dua kecepatan.
            ranges.AddRange(Between(only.StartMs, only.EndMs, Speeds.SelectMany(s => new[] { s.StartMs, s.EndMs })));
        }
        else
            foreach (var piece in Pieces(durationMs).Where(p => !p.Removed))
            {
                if (ranges.Count > 0 && ranges[^1].EndMs == piece.StartMs &&
                    SpeedAt(ranges[^1].StartMs) == SpeedAt(piece.StartMs))
                    ranges[^1] = ranges[^1] with { EndMs = piece.EndMs };
                else ranges.Add(new(piece.StartMs, piece.EndMs));
            }

        return ranges.Select(r => new PlaylistItem
        {
            VideoId = videoId,
            StartMs = r.StartMs,
            EndMs = r.EndMs,
            Drawings = [.. scenes.Where(s => s.TimeMs >= r.StartMs && s.TimeMs < r.EndMs).OrderBy(s => s.TimeMs)]
        }).ToList();
    }

    /// <summary>
    /// Sebuah klip playlist dengan editan videonya: bagian dibuang dilewati, dipecah di batas slow
    /// motion, dan frame beku disisipkan. Kosong bila seluruh klip sudah dibuang.
    /// </summary>
    public List<PlaylistItem> Apply(PlaylistItem item, long durationMs)
    {
        var scenes = WithFreezes(item.Drawings, durationMs);
        var edges = Speeds.SelectMany(s => new[] { s.StartMs, s.EndMs })
            .Concat(Removed.SelectMany(r => new[] { r.StartMs, r.EndMs }));
        return Between(item.StartMs, item.EndMs, edges)
            .Where(r => RemovedAt(r.StartMs) is null)
            .Select(r => item with
            {
                Id = Guid.NewGuid(),
                StartMs = r.StartMs,
                EndMs = r.EndMs,
                Drawings = [.. scenes.Where(s => s.TimeMs >= r.StartMs && s.TimeMs < r.EndMs).OrderBy(s => s.TimeMs)]
            }).ToList();
    }

    private static IEnumerable<Span> Between(long startMs, long endMs, IEnumerable<long> cuts)
    {
        var edges = cuts.Where(c => c > startMs && c < endMs).Append(startMs).Append(endMs).Distinct().Order().ToList();
        return edges.Zip(edges.Skip(1)).Select(p => new Span(p.First, p.Second));
    }

    private List<Scene> WithFreezes(IEnumerable<Scene> drawings, long durationMs)
    {
        var scenes = drawings.DistinctBy(s => s.Id).ToList();
        foreach (var freeze in Freezes)
        {
            // Frame beku di ujung video ditarik sedikit agar framenya masih ada.
            var at = Math.Min(freeze.AtMs, Math.Max(0, durationMs - 100));
            var drawn = scenes.FirstOrDefault(s => Math.Abs(s.TimeMs - at) <= 200);
            if (drawn is not null) scenes[scenes.IndexOf(drawn)] = drawn with { FreezeMs = freeze.DurationMs };
            else scenes.Add(new Scene { TimeMs = at, FreezeMs = freeze.DurationMs });
        }
        return scenes;
    }
}
