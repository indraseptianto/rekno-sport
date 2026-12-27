using ReknoSport.Domain;
using ReknoSport.Export;
using Xunit;

namespace ReknoSport.Tests;

public class M2Tests
{
    private static MatchEvent Event(string code, long start, long end, string? outcome = null, params Guid[] players) => new()
    {
        Id = Guid.NewGuid(), Code = code, StartMs = start, EndMs = end, PlayerIds = players,
        Labels = outcome is null ? [] : [new("Hasil", outcome)]
    };

    [Fact]
    public void Persentase_berhasil_mengabaikan_event_tanpa_hasil()
    {
        var row = Assert.Single(Statistics.ByCode(
            [Event("Duel", 0, 1_000, "Berhasil"), Event("Duel", 0, 1_000, "Gagal"),
             Event("Duel", 0, 1_000, "Berhasil"), Event("Duel", 0, 1_000)]));
        Assert.Equal((4, 2, 1), (row.Count, row.Success, row.Fail));
        Assert.Equal(67, (int)Math.Round(row.SuccessPercent!.Value));
    }

    [Fact]
    public void Penguasaan_hanya_bila_kode_kontinu_dipakai()
    {
        var codes = FootballTemplate.Default;
        Assert.Empty(Statistics.Possession([Event("Duel", 0, 1_000)], codes));
        var result = Statistics.Possession(
            [Event("Penguasaan Kita", 0, 30_000), Event("Penguasaan Lawan", 30_000, 40_000)], codes);
        Assert.Equal(75, (int)result[0].Percent);
    }

    [Fact]
    public void Matrix_pemain_dan_total()
    {
        var player = new Player { TeamId = Guid.NewGuid(), Name = "Andi", Number = 7 };
        var matrix = Statistics.BuildMatrix(
            [Event("Gol", 0, 1, null, player.Id), Event("Gol", 0, 1)], MatrixColumns.Player, [player], []);
        Assert.Equal(["7 Andi", "Total"], matrix.Columns);
        Assert.Equal(1, matrix.Cells[("Gol", "7 Andi")].Count);
        Assert.Equal(2, matrix.Cells[("Gol", "Total")].Count);
    }

    [Fact]
    public void Playlist_menyalin_event_dan_bisa_diurutkan()
    {
        var e = Event("Gol", 1_000, 2_000);
        var list = new Playlist
        {
            MatchId = Guid.NewGuid(), Name = "a",
            Items = [PlaylistItem.From(e, [], []), PlaylistItem.From(e, [], []) with { Title = "kedua" }]
        };
        Assert.Equal("kedua", list.Move(1, 0).Items[0].Title);
        Assert.Equal("Gol", list.Move(1, 5).Items[0].Title);
    }

    [Fact]
    public void Teks_overlay_dan_nama_file_aman()
    {
        var item = new PlaylistItem { Title = "Gol", Minute = 12, Players = "7 Andi", Note = "rahasia" };
        var options = new ExportOptions { OutputFolder = "x" };
        Assert.Equal("12'  |  Gol  |  7 Andi", VideoExporter.Overlay(item, options));
        Assert.EndsWith("\nrahasia", VideoExporter.Overlay(item, options with { ShowNote = true }));
        Assert.Equal("a_b_c", VideoExporter.SafeName("a/b:c. "));
        Assert.Equal("klip", VideoExporter.SafeName(".."));
    }
}
