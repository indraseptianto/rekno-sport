namespace ReknoSport.Domain;

/// <summary>Statistik dua tim: tabel yang sama dipakai untuk tampilan, ekspor, dan template.</summary>
public static class TeamTables
{
    private static readonly string[] Titles = ["Jumlah", "Berhasil", "Gagal", "% Berhasil", "Durasi (detik)"];

    public static bool IsOpponent(string team) => team == "Lawan";

    /// <summary>
    /// Kolom "Tim: nama kolom", tim kita dulu lalu lawan, baris gabungan kode keduanya.
    /// Bila <paramref name="codes"/> diisi, semua kode itu tampil walau belum ada tag, dan kedua tim
    /// mendapat kolom yang sama.
    /// </summary>
    public static Matrix BuildMatrix(
        IReadOnlyList<MatchEvent> events, MatrixColumns columns, IReadOnlyList<Player> players,
        IReadOnlyList<Period> periods, string our, string opponent, IReadOnlyList<string>? codes = null)
    {
        var all = new List<string>();
        var cells = new Dictionary<(string Row, string Column), IReadOnlyList<MatchEvent>>();
        var rows = new HashSet<string>();
        var shared = codes is null ? null
            : Statistics.BuildMatrix(events, columns, players, periods).Columns;
        foreach (var (name, other) in new[] { (our, false), (opponent, true) })
        {
            var matrix = Statistics.BuildMatrix(
                events.Where(e => IsOpponent(e.Team) == other).ToList(), columns, players, periods);
            // Kolom pemain tetap per tim: pemain lawan tidak punya angka di tim kita.
            var own = shared is null || columns == MatrixColumns.Players ? matrix.Columns : shared;
            foreach (var column in own.Count == 0 ? ["Total"] : own)
                all.Add($"{name}: {column}");
            rows.UnionWith(matrix.Rows);
            foreach (var cell in matrix.Cells) cells[(cell.Key.Row, $"{name}: {cell.Key.Column}")] = cell.Value;
        }
        return new Matrix(Ordered(codes, rows), all, cells);
    }

    /// <summary>Tabel "Kode" berdampingan per tim dan tabel "Pemain" dengan kolom tim.</summary>
    public static List<StatTable> Summary(
        IReadOnlyList<MatchEvent> events, IReadOnlyList<Player> players, Guid opponentTeamId,
        string our, string opponent, IReadOnlyList<string>? codes = null)
    {
        var sides = new[] { (our, false), (opponent, true) };
        var rows = sides.Select(s => StatPanels.FromSummary(
            Statistics.ByCode(events.Where(e => IsOpponent(e.Team) == s.Item2)), [])[0].Rows
            .ToDictionary(r => r[0])).ToList();
        var byCode = new StatTable("Kode",
            ["Kode", .. sides.SelectMany(s => Titles.Select(t => $"{s.Item1}: {t}"))],
            [.. Ordered(codes, rows.SelectMany(r => r.Keys)).Select(code => new List<string>(
                [code, .. rows.SelectMany(r => r.TryGetValue(code, out var row)
                    ? row.Skip(1) : ["0", "0", "0", "", "0"])]))]);

        var byPlayer = StatPanels.FromSummary([], Statistics.ByPlayer(events, players))[1].Rows;
        var teamOf = players.GroupBy(p => $"{p.Number} {p.Name}")
            .ToDictionary(g => g.Key, g => g.First().TeamId == opponentTeamId ? opponent : our);
        if (codes is not null)
        {
            // Semua pemain lineup tampil, tim kita dulu, walau belum punya tag.
            var known = byPlayer.ToDictionary(r => r[0]);
            var roster = players.OrderBy(p => p.TeamId == opponentTeamId).ThenBy(p => p.Number)
                .Select(p => $"{p.Number} {p.Name}").Distinct().ToList();
            byPlayer = [.. roster.Select(n => known.GetValueOrDefault(n) ?? [n, "0", "0", "0", "", "0"]),
                .. byPlayer.Where(r => !roster.Contains(r[0]))];
        }

        return
        [
            byCode,
            new("Pemain", ["Pemain", "Tim", .. Titles],
                [.. byPlayer.Select(r => new List<string>([r[0], teamOf.GetValueOrDefault(r[0], our), .. r.Skip(1)]))])
        ];
    }

    // Urutan template dulu, lalu kode lain yang ada di data.
    private static List<string> Ordered(IReadOnlyList<string>? codes, IEnumerable<string> found)
    {
        var rest = found.Distinct().Order().ToList();
        return codes is null ? rest : [.. codes.Distinct(), .. rest.Except(codes)];
    }

    public static List<string> MatrixTemplateHeaders(string our, string opponent) =>
        ["Kode", .. new[] { our, opponent }.SelectMany(t => new[] { "Babak 1", "Babak 2", "Total" }.Select(c => $"{t}: {c}"))];
}
