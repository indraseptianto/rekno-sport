namespace ReknoSport.Domain;

/// <summary>Titik di lapangan, dinormalisasi 0-1. Arah serang tim yang dianalisis selalu ke kanan.</summary>
public sealed record PitchPoint(double X, double Y);

public sealed record Team
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public string LogoPath { get; init; } = "";
}

public sealed record Player
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid TeamId { get; init; }
    public required string Name { get; init; }
    public int Number { get; init; }
    public string Position { get; init; } = "";
}

public sealed record Match
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid OurTeamId { get; init; }
    public required Guid OpponentTeamId { get; init; }
    public DateOnly Date { get; init; }
    public string Competition { get; init; } = "";
    public string Venue { get; init; } = "";
    public int? ScoreOur { get; init; }
    public int? ScoreOpponent { get; init; }
}

public sealed record Video
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid MatchId { get; init; }
    public required string Path { get; init; }
    public int Order { get; init; }
    public long DurationMs { get; init; }
    /// <summary>Penanda isi file, untuk mengenali video saat relink.</summary>
    public string Fingerprint { get; init; } = "";
}

public sealed record LineupEntry
{
    public required Guid MatchId { get; init; }
    public required Guid PlayerId { get; init; }
    public bool IsStarter { get; init; }
    public int? OnMinute { get; init; }
    public int? OffMinute { get; init; }

    /// <summary>Apakah pemain ada di lapangan pada menit tersebut (PRD PRJ-03).</summary>
    public bool IsActive(int minute)
    {
        var on = IsStarter ? 0 : OnMinute;
        return on is not null && minute >= on && (OffMinute is null || minute < OffMinute);
    }
}
