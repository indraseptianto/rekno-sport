namespace ReknoSport.Domain;

/// <summary>Salinan rentang event; mengubah atau menghapusnya tidak menyentuh event asli (PRD PLY-01).</summary>
public sealed record PlaylistItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VideoId { get; init; }
    public Guid SourceEventId { get; init; }
    public long StartMs { get; init; }
    public long EndMs { get; init; }
    public string Title { get; init; } = "";
    public string Note { get; init; } = "";
    public string Code { get; init; } = "";
    public string Players { get; init; } = "";
    public int? Minute { get; init; }
    public IReadOnlyList<Scene> Drawings { get; init; } = [];

    public static PlaylistItem From(MatchEvent e, IReadOnlyList<Player> players, IReadOnlyList<Period> periods) => new()
    {
        VideoId = e.VideoId,
        SourceEventId = e.Id,
        StartMs = e.StartMs,
        EndMs = e.EndMs,
        Title = e.Code,
        Note = e.Note,
        Code = e.Code,
        Players = string.Join(", ", players.Where(p => e.PlayerIds.Contains(p.Id)).Select(p => $"{p.Number} {p.Name}")),
        Minute = MatchClock.Minute(periods, e),
        Drawings = [.. e.Drawings.Where(s => s.TimeMs >= e.StartMs && s.TimeMs < e.EndMs)]
    };
}

public sealed record Playlist
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid MatchId { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<PlaylistItem> Items { get; init; } = [];

    /// <summary>Pindahkan klip; indeks di luar batas diabaikan.</summary>
    public Playlist Move(int from, int to)
    {
        if (from < 0 || from >= Items.Count || to < 0 || to >= Items.Count || from == to) return this;
        var items = Items.ToList();
        var item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        return this with { Items = items };
    }
}
