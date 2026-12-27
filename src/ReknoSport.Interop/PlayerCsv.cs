using System.Text;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

/// <summary>
/// Impor pemain (PRD PRJ-02): kolom nomor, nama, posisi. Pemisah koma atau titik koma,
/// baris judul opsional.
/// </summary>
public static class PlayerCsv
{
    public static List<Player> Parse(string text, Guid teamId)
    {
        var lines = text.TrimStart('\uFEFF').Split('\n')
            .Select(l => l.TrimEnd('\r')).ToList();
        var first = lines.FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        var separator = first.Contains(';') ? ';' : ',';

        var players = new List<Player>();
        var seenContent = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            var cells = Split(lines[i], separator);
            var isHeader = !seenContent && !int.TryParse(cells[0], out _);
            seenContent = true;
            if (isHeader) continue;

            if (cells.Count < 2 || !int.TryParse(cells[0], out var number) || cells[1].Length == 0)
                throw new FormatException($"Baris {i + 1}: format harus nomor{separator}nama{separator}posisi.");
            players.Add(new Player
            {
                TeamId = teamId,
                Number = number,
                Name = cells[1],
                Position = cells.Count > 2 ? cells[2] : ""
            });
        }
        return players;
    }

    private static List<string> Split(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == separator && !quoted)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else cell.Append(ch);
        }
        cells.Add(cell.ToString().Trim());
        return cells;
    }
}
