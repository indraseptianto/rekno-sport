namespace ReknoSport.Domain;

public sealed record Span(long StartMs, long EndMs);

/// <summary>Frame ditahan selama <paramref name="DurationMs"/> saat video sampai di <paramref name="AtMs"/>.</summary>
public sealed record Freeze(long AtMs, long DurationMs);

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

    public bool IsEmpty => Splits.Count == 0 && Removed.Count == 0 && Freezes.Count == 0;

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
        var scenes = events.Where(e => e.VideoId == videoId).SelectMany(e => e.Drawings)
            .DistinctBy(s => s.Id).ToList();
        foreach (var freeze in Freezes)
        {
            // Frame beku di ujung video ditarik sedikit agar framenya masih ada.
            var at = Math.Min(freeze.AtMs, Math.Max(0, durationMs - 100));
            var drawn = scenes.FirstOrDefault(s => Math.Abs(s.TimeMs - at) <= 200);
            if (drawn is not null) scenes[scenes.IndexOf(drawn)] = drawn with { FreezeMs = freeze.DurationMs };
            else scenes.Add(new Scene { TimeMs = at, FreezeMs = freeze.DurationMs });
        }

        // Bagian bersebelahan yang sama-sama dipakai digabung agar tidak ada sambungan yang tak perlu.
        var ranges = new List<Span>();
        if (only is not null) ranges.Add(only);
        else
            foreach (var piece in Pieces(durationMs).Where(p => !p.Removed))
            {
                if (ranges.Count > 0 && ranges[^1].EndMs == piece.StartMs)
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
}
