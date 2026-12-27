namespace ReknoSport.Domain;

public sealed record SummaryRow(string Name, int Count, int Success, int Fail, long DurationMs)
{
    /// <summary>Berhasil / (Berhasil + Gagal); null bila tidak ada event berlabel hasil.</summary>
    public double? SuccessPercent => Success + Fail == 0 ? null : 100.0 * Success / (Success + Fail);
}

public enum MatrixColumns { Label, Player, Half }

public sealed record Matrix(
    IReadOnlyList<string> Rows,
    IReadOnlyList<string> Columns,
    IReadOnlyDictionary<(string Row, string Column), IReadOnlyList<MatchEvent>> Cells);

public static class Statistics
{
    public const string PossessionGroup = "Penguasaan";

    public static List<SummaryRow> ByCode(IEnumerable<MatchEvent> events) =>
        events.GroupBy(e => e.Code).Select(g => Row(g.Key, g)).OrderBy(r => r.Name).ToList();

    public static List<SummaryRow> ByPlayer(IEnumerable<MatchEvent> events, IReadOnlyList<Player> players)
    {
        var list = events.ToList();
        return players
            .Select(p => Row($"{p.Number} {p.Name}", list.Where(e => e.PlayerIds.Contains(p.Id))))
            .Where(r => r.Count > 0).ToList();
    }

    /// <summary>
    /// Persentase penguasaan per nama kode. Kosong bila kode penguasaan kontinu tidak dipakai.
    /// </summary>
    public static List<(string Name, double Percent)> Possession(
        IEnumerable<MatchEvent> events, IEnumerable<CodeButton> codes)
    {
        var names = codes.Where(c => c.Mode == CodeMode.Continuous && c.ExclusiveGroup == PossessionGroup)
            .Select(c => c.Name).ToHashSet();
        var groups = events.Where(e => names.Contains(e.Code)).GroupBy(e => e.Code)
            .Select(g => (Name: g.Key, Ms: g.Sum(e => e.EndMs - e.StartMs))).ToList();
        var total = groups.Sum(g => g.Ms);
        return total == 0 ? [] : groups.Select(g => (g.Name, 100.0 * g.Ms / total)).OrderBy(g => g.Name).ToList();
    }

    public static Matrix BuildMatrix(
        IReadOnlyList<MatchEvent> events, MatrixColumns columns,
        IReadOnlyList<Player> players, IReadOnlyList<Period> periods)
    {
        var names = players.ToDictionary(p => p.Id, p => $"{p.Number} {p.Name}");
        IEnumerable<string> Keys(MatchEvent e) => columns switch
        {
            MatrixColumns.Label => e.Labels.Select(l => l.Text).Distinct(),
            MatrixColumns.Player => e.PlayerIds.Where(names.ContainsKey).Select(id => names[id]),
            _ => MatchClock.Half(periods.Where(p => p.VideoId == e.VideoId), e.StartMs) is { } half
                ? [$"Babak {half}"] : []
        };

        var entries = events.SelectMany(e => Keys(e).Append("Total").Select(k => (Row: e.Code, Column: k, Event: e)))
            .ToList();
        var cells = entries.GroupBy(x => (x.Row, x.Column))
            .ToDictionary(g => g.Key, g => (IReadOnlyList<MatchEvent>)g.Select(x => x.Event).ToList());
        return new Matrix(
            entries.Select(x => x.Row).Distinct().Order().ToList(),
            entries.Select(x => x.Column).Distinct().OrderBy(c => c == "Total").ThenBy(c => c).ToList(),
            cells);
    }

    private static SummaryRow Row(string name, IEnumerable<MatchEvent> events)
    {
        var list = events.ToList();
        int Outcome(string text) => list.Count(e => e.Labels.Any(l => l.Group == "Hasil" && l.Text == text));
        return new SummaryRow(name, list.Count, Outcome("Berhasil"), Outcome("Gagal"),
            list.Sum(e => e.EndMs - e.StartMs));
    }
}
