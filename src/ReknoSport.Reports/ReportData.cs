using ReknoSport.Domain;

namespace ReknoSport.Reports;

public sealed record ReportData
{
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public string OurLogo { get; init; } = "";
    public string OpponentLogo { get; init; } = "";
    public required IReadOnlyList<MatchEvent> Events { get; init; }
    public required IReadOnlyList<Player> Players { get; init; }
    public required IReadOnlyList<Period> Periods { get; init; }
    public required IReadOnlyList<CodeButton> Codes { get; init; }
    /// <summary>Gambar peta lapangan (PNG), opsional.</summary>
    public string PitchImage { get; init; } = "";
}
