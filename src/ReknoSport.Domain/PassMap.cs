using System.Globalization;

namespace ReknoSport.Domain;

/// <summary>Satu operan. Team "Kita" atau "Lawan"; Player kosong berarti tidak disebut.</summary>
public sealed record Pass(string Team, string Player, PitchPoint From, PitchPoint To, string Result);

public static class PassMap
{
    public const string Panel = "Operan";
    public const string Accurate = "Akurat", Key = "Umpan kunci", Failed = "Gagal";
    public static readonly string[] Results = [Accurate, Key, Failed];
    private static readonly string[] Headers = ["Tim", "Pemain", "X", "Y", "X akhir", "Y akhir", "Hasil"];

    public static StatTable ToTable(IEnumerable<Pass> passes, string our, string opponent) => new(
        Panel, [.. Headers], [.. passes.Select(p => Row(p, our, opponent))]);

    private static List<string> Row(Pass p, string our, string opponent) =>
    [
        p.Team == "Lawan" ? opponent : our, p.Player,
        Text(p.From.X), Text(p.From.Y), Text(p.To.X), Text(p.To.Y), p.Result
    ];

    /// <summary>Melempar <see cref="FormatException"/> yang menunjuk baris yang salah.</summary>
    public static List<Pass> FromTable(StatTable table, string our, string opponent)
    {
        var columns = Headers.Select(h => table.Headers.FindIndex(
            x => x.Trim().Equals(h, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (new[] { 2, 3, 4, 5 }.Any(i => columns[i] < 0))
            throw new FormatException("Kolom X, Y, X akhir, dan Y akhir wajib ada. Pakai tombol Template.");

        var passes = new List<Pass>();
        for (var r = 0; r < table.Rows.Count; r++)
        {
            string Cell(int i) => columns[i] >= 0 && columns[i] < table.Rows[r].Count
                ? (table.Rows[r][columns[i]] ?? "").Trim() : "";
            // Baris contoh di template yang tidak diisi dilewati.
            if (Enumerable.Range(2, 4).All(i => Cell(i).Length == 0)) continue;
            double Number(int i) =>
                StatPanels.Number(Cell(i)) is { } v && v <= 1 ? v
                    : throw new FormatException($"Baris {r + 2}, kolom {Headers[i]}: isi angka 0 sampai 1.");
            var team = Cell(0);
            bool Is(string value) => team.Equals(value, StringComparison.OrdinalIgnoreCase);
            var side = team.Length == 0 || Is("Kita") || Is(our) ? "Kita"
                : Is("Lawan") || Is(opponent) ? "Lawan"
                : throw new FormatException($"Baris {r + 2}: tim \"{team}\" bukan {our} atau {opponent}.");
            var result = Cell(6).Length == 0 ? Accurate
                : Results.FirstOrDefault(x => x.Equals(Cell(6), StringComparison.OrdinalIgnoreCase))
                  ?? throw new FormatException($"Baris {r + 2}: hasil diisi {string.Join(", ", Results)}.");
            passes.Add(new Pass(side, Cell(1), new PitchPoint(Number(2), Number(3)),
                new PitchPoint(Number(4), Number(5)), result));
        }
        return passes;
    }

    /// <summary>Event yang punya titik awal dan tujuan dijadikan operan.</summary>
    public static List<Pass> FromEvents(IEnumerable<MatchEvent> events, IReadOnlyList<Player> players) =>
        [.. events.Where(e => e.Location is not null && e.EndLocation is not null).Select(e =>
        {
            var player = players.FirstOrDefault(p => e.PlayerIds.Contains(p.Id));
            return new Pass(e.Team == "Lawan" ? "Lawan" : "Kita",
                player is null ? "" : $"{player.Number} {player.Name}", e.Location!, e.EndLocation!,
                e.Labels.Any(l => l.Text == "Gagal") ? Failed : Accurate);
        })];

    /// <summary>Menambahkan tanpa menggandakan operan yang persis sama.</summary>
    public static List<Pass> Merge(IReadOnlyList<Pass> current, IEnumerable<Pass> added)
    {
        var seen = current.Select(Identity).ToHashSet();
        return [.. current, .. added.Where(p => seen.Add(Identity(p)))];
    }

    private static string Identity(Pass p) => string.Join('|', Row(p, "Kita", "Lawan"));

    private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
