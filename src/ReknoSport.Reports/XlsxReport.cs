using ClosedXML.Excel;
using ReknoSport.Domain;

namespace ReknoSport.Reports;

/// <summary>Lembar Event (satu baris per event, PRD STA-05) dan dua lembar ringkasan.</summary>
public static class XlsxReport
{
    public static void Save(ReportData data, string path)
    {
        using var book = new XLWorkbook();
        var events = book.Worksheets.Add("Event");
        Header(events, "Menit", "Kode", "Tim", "Mulai (detik)", "Selesai (detik)", "Label",
            "Favorit", "Nilai", "Catatan", "Pemain", "X", "Y", "X akhir", "Y akhir");
        var names = data.Players.ToDictionary(p => p.Id, p => $"{p.Number} {p.Name}");
        var row = 2;
        foreach (var e in data.Events)
        {
            if (MatchClock.Minute(data.Periods, e) is { } minute) events.Cell(row, 1).Value = minute;
            // Nilai teks selalu disimpan sebagai teks, tidak pernah sebagai rumus.
            events.Cell(row, 2).Value = e.Code;
            events.Cell(row, 3).Value = e.Team;
            events.Cell(row, 4).Value = e.StartMs / 1000.0;
            events.Cell(row, 5).Value = e.EndMs / 1000.0;
            events.Cell(row, 6).Value = string.Join("; ", e.Labels.Select(l => $"{l.Group}={l.Text}"));
            events.Cell(row, 7).Value = e.IsFavorite ? "ya" : "";
            events.Cell(row, 8).Value = e.Rating == Rating.None ? "" : e.Rating.ToString();
            events.Cell(row, 9).Value = e.Note;
            events.Cell(row, 10).Value = string.Join("; ",
                e.PlayerIds.Where(names.ContainsKey).Select(id => names[id]));
            if (e.Location is { } a) { events.Cell(row, 11).Value = a.X; events.Cell(row, 12).Value = a.Y; }
            if (e.EndLocation is { } b) { events.Cell(row, 13).Value = b.X; events.Cell(row, 14).Value = b.Y; }
            row++;
        }
        events.Columns().AdjustToContents(1, 200);

        Summary(book.Worksheets.Add("Ringkasan kode"), "Kode", Statistics.ByCode(data.Events));
        Summary(book.Worksheets.Add("Ringkasan pemain"), "Pemain", Statistics.ByPlayer(data.Events, data.Players));
        book.SaveAs(path);
    }

    private static void Header(IXLWorksheet sheet, params string[] titles)
    {
        for (var i = 0; i < titles.Length; i++) sheet.Cell(1, i + 1).Value = titles[i];
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
    }

    private static void Summary(IXLWorksheet sheet, string first, List<SummaryRow> rows)
    {
        Header(sheet, first, "Jumlah", "Berhasil", "Gagal", "% Berhasil", "Durasi (detik)");
        var row = 2;
        foreach (var r in rows)
        {
            sheet.Cell(row, 1).Value = r.Name;
            sheet.Cell(row, 2).Value = r.Count;
            sheet.Cell(row, 3).Value = r.Success;
            sheet.Cell(row, 4).Value = r.Fail;
            if (r.SuccessPercent is { } percent) sheet.Cell(row, 5).Value = Math.Round(percent, 1);
            sheet.Cell(row, 6).Value = r.DurationMs / 1000.0;
            row++;
        }
        sheet.Columns().AdjustToContents(1, 200);
    }
}
