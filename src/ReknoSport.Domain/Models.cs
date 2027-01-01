namespace ReknoSport.Domain;

public enum CodeMode { Instant, Continuous }

public sealed record CodeButton(
    string Name,
    string Group,
    char Hotkey,
    CodeMode Mode,
    long LeadMs,
    long LagMs,
    string Color,
    string? ExclusiveGroup = null,
    bool Visible = true);

public sealed record EventLabel(string Group, string Text);

public enum Rating { None, Good, Bad }

public sealed record MatchEvent
{
    public required Guid Id { get; init; }
    public required string Code { get; init; }
    public required long StartMs { get; init; }
    public required long EndMs { get; init; }
    public string Team { get; init; } = "";
    public IReadOnlyList<EventLabel> Labels { get; init; } = [];
    public string Note { get; init; } = "";
    public Rating Rating { get; init; }
    public bool IsFavorite { get; init; }
    public Guid VideoId { get; init; }
    public IReadOnlyList<Guid> PlayerIds { get; init; } = [];
    public PitchPoint? Location { get; init; }
    public PitchPoint? EndLocation { get; init; }
    /// <summary>Arah tembakan dilihat dari penembak: 0-1 di dalam gawang, di luar itu melenceng.</summary>
    public PitchPoint? GoalPoint { get; init; }
    public IReadOnlyList<Scene> Drawings { get; init; } = [];
}

/// <summary>Kickoff satu babak: posisi di video dan jam pertandingan saat itu.</summary>
public sealed record Period(int Number, long KickoffVideoMs, long ClockStartMs, Guid VideoId = default);

/// <summary>Filter gabungan (PRD TAG-09). Nilai null berarti tidak disaring.</summary>
public sealed record EventFilter(
    string? Code = null,
    string? Team = null,
    string? Label = null,
    int? Half = null,
    int? MinuteFrom = null,
    int? MinuteTo = null,
    bool FavoriteOnly = false,
    Rating? Rating = null,
    Guid? PlayerId = null)
{
    public IEnumerable<MatchEvent> Apply(IEnumerable<MatchEvent> events, IReadOnlyList<Period> periods) =>
        events.Where(e =>
        {
            var own = periods.Where(p => p.VideoId == e.VideoId).ToList();
            return (Code is null || e.Code == Code) &&
                (Team is null || e.Team == Team) &&
                (Label is null || e.Labels.Any(l => l.Text == Label)) &&
                (Half is null || MatchClock.Half(own, e.StartMs) == Half) &&
                (MinuteFrom is null || MatchClock.Minute(own, e.StartMs) >= MinuteFrom) &&
                (MinuteTo is null || MatchClock.Minute(own, e.StartMs) <= MinuteTo) &&
                (!FavoriteOnly || e.IsFavorite) &&
                (Rating is null || e.Rating == Rating) &&
                (PlayerId is null || e.PlayerIds.Contains(PlayerId.Value));
        });
}

public static class MatchClock
{
    public static int? Minute(IEnumerable<Period> periods, MatchEvent e) =>
        Minute(periods.Where(p => p.VideoId == e.VideoId), e.StartMs);

    public static int? Half(IEnumerable<Period> periods, long videoMs) =>
        periods.Where(p => p.KickoffVideoMs <= videoMs).MaxBy(p => p.KickoffVideoMs)?.Number;

    /// <summary>Menit pertandingan (mulai dari 1), atau null sebelum kickoff pertama.</summary>
    public static int? Minute(IEnumerable<Period> periods, long videoMs)
    {
        var period = periods.Where(p => p.KickoffVideoMs <= videoMs)
                            .MaxBy(p => p.KickoffVideoMs);
        if (period is null) return null;
        var clock = period.ClockStartMs + (videoMs - period.KickoffVideoMs);
        return (int)(clock / 60_000) + 1;
    }
}
