using ReknoSport.Domain;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public sealed class Feedback5Tests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno7").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static MatchEvent Event(string code, string team) => new()
    {
        Id = Guid.NewGuid(), Code = code, Team = team, StartMs = 0, EndMs = 1_000
    };

    [Fact]
    public void Dua_tim_dan_semua_kode_tampil_walau_belum_ada_tag()
    {
        var home = Guid.NewGuid();
        var away = Guid.NewGuid();
        Player[] players =
        [
            new() { Id = Guid.NewGuid(), TeamId = away, Number = 9, Name = "B" },
            new() { Id = Guid.NewGuid(), TeamId = home, Number = 7, Name = "A" }
        ];
        MatchEvent[] events = [Event("Duel", "Kita")];
        string[] codes = ["Tembakan", "Duel"];

        var matrix = TeamTables.BuildMatrix(events, MatrixColumns.Label, players, [], "Chelsea", "Liverpool", codes);
        Assert.Equal(["Tembakan", "Duel"], matrix.Rows);
        Assert.Equal(["Chelsea: Total", "Liverpool: Total"], matrix.Columns);
        Assert.Equal(["Tembakan", "0", "0"], StatPanels.FromMatrix(matrix).Rows[0]);

        var tables = TeamTables.Summary(events, players, away, "Chelsea", "Liverpool", codes);
        Assert.Equal(["Tembakan", "Duel"], tables[0].Rows.Select(r => r[0]));
        Assert.Equal(["7 A", "9 B"], tables[1].Rows.Select(r => r[0]));
        Assert.Equal(["Chelsea", "Liverpool"], tables[1].Rows.Select(r => r[1]));
        // Tabel hasil hitungan lolos pemeriksaan yang dipakai saat menyimpan hasil edit.
        Assert.Equal(2, StatPanels.Check(StatPanels.Summary, tables).Count);
    }

    [Fact]
    public void Pass_map_bolak_balik_lewat_file_tanpa_ganda()
    {
        Pass[] passes =
        [
            new("Kita", "7 A", new(0.1, 0.2), new(0.6, 0.4), PassMap.Key),
            new("Lawan", "", new(0.9, 0.9), new(0.5, 0.5), PassMap.Failed)
        ];
        foreach (var type in new[] { "xlsx", "json" })
        {
            var path = Path.Combine(_folder, $"operan.{type}");
            StatSheet.Save([PassMap.ToTable(passes, "Chelsea", "Liverpool")], path);
            var loaded = PassMap.FromTable(StatSheet.Load(path)[0], "Chelsea", "Liverpool");
            Assert.Equal(passes, loaded);
            Assert.Equal(2, PassMap.Merge(passes, loaded).Count);
        }
    }

    [Fact]
    public void Pass_map_menolak_isian_salah()
    {
        var table = PassMap.ToTable([new("Kita", "", new(0, 0), new(1, 1), PassMap.Accurate)], "A", "B");
        table.Rows[0][2] = "45";
        Assert.Contains("Baris 2", Assert.Throws<FormatException>(() => PassMap.FromTable(table, "A", "B")).Message);
        table.Rows[0][2] = "0";
        table.Rows[0][0] = "Arsenal";
        Assert.Throws<FormatException>(() => PassMap.FromTable(table, "A", "B"));
    }

    [Fact]
    public void Pass_map_diambil_dari_event_yang_punya_tujuan()
    {
        var passed = Event("Progresi", "Lawan") with
        {
            Location = new(0.2, 0.2), EndLocation = new(0.4, 0.4), Labels = [new EventLabel("Hasil", "Gagal")]
        };
        var pass = Assert.Single(PassMap.FromEvents([passed, Event("Duel", "Kita")], []));
        Assert.Equal(("Lawan", PassMap.Failed), (pass.Team, pass.Result));
    }
}
