using System.Globalization;

namespace ReknoSport.Domain;

public sealed record LineupRow(
    bool Opponent, int Number, string Name, string Position, string Status, int? On, int? Off);

/// <summary>Susunan pemain sebagai tabel, untuk impor dan ekspor Excel atau JSON.</summary>
public static class LineupTable
{
    public const string Name = "Lineup";
    public static readonly string[] Headers = ["Tim", "Nomor", "Nama", "Posisi", "Status", "Masuk", "Keluar"];

    public static StatTable Build(IEnumerable<LineupRow> rows, string our, string opponent) => new(
        Name, [.. Headers],
        [.. rows.Select(r => new List<string>
        {
            r.Opponent ? opponent : our, r.Number.ToString(CultureInfo.InvariantCulture), r.Name, r.Position,
            r.Status, r.On?.ToString(CultureInfo.InvariantCulture) ?? "", r.Off?.ToString(CultureInfo.InvariantCulture) ?? ""
        })]);

    public static List<LineupRow> Read(IReadOnlyList<StatTable> tables, string our, string opponent)
    {
        var table = tables.FirstOrDefault(t => t.Name.Equals(Name, StringComparison.OrdinalIgnoreCase))
            ?? (tables.Count == 1 ? tables[0] : null)
            ?? throw new FormatException("Tidak ada lembar \"Lineup\". Pakai tombol Template.");
        int Column(string name) => table.Headers.FindIndex(h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
        var columns = Headers.Select(Column).ToArray();
        if (columns[1] < 0 || columns[2] < 0) throw new FormatException("Kolom \"Nomor\" dan \"Nama\" wajib ada.");

        var result = new List<LineupRow>();
        for (var i = 0; i < table.Rows.Count; i++)
        {
            string Cell(int c) => columns[c] >= 0 && columns[c] < table.Rows[i].Count
                ? (table.Rows[i][columns[c]] ?? "").Trim() : "";
            if (Cell(2).Length == 0) continue;
            int? Number(int c)
            {
                if (Cell(c).Length == 0) return null;
                return int.TryParse(Cell(c), out var n) && n >= 0 ? n
                    : throw new FormatException($"Baris {i + 2}, kolom {Headers[c]}: \"{Cell(c)}\" bukan angka.");
            }
            var team = Cell(0);
            var other = team.Equals(opponent, StringComparison.OrdinalIgnoreCase) ||
                        team.Equals("Lawan", StringComparison.OrdinalIgnoreCase);
            if (!other && team.Length > 0 && !team.Equals(our, StringComparison.OrdinalIgnoreCase) &&
                !team.Equals("Kita", StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"Baris {i + 2}: tim \"{team}\" tidak dikenal. Isi {our}, {opponent}, Kita, atau Lawan.");
            var status = Cell(4).ToLowerInvariant() switch
            {
                "starter" or "inti" => "Starter",
                "cadangan" or "sub" or "bench" => "Cadangan",
                _ => ""
            };
            result.Add(new LineupRow(other,
                Number(1) ?? throw new FormatException($"Baris {i + 2}: nomor punggung kosong."),
                Cell(2), Cell(3), status, Number(5), Number(6)));
        }
        return result.Count > 0 ? result : throw new FormatException("Filenya belum diisi pemain.");
    }
}
