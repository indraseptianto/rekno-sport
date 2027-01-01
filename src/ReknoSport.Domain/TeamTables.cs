namespace ReknoSport.Domain;

/// <summary>Statistik dua tim: tabel yang sama dipakai untuk tampilan, ekspor, dan template.</summary>
public static class TeamTables
{
    private static readonly string[] Titles = ["Jumlah", "Berhasil", "Gagal", "% Berhasil", "Durasi (detik)"];

    public static bool IsOpponent(string team) => team == "Lawan";

    /// <summary>Kolom "Tim: nama kolom", tim kita dulu lalu lawan, baris gabungan kode keduanya.</summary>
    public static Matrix BuildMatrix(
        IReadOnlyList<MatchEvent> events, MatrixColumns columns, IReadOnlyList<Player> players,
        IReadOnlyList<Period> periods, string our, string opponent)
    {
        var all = new List<string>();
        var cells = new Dictionary<(string Row, string Column), IReadOnlyList<MatchEvent>>();
        var rows = new HashSet<string>();
        foreach (var (name, other) in new[] { (our, false), (opponent, true) })
        {
            var matrix = Statistics.BuildMatrix(
                events.Where(e => IsOpponent(e.Team) == other).ToList(), columns, players, periods);
            foreach (var column in matrix.Columns.Count == 0 ? ["Total"] : matrix.Columns)
                all.Add($"{name}: {column}");
            rows.UnionWith(matrix.Rows);
            foreach (var cell in matrix.Cells) cells[(cell.Key.Row, $"{name}: {cell.Key.Column}")] = cell.Value;
        }
        return new Matrix(rows.Order().ToList(), all, cells);
    }

    /// <summary>Tabel "Kode" berdampingan per tim dan tabel "Pemain" dengan kolom tim.</summary>
    public static List<StatTable> Summary(
        IReadOnlyList<MatchEvent> events, IReadOnlyList<Player> players, Guid opponentTeamId,
        string our, string opponent)
    {
        var sides = new[] { (our, false), (opponent, true) };
        var rows = sides.Select(s => StatPanels.FromSummary(
            Statistics.ByCode(events.Where(e => IsOpponent(e.Team) == s.Item2)), [])[0].Rows
            .ToDictionary(r => r[0])).ToList();
        var codes = new StatTable("Kode",
            ["Kode", .. sides.SelectMany(s => Titles.Select(t => $"{s.Item1}: {t}"))],
            [.. rows.SelectMany(r => r.Keys).Distinct().Order().Select(code => new List<string>(
                [code, .. rows.SelectMany(r => r.TryGetValue(code, out var row)
                    ? row.Skip(1) : ["0", "0", "0", "", "0"])]))]);

        var byPlayer = StatPanels.FromSummary([], Statistics.ByPlayer(events, players))[1].Rows;
        var teamOf = players.GroupBy(p => $"{p.Number} {p.Name}")
            .ToDictionary(g => g.Key, g => g.First().TeamId == opponentTeamId ? opponent : our);
        return
        [
            codes,
            new("Pemain", ["Pemain", "Tim", .. Titles],
                [.. byPlayer.Select(r => new List<string>([r[0], teamOf.GetValueOrDefault(r[0], our), .. r.Skip(1)]))])
        ];
    }

    public static List<string> MatrixTemplateHeaders(string our, string opponent) =>
        ["Kode", .. new[] { our, opponent }.SelectMany(t => new[] { "Babak 1", "Babak 2", "Total" }.Select(c => $"{t}: {c}"))];
}
