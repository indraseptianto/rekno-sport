using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using ReknoSport.Domain;

namespace ReknoSport.Reports;

/// <summary>Laporan tim dan per pemain (PRD STA-04). Font diambil dari Windows.</summary>
public static class PdfReport
{
    public static void Save(ReportData data, string path)
    {
        if (OperatingSystem.IsWindows()) GlobalFontSettings.UseWindowsFontsUnderWindows = true;

        var document = new Document();
        document.Styles[StyleNames.Normal]!.Font.Name = "Arial";
        document.Styles[StyleNames.Normal]!.Font.Size = 10;
        var section = document.AddSection();

        var logos = new[] { data.OurLogo, data.OpponentLogo }.Where(File.Exists).ToList();
        if (logos.Count > 0)
        {
            var line = section.AddParagraph();
            foreach (var logo in logos)
            {
                var image = line.AddImage(logo);
                image.LockAspectRatio = true;
                image.Height = Unit.FromCentimeter(2);
                line.AddSpace(4);
            }
        }
        Heading(section, data.Title, 16);
        section.AddParagraph(data.Subtitle);

        var possession = Statistics.Possession(data.Events, data.Codes);
        if (possession.Count > 0)
            section.AddParagraph(string.Join("    ", possession.Select(p => $"{p.Name}: {p.Percent:0}%")));

        Heading(section, "Ringkasan per kode", 12);
        Table(section, "Kode", Statistics.ByCode(data.Events));

        if (File.Exists(data.PitchImage))
        {
            Heading(section, "Peta lokasi", 12);
            var map = section.AddParagraph().AddImage(data.PitchImage);
            map.LockAspectRatio = true;
            map.Width = Unit.FromCentimeter(15);
        }

        var players = Statistics.ByPlayer(data.Events, data.Players);
        if (players.Count > 0)
        {
            Heading(section, "Ringkasan per pemain", 12);
            Table(section, "Pemain", players);
            foreach (var player in data.Players)
            {
                var own = data.Events.Where(e => e.PlayerIds.Contains(player.Id)).ToList();
                if (own.Count == 0) continue;
                Heading(section, $"{player.Number} {player.Name}", 12);
                Table(section, "Kode", Statistics.ByCode(own));
            }
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(path);
    }

    /// <summary>Laporan satu pemain: ringkasan, peta lokasi, dan daftar klipnya.</summary>
    public static void SavePlayer(ReportData data, Player player, string teamName, string path)
    {
        if (OperatingSystem.IsWindows()) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        var own = data.Events.Where(e => e.PlayerIds.Contains(player.Id))
            .OrderBy(e => data.Periods.FirstOrDefault(p => p.VideoId == e.VideoId)?.Number ?? 0)
            .ThenBy(e => e.StartMs).ToList();

        var document = new Document();
        document.Styles[StyleNames.Normal]!.Font.Name = "Arial";
        document.Styles[StyleNames.Normal]!.Font.Size = 10;
        var section = document.AddSection();
        Heading(section, $"{player.Number} {player.Name}", 18);
        section.AddParagraph(string.Join("  |  ",
            new[] { teamName, player.Position }.Where(t => t.Length > 0)));
        section.AddParagraph($"{data.Title}   {data.Subtitle}");
        section.AddParagraph($"{own.Count} klip");

        if (own.Count > 0)
        {
            Heading(section, "Ringkasan per kode", 12);
            Table(section, "Kode", Statistics.ByCode(own));
        }
        if (File.Exists(data.PitchImage))
        {
            Heading(section, "Peta lokasi", 12);
            var map = section.AddParagraph().AddImage(data.PitchImage);
            map.LockAspectRatio = true;
            map.Width = Unit.FromCentimeter(15);
        }
        if (own.Count > 0)
        {
            Heading(section, "Daftar klip", 12);
            var table = section.AddTable();
            table.Borders.Width = 0.5;
            foreach (var width in new[] { 1.6, 1.8, 3.5, 3.5, 5.6 }) table.AddColumn(Unit.FromCentimeter(width));
            var header = table.AddRow();
            header.HeadingFormat = true;
            header.Format.Font.Bold = true;
            Fill(header, "Menit", "Video", "Kode", "Label", "Catatan");
            foreach (var e in own)
                Fill(table.AddRow(),
                    MatchClock.Minute(data.Periods, e) is { } minute ? $"{minute}'" : "-",
                    $"{e.StartMs / 60000:00}:{e.StartMs / 1000 % 60:00}", e.Code,
                    string.Join(", ", e.Labels.Select(l => l.Text)), e.Note);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(path);
    }

    private static void Heading(Section section, string text, int size)
    {
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Size = size;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.SpaceBefore = 10;
        paragraph.Format.SpaceAfter = 4;
        paragraph.Format.KeepWithNext = true;
    }

    private static void Table(Section section, string first, List<SummaryRow> rows)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        foreach (var width in new[] { 6.0, 2, 2, 2, 2.5 }) table.AddColumn(Unit.FromCentimeter(width));
        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Format.Font.Bold = true;
        Fill(header, first, "Jumlah", "Berhasil", "Gagal", "% Berhasil");
        foreach (var r in rows)
            Fill(table.AddRow(), r.Name, r.Count.ToString(), r.Success.ToString(), r.Fail.ToString(),
                r.SuccessPercent is { } percent ? $"{percent:0}%" : "-");
    }

    private static void Fill(Row row, params string[] cells)
    {
        for (var i = 0; i < cells.Length; i++) row.Cells[i].AddParagraph(cells[i]);
    }
}
