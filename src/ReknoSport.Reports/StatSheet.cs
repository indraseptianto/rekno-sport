using System.Text.Json;
using ClosedXML.Excel;
using ReknoSport.Domain;

namespace ReknoSport.Reports;

/// <summary>Tabel statistik dalam Excel atau JSON, dipilih dari akhiran nama file.</summary>
public static class StatSheet
{
    private const string Help = "Petunjuk";

    private sealed record FileContent(string App, List<StatTable> Tables);

    public static void Save(IReadOnlyList<StatTable> tables, string path, string help = "")
    {
        if (IsJson(path))
        {
            File.WriteAllText(path, JsonSerializer.Serialize(
                new FileContent("Rekno Sport", [.. tables]), new JsonSerializerOptions { WriteIndented = true }));
            return;
        }
        using var book = new XLWorkbook();
        foreach (var table in tables)
        {
            var sheet = book.Worksheets.Add(table.Name);
            for (var c = 0; c < table.Headers.Count; c++) sheet.Cell(1, c + 1).Value = table.Headers[c];
            for (var r = 0; r < table.Rows.Count; r++)
                for (var c = 0; c < table.Rows[r].Count; c++)
                {
                    var text = table.Rows[r][c];
                    if (text.Length == 0) continue;
                    // Teks selalu disimpan sebagai teks, tidak pernah sebagai rumus.
                    if (c > 0 && StatPanels.Number(text) is { } number) sheet.Cell(r + 2, c + 1).Value = number;
                    else sheet.Cell(r + 2, c + 1).Value = text;
                }
            sheet.Row(1).Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents(1, 200);
        }
        if (help.Length > 0)
        {
            var sheet = book.Worksheets.Add(Help);
            sheet.Cell(1, 1).Value = help;
        }
        book.SaveAs(path);
    }

    public static List<StatTable> Load(string path)
    {
        if (IsJson(path))
        {
            var content = JsonSerializer.Deserialize<FileContent>(File.ReadAllText(path).TrimStart('\uFEFF'));
            if (content?.Tables is null || content.Tables.Any(t => t?.Name is null || t.Headers is null ||
                    t.Rows is null || t.Headers.Contains(null!) || t.Rows.Any(r => r is null)))
                throw new FormatException("Ini bukan file statistik Rekno Sport.");
            return content.Tables;
        }
        using var book = new XLWorkbook(path);
        var tables = new List<StatTable>();
        foreach (var sheet in book.Worksheets.Where(s => s.Name != Help))
        {
            var width = sheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (width == 0) continue;
            List<string> Read(IXLRow row) => Enumerable.Range(1, width).Select(c => Text(row.Cell(c))).ToList();
            tables.Add(new StatTable(sheet.Name, Read(sheet.Row(1)),
                [.. sheet.RowsUsed().Where(r => r.RowNumber() > 1).Select(Read)]));
        }
        return tables;
    }

    private static bool IsJson(string path) =>
        Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase);

    private static string Text(IXLCell cell) => cell.Value.IsNumber
        ? cell.Value.GetNumber().ToString(System.Globalization.CultureInfo.InvariantCulture)
        : cell.GetString();
}
