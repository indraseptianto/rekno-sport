using System.Globalization;

namespace ReknoSport.Domain;

/// <summary>Satu tabel statistik; isi sel disimpan sebagai teks, angka memakai titik desimal.</summary>
public sealed record StatTable(string Name, List<string> Headers, List<List<string>> Rows);

/// <summary>Bentuk tabel tiap panel statistik, dipakai untuk ekspor, template, dan impor.</summary>
public static class StatPanels
{
    public const string Matrix = "Matrix";
    public const string Summary = "Ringkasan";
    public const string Map = "Peta";

    private static readonly string[] SummaryTitles = ["Jumlah", "Berhasil", "Gagal", "% Berhasil", "Durasi (detik)"];
    private static readonly string[] MapTitles = ["Kode", "Tim", "X", "Y", "X akhir", "Y akhir"];

    public static StatTable FromMatrix(Domain.Matrix matrix) => new(
        Matrix, ["Kode", .. matrix.Columns],
        [.. matrix.Rows.Select(r => new List<string>(
            [r, .. matrix.Columns.Select(c => matrix.Cells.TryGetValue((r, c), out var e) ? Text(e.Count) : "")]))]);

    public static List<StatTable> FromSummary(IEnumerable<SummaryRow> codes, IEnumerable<SummaryRow> players)
    {
        static StatTable Table(string first, IEnumerable<SummaryRow> rows) => new(
            first, [first, .. SummaryTitles],
            [.. rows.Select(r => new List<string>
            {
                r.Name, Text(r.Count), Text(r.Success), Text(r.Fail),
                r.SuccessPercent is { } p ? Text(Math.Round(p, 1)) : "", Text(r.DurationMs / 1000.0)
            })]);
        return [Table("Kode", codes), Table("Pemain", players)];
    }

    public static StatTable FromEvents(IEnumerable<MatchEvent> events) => new(
        Map, [.. MapTitles],
        [.. events.Where(e => e.Location is not null).Select(e => new List<string>
        {
            e.Code, e.Team, Text(e.Location!.X), Text(e.Location.Y),
            e.EndLocation is { } a ? Text(a.X) : "", e.EndLocation is { } b ? Text(b.Y) : ""
        })]);

    /// <summary>Titik impor sebagai event tanpa waktu, hanya untuk digambar di peta.</summary>
    public static List<MatchEvent> ToEvents(StatTable table)
    {
        int Column(string name) => table.Headers.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        var (code, team, x, y, endX, endY) =
            (Column("Kode"), Column("Tim"), Column("X"), Column("Y"), Column("X akhir"), Column("Y akhir"));
        string Cell(List<string> row, int i) => i >= 0 && i < row.Count ? row[i].Trim() : "";
        return [.. table.Rows.Select(row =>
        {
            PitchPoint? Point(int px, int py) =>
                Number(Cell(row, px)) is { } a && Number(Cell(row, py)) is { } b && a is >= 0 and <= 1 && b is >= 0 and <= 1
                    ? new(a, b) : null;
            return new MatchEvent
            {
                Id = Guid.NewGuid(), Code = Cell(row, code), Team = Cell(row, team),
                StartMs = 0, EndMs = 1, Location = Point(x, y), EndLocation = Point(endX, endY)
            };
        })];
    }

    public static double? Number(string text) =>
        double.TryParse(text.Trim().TrimEnd('%').Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Memeriksa tabel dari file untuk satu panel dan merapikannya. Melempar
    /// <see cref="FormatException"/> dengan pesan yang menunjuk tempat salahnya.
    /// </summary>
    public static List<StatTable> Check(string panel, IReadOnlyList<StatTable> tables)
    {
        string[] wanted = panel == Summary ? ["Kode", "Pemain"] : [panel];
        var found = tables.Where(t => wanted.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        // File buatan sendiri dengan satu lembar bernama lain tetap diterima.
        if (found.Count == 0 && tables.Count == 1)
        {
            var only = tables[0];
            var name = panel == Summary
                ? wanted.FirstOrDefault(w => w.Equals(only.Headers.FirstOrDefault(), StringComparison.OrdinalIgnoreCase))
                : panel;
            if (name is not null) found = [only with { Name = name }];
        }
        if (found.Count == 0)
            throw new FormatException($"Tidak ada tabel \"{string.Join("\" atau \"", wanted)}\". Pakai tombol Template.");

        var result = new List<StatTable>();
        foreach (var table in found)
        {
            var name = wanted.First(w => w.Equals(table.Name, StringComparison.OrdinalIgnoreCase));
            var first = panel == Summary ? name : "Kode";
            if (table.Headers.Count == 0 || !table.Headers[0].Trim().Equals(first, StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"Tabel {name}: kolom pertama harus \"{first}\".");
            if (panel == Map && !new[] { "X", "Y" }.All(h => table.Headers.Contains(h, StringComparer.OrdinalIgnoreCase)))
                throw new FormatException("Tabel Peta: kolom \"X\" dan \"Y\" wajib ada.");

            var rows = new List<List<string>>();
            for (var r = 0; r < table.Rows.Count; r++)
            {
                var row = Enumerable.Range(0, table.Headers.Count)
                    .Select(i => i < table.Rows[r].Count ? (table.Rows[r][i] ?? "").Trim() : "").ToList();
                if (row[0].Length == 0) continue;
                for (var c = 1; c < row.Count; c++)
                {
                    if (row[c].Length == 0 || (panel == Map && table.Headers[c].Equals("Tim", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    var value = Number(row[c]) ?? throw new FormatException(
                        $"Tabel {name}, baris {r + 2}, kolom {table.Headers[c]}: \"{row[c]}\" bukan angka.");
                    if (panel == Map && value > 1)
                        throw new FormatException($"Tabel Peta, baris {r + 2}: X dan Y diisi 0 sampai 1.");
                }
                rows.Add(row);
            }
            result.Add(new StatTable(name, [.. table.Headers.Select(h => h.Trim())], rows));
        }
        if (result.All(t => t.Rows.Count == 0)) throw new FormatException("Filenya belum diisi data.");
        return result;
    }

    private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
