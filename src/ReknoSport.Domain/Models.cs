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
    string? ExclusiveGroup = null);

public sealed record EventLabel(string Group, string Text);

public sealed record MatchEvent
{
    public required Guid Id { get; init; }
    public required string Code { get; init; }
    public required long StartMs { get; init; }
    public required long EndMs { get; init; }
    public string Team { get; init; } = "";
    public IReadOnlyList<EventLabel> Labels { get; init; } = [];
}

/// <summary>Kickoff satu babak: posisi di video dan jam pertandingan saat itu.</summary>
public sealed record Period(int Number, long KickoffVideoMs, long ClockStartMs);

public static class MatchClock
{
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
