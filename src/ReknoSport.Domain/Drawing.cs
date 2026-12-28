namespace ReknoSport.Domain;

public enum ShapeKind { Arrow, Line, Free, Circle, Highlight, Spotlight, Area, Formation, Lens, Text, Tag, Disc, Beam, Run, BlockArrow, Unit,
    ZoneSolid, ZoneStripes, Glow, GroundText, Caption, Offside, Distance }

/// <summary>Titik pada frame video, dinormalisasi 0-1.</summary>
public sealed record FramePoint(double X, double Y);

public sealed record Shape
{
    public ShapeKind Kind { get; init; }
    public IReadOnlyList<FramePoint> Points { get; init; } = [];
    public string Color { get; init; } = "#FFC53D";
    /// <summary>Tebal 1-3; dihitung relatif terhadap tinggi frame.</summary>
    public int Size { get; init; } = 2;
    public string Text { get; init; } = "";
}

/// <summary>Gambar pada satu frame yang dibekukan (PRD DRW-01..03). Video asli tidak diubah.</summary>
public sealed record Scene
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public long TimeMs { get; init; }
    public long FreezeMs { get; init; } = 3_000;
    public IReadOnlyList<Shape> Shapes { get; init; } = [];
    /// <summary>Grafis lapangan tampil di bawah pemain, bukan menimpanya.</summary>
    public bool BehindPlayers { get; init; }
    /// <summary>Gambar muncul dengan animasi di awal frame beku.</summary>
    public bool Animate { get; init; }
    /// <summary>Lama video berjalan setelah frame beku dengan gambar mengikuti pemain; 0 = tidak.</summary>
    public long FollowMs { get; init; }
    /// <summary>Gambar jejak gerak pemain yang diikuti.</summary>
    public bool Trail { get; init; }
    /// <summary>Kalibrasi lapangan pada frame ini.</summary>
    public PitchCalibration? Pitch { get; init; }
    /// <summary>Tampilkan kecepatan pemain yang diikuti (perlu kalibrasi).</summary>
    public bool ShowSpeed { get; init; }
    /// <summary>Gerak kamera: tiap langkah memetakan frame saat itu ke frame awal.</summary>
    public IReadOnlyList<Homography> Camera { get; init; } = [];
    /// <summary>Hasil pelacakan. Indeks mengacu ke Shapes, jadi dikosongkan bila bentuk diubah.</summary>
    public IReadOnlyList<Track> Tracks { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Follows => FollowMs > 0 && (Tracks.Count > 0 || Camera.Count > 0);
}

/// <summary>Potongan pemutaran klip: video biasa, atau frame beku (Scene terisi).</summary>
public sealed record Segment(long StartMs, long EndMs, Scene? Scene = null, bool Follow = false);

public static class Segments
{
    // Potongan video yang lebih pendek dari ini tidak menghasilkan frame.
    private const long MinimumMs = 40;

    /// <summary>Urutan putar sebuah klip dengan frame beku disisipkan.</summary>
    public static List<Segment> Build(long startMs, long endMs, IEnumerable<Scene> scenes)
    {
        var result = new List<Segment>();
        var cursor = startMs;
        foreach (var scene in scenes.Where(s => s.TimeMs >= startMs && s.TimeMs < endMs).OrderBy(s => s.TimeMs))
        {
            if (scene.TimeMs - cursor >= MinimumMs)
            {
                result.Add(new(cursor, scene.TimeMs));
                cursor = scene.TimeMs;
            }
            result.Add(new(scene.TimeMs, scene.TimeMs + scene.FreezeMs, scene));
            if (!scene.Follows) continue;
            // Boleh melewati akhir klip, tapi berhenti saat gambar berikutnya mulai.
            var next = scenes.Where(s => s.TimeMs > scene.TimeMs && s.TimeMs < endMs).Select(s => (long?)s.TimeMs).Min();
            var until = Math.Min(scene.TimeMs + scene.FollowMs, next ?? long.MaxValue);
            if (until - cursor < MinimumMs) continue;
            result.Add(new(cursor, until, scene, Follow: true));
            cursor = until;
        }
        if (endMs - cursor >= MinimumMs || result.Count == 0) result.Add(new(cursor, endMs));
        return result;
    }
}
