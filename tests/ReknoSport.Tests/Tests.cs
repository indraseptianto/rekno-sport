using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Interop;
using Xunit;

namespace ReknoSport.Tests;

public class Tests
{
    private static CodeButton Code(string name) => FootballTemplate.Default.Single(c => c.Name == name);

    [Fact]
    public void Tag_instan_memakai_lead_lag_dan_dipotong_di_batas_video()
    {
        var s = new TaggingSession { DurationMs = 60_000 };
        s.Press(Code("Gol"), 2_000);
        s.Press(Code("Gol"), 58_000);
        Assert.Equal((0L, 7_000L), (s.Events[0].StartMs, s.Events[0].EndMs));
        Assert.Equal((53_000L, 60_000L), (s.Events[1].StartMs, s.Events[1].EndMs));
    }

    [Fact]
    public void Grup_eksklusif_menutup_rekaman_lain()
    {
        var s = new TaggingSession();
        s.Press(Code("Penguasaan Kita"), 1_000);
        s.Press(Code("Penguasaan Lawan"), 9_000);
        var closed = Assert.Single(s.Events);
        Assert.Equal("Penguasaan Kita", closed.Code);
        Assert.Equal(9_000, closed.EndMs);
        Assert.Equal(["Penguasaan Lawan"], s.Recording);
        s.StopAll(12_000);
        Assert.Equal(2, s.Events.Count);
        Assert.Empty(s.Recording);
    }

    [Fact]
    public void Rekaman_dibuang_bila_dihentikan_sebelum_titik_mulai_atau_dibatalkan()
    {
        var s = new TaggingSession();
        s.Press(Code("Penguasaan Kita"), 10_000);
        s.Press(Code("Penguasaan Kita"), 4_000);
        s.Press(Code("Penguasaan Kita"), 20_000);
        s.CancelLastRecording();
        Assert.Empty(s.Events);
        Assert.Empty(s.Recording);
    }

    [Fact]
    public void Undo_redo_dan_label_hasil_saling_menggantikan()
    {
        var s = new TaggingSession();
        s.Press(Code("Duel"), 30_000);
        var id = s.Events[0].Id;
        s.SetLabel(id, new("Hasil", "Berhasil"));
        s.SetLabel(id, new("Hasil", "Gagal"));
        Assert.Equal("Gagal", Assert.Single(s.Events[0].Labels).Text);
        Assert.True(s.Undo());
        Assert.Equal("Berhasil", s.Events[0].Labels[0].Text);
        Assert.True(s.Redo());
        s.Delete(id);
        Assert.Empty(s.Events);
        Assert.True(s.Undo());
        Assert.Single(s.Events);
    }

    [Fact]
    public void Menit_pertandingan_per_babak()
    {
        Period[] periods = [new(1, 60_000, 0), new(2, 3_600_000, 2_700_000)];
        Assert.Null(MatchClock.Minute(periods, 1_000));
        Assert.Equal(1, MatchClock.Minute(periods, 60_000));
        Assert.Equal(46, MatchClock.Minute(periods, 3_600_000));
    }

    [Fact]
    public void Xml_bolak_balik_mempertahankan_data()
    {
        var s = new TaggingSession();
        s.Press(Code("Build-up"), 754_200, "Kita");
        s.SetLabel(s.Events[0].Id, new("Hasil", "Berhasil"));
        var back = Assert.Single(SportscodeXml.Import(SportscodeXml.Export(s.Events, FootballTemplate.Default)));
        Assert.Equal((749_200L, 759_200L, "Build-up", "Kita"), (back.StartMs, back.EndMs, back.Code, back.Team));
        Assert.Equal(new EventLabel("Hasil", "Berhasil"), Assert.Single(back.Labels));
    }

    [Fact]
    public void Csv_meng_escape_koma_dan_rumus()
    {
        var e = new MatchEvent { Id = Guid.NewGuid(), Code = "=1+1", StartMs = 0, EndMs = 1000, Team = "A,B" };
        Assert.Contains(",'=1+1,\"A,B\",0,1,", CsvExport.Build([e], []));
    }

    [Fact]
    public void Penyimpanan_bertahan_setelah_dibuka_lagi()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        try
        {
            var store = new ProjectStore(path);
            var s = new TaggingSession();
            s.Press(Code("Gol"), 10_000, "Kita");
            s.Press(Code("Duel"), 20_000);
            store.SaveEvents(s.Events);
            s.SetLabel(s.Events[0].Id, new("Hasil", "Berhasil"));
            s.Delete(s.Events[1].Id);
            store.SaveEvents(s.Events);
            store.SetPeriod(new(1, 5_000, 0));
            store.SetPeriod(new(1, 6_000, 0));

            var reopened = new ProjectStore(path);
            var saved = Assert.Single(reopened.LoadEvents());
            Assert.Equal("Berhasil", Assert.Single(saved.Labels).Text);
            Assert.Equal(6_000, Assert.Single(reopened.LoadPeriods()).KickoffVideoMs);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
