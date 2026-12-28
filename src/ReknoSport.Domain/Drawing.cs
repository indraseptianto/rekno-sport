namespace ReknoSport.Domain;

public enum ShapeKind { Arrow, Line, Free, Circle, Highlight, Spotlight, Area, Formation, Lens, Text, Tag }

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
}

/// <summary>Potongan pemutaran klip: video biasa, atau frame beku (Scene terisi).</summary>
public sealed record Segment(long StartMs, long EndMs, Scene? Scene = null);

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
        }
        if (endMs - cursor >= MinimumMs || result.Count == 0) result.Add(new(cursor, endMs));
        return result;
    }
}
