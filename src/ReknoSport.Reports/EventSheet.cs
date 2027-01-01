using System.Globalization;
using ClosedXML.Excel;
using ReknoSport.Domain;

namespace ReknoSport.Reports;

/// <summary>
/// Event dalam Excel, satu baris per event. Yang wajib hanya kolom Kode, Mulai, dan Selesai,
/// sehingga file buatan sendiri pun bisa diimpor. Gambar tidak ikut; pakai JSON untuk itu.
/// </summary>
public static class EventSheet
{
    private static readonly string[] Titles =
    [
        "Menit", "Kode", "Tim", "Mulai (detik)", "Selesai (detik)", "Label", "Favorit", "Nilai",
        "Catatan", "Pemain", "X", "Y", "X akhir", "Y akhir", "Video", "Gawang X", "Gawang Y"
    ];

    public static void Save(
        IEnumerable<MatchEvent> events, IReadOnlyList<Period> periods,
        IReadOnlyList<Video> videos, IReadOnlyList<Player> players, string path)
    {
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add("Event");
        for (var i = 0; i < Titles.Length; i++) sheet.Cell(1, i + 1).Value = Titles[i];
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        var names = players.ToDictionary(p => p.Id, p => $"{p.Number} {p.Name}");
        var files = videos.ToDictionary(v => v.Id, v => Path.GetFileName(v.Path));
        var row = 2;
        foreach (var e in events)
        {
            if (MatchClock.Minute(periods, e) is { } minute) sheet.Cell(row, 1).Value = minute;
            // Nilai teks selalu disimpan sebagai teks, tidak pernah sebagai rumus.
            sheet.Cell(row, 2).Value = e.Code;
            sheet.Cell(row, 3).Value = e.Team;
            sheet.Cell(row, 4).Value = e.StartMs / 1000.0;
            sheet.Cell(row, 5).Value = e.EndMs / 1000.0;
            sheet.Cell(row, 6).Value = string.Join("; ", e.Labels.Select(l => $"{l.Group}={l.Text}"));
            sheet.Cell(row, 7).Value = e.IsFavorite ? "ya" : "";
            sheet.Cell(row, 8).Value = e.Rating == Rating.None ? "" : e.Rating.ToString();
            sheet.Cell(row, 9).Value = e.Note;
            sheet.Cell(row, 10).Value = string.Join("; ",
                e.PlayerIds.Where(names.ContainsKey).Select(id => names[id]));
            if (e.Location is { } a) { sheet.Cell(row, 11).Value = a.X; sheet.Cell(row, 12).Value = a.Y; }
            if (e.EndLocation is { } b) { sheet.Cell(row, 13).Value = b.X; sheet.Cell(row, 14).Value = b.Y; }
            sheet.Cell(row, 15).Value = files.GetValueOrDefault(e.VideoId, "");
            if (e.GoalPoint is { } g) { sheet.Cell(row, 16).Value = g.X; sheet.Cell(row, 17).Value = g.Y; }
            row++;
        }
        sheet.Columns().AdjustToContents(1, 200);
        book.SaveAs(path);
    }

    public static List<MatchEvent> Load(
        string path, IReadOnlyList<Video> videos, Guid current, IReadOnlyList<Player> players)
    {
        using var book = new XLWorkbook(path);
        var sheet = book.Worksheets.FirstOrDefault(s => s.Name == "Event") ?? book.Worksheet(1);
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in sheet.Row(1).CellsUsed()) columns.TryAdd(cell.GetString().Trim(), cell.Address.ColumnNumber);

        int? Column(params string[] names) =>
            names.Where(columns.ContainsKey).Select(n => (int?)columns[n]).FirstOrDefault();
        var code = Column("Kode") ?? throw new FormatException("Kolom \"Kode\" tidak ada di baris pertama.");
        var start = Column("Mulai (detik)", "Mulai") ?? throw new FormatException("Kolom \"Mulai\" tidak ada.");
        var end = Column("Selesai (detik)", "Selesai") ?? throw new FormatException("Kolom \"Selesai\" tidak ada.");

        var byName = players.GroupBy(p => $"{p.Number} {p.Name}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        var result = new List<MatchEvent>();
        foreach (var row in sheet.RowsUsed().Where(r => r.RowNumber() > 1))
        {
            string Text(params string[] names) => Column(names) is { } c ? row.Cell(c).GetString().Trim() : "";
            double? Number(string name) =>
                Column(name) is { } c && row.Cell(c).TryGetValue<double>(out var v) && !row.Cell(c).IsEmpty() ? v : null;

            var name = row.Cell(code).GetString().Trim();
            if (name.Length == 0) continue;
            var from = Time(row.Cell(start));
            var to = Time(row.Cell(end));
            if (from is null || to is null || to <= from)
                throw new FormatException($"Baris {row.RowNumber()}: waktu Mulai/Selesai tidak bisa dibaca.");
            var video = Text("Video");
            result.Add(new MatchEvent
            {
                Id = Guid.NewGuid(),
                Code = name,
                Team = Text("Tim"),
                StartMs = from.Value,
                EndMs = to.Value,
                Note = Text("Catatan"),
                IsFavorite = Text("Favorit").Equals("ya", StringComparison.OrdinalIgnoreCase),
                Rating = Enum.TryParse<Rating>(Text("Nilai"), true, out var rating) ? rating : Rating.None,
                Labels = Text("Label").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(l => l.Split('=', 2))
                    .Select(p => p.Length == 2 ? new EventLabel(p[0].Trim(), p[1].Trim()) : new EventLabel("Label", p[0]))
                    .ToList(),
                PlayerIds = Text("Pemain").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(byName.ContainsKey).Select(n => byName[n]).ToList(),
                Location = Number("X") is { } x && Number("Y") is { } y ? new PitchPoint(x, y) : null,
                EndLocation = Number("X akhir") is { } ex && Number("Y akhir") is { } ey ? new PitchPoint(ex, ey) : null,
                GoalPoint = Number("Gawang X") is { } gx && Number("Gawang Y") is { } gy
                    ? GoalMouth.Clamp(new PitchPoint(gx, gy)) : null,
                VideoId = videos.FirstOrDefault(v => string.Equals(Path.GetFileName(v.Path), video,
                    StringComparison.OrdinalIgnoreCase))?.Id ?? current
            });
        }
        return result;
    }

    // Angka berarti detik; teks boleh "mm:ss" atau "j:mm:ss"; sel bertipe waktu dibaca sebagai durasi.
    private static long? Time(IXLCell cell)
    {
        if (cell.Value.IsNumber) return cell.Value.GetNumber() is >= 0 and var n ? (long)Math.Round(n * 1000) : null;
        if (cell.Value.IsTimeSpan) return (long)cell.Value.GetTimeSpan().TotalMilliseconds;
        var text = cell.GetString().Trim().Replace(',', '.');
        if (text.Length == 0) return null;
        double total = 0;
        foreach (var part in text.Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
                return null;
            total = total * 60 + v;
        }
        return (long)Math.Round(total * 1000);
    }
}
