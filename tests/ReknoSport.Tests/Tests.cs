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
        s.SetNote(s.Events[0].Id, "bagus");
        s.ToggleFavorite(s.Events[0].Id);
        var back = Assert.Single(SportscodeXml.Import(SportscodeXml.Export(s.Events, FootballTemplate.Default)));
        Assert.Equal((749_200L, 759_200L, "Build-up", "Kita"), (back.StartMs, back.EndMs, back.Code, back.Team));
        Assert.Equal(new EventLabel("Hasil", "Berhasil"), Assert.Single(back.Labels));
        Assert.Equal(("bagus", true), (back.Note, back.IsFavorite));
    }

    [Fact]
    public void Csv_meng_escape_koma_dan_rumus()
    {
        var e = new MatchEvent { Id = Guid.NewGuid(), Code = "=1+1", StartMs = 0, EndMs = 1000, Team = "A,B" };
        Assert.Contains(",'=1+1,\"A,B\",0,1,", CsvExport.Build([e], []));
    }

    [Fact]
    public void Edit_event_bisa_diundo_dan_tag_terakhir_diingat()
    {
        var s = new TaggingSession { DurationMs = 100_000 };
        s.Press(Code("Gol"), 50_000);
        s.Press(Code("Duel"), 20_000);
        var duel = s.LastCreatedId!.Value;
        Assert.Equal("Duel", s.Events.Single(e => e.Id == duel).Code);

        s.ChangeCode(duel, "Intersep");
        s.SetNote(duel, "  telat menutup  ");
        s.ToggleFavorite(duel);
        s.ToggleRating(duel, Rating.Bad);
        s.AdjustTimes(duel, -1_000, 2_000);
        var e = s.Events[0];
        Assert.Equal(("Intersep", "telat menutup", true, Rating.Bad), (e.Code, e.Note, e.IsFavorite, e.Rating));
        Assert.Equal((14_000L, 27_000L), (e.StartMs, e.EndMs));
        Assert.True(s.Undo());
        Assert.Equal(15_000L, s.Events[0].StartMs);
    }

    [Fact]
    public void Geser_massal_ditolak_bila_keluar_batas()
    {
        var s = new TaggingSession { DurationMs = 100_000 };
        s.Press(Code("Gol"), 6_000);
        Assert.False(s.ShiftAll(-2_000));
        Assert.Equal(1_000L, s.Events[0].StartMs);
        Assert.True(s.ShiftAll(3_000));
        Assert.Equal((4_000L, 14_000L), (s.Events[0].StartMs, s.Events[0].EndMs));
    }

    [Fact]
    public void Filter_gabungan()
    {
        Period[] periods = [new(1, 0, 0), new(2, 3_000_000, 2_700_000)];
        var s = new TaggingSession();
        s.Press(Code("Duel"), 60_000, "Kita");
        s.Press(Code("Duel"), 3_100_000, "Kita");
        s.Press(Code("Gol"), 3_200_000, "Lawan");
        var found = new EventFilter(Code: "Duel", Team: "Kita", Half: 2).Apply(s.Events, periods).ToList();
        Assert.Equal(3_095_000L, Assert.Single(found).StartMs);
        Assert.Equal("Gol", Assert.Single(new EventFilter(MinuteFrom: 49).Apply(s.Events, periods)).Code);
    }

    [Fact]
    public void Template_json_bolak_balik_dan_hotkey_bentrok_ditolak()
    {
        var json = CodeTemplate.Serialize(FootballTemplate.Default);
        Assert.Equal(FootballTemplate.Default.Count, CodeTemplate.Parse(json).Count);

        var clash = CodeTemplate.Serialize([Code("Gol"), Code("Duel") with { Hotkey = 'G' }]);
        var rejected = false;
        try { CodeTemplate.Parse(clash); }
        catch (FormatException) { rejected = true; }
        Assert.True(rejected);
    }

    [Fact]
    public void Geser_massal_hanya_video_aktif_dan_menit_dihitung_per_video()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var s = new TaggingSession { VideoId = first };
        s.Press(Code("Gol"), 10_000);
        s.VideoId = second;
        s.Press(Code("Gol"), 10_000);
        Assert.True(s.ShiftAll(1_000));
        Assert.Equal(5_000L, s.Events.Single(e => e.VideoId == first).StartMs);
        Assert.Equal(6_000L, s.Events.Single(e => e.VideoId == second).StartMs);

        Period[] periods = [new(1, 0, 0, first), new(2, 0, 2_700_000, second)];
        Assert.Equal(46, MatchClock.Minute(periods, s.Events.Single(e => e.VideoId == second)));
        Assert.Equal(second, Assert.Single(new EventFilter(Half: 2).Apply(s.Events, periods)).VideoId);
    }

    [Fact]
    public void Lokasi_dua_titik_lalu_ulang_dan_pemain_bisa_dilepas()
    {
        var s = new TaggingSession();
        s.Press(Code("Duel"), 10_000);
        var id = s.Events[0].Id;
        var player = Guid.NewGuid();
        s.AddPoint(id, new(0.2, 0.3));
        s.AddPoint(id, new(1.5, -1));
        Assert.Equal(new PitchPoint(1, 0), s.Events[0].EndLocation);
        s.AddPoint(id, new(0.5, 0.5));
        Assert.Null(s.Events[0].EndLocation);
        s.TogglePlayer(id, player);
        Assert.Single(new EventFilter(PlayerId: player).Apply(s.Events, []));
        s.TogglePlayer(id, player);
        Assert.Empty(s.Events[0].PlayerIds);
    }

    [Fact]
    public void Pemain_aktif_sesuai_menit()
    {
        var sub = new LineupEntry { MatchId = Guid.NewGuid(), PlayerId = Guid.NewGuid(), OnMinute = 60 };
        var starter = sub with { IsStarter = true, OnMinute = null, OffMinute = 60 };
        Assert.Equal((false, true), (sub.IsActive(59), sub.IsActive(60)));
        Assert.Equal((true, false), (starter.IsActive(59), starter.IsActive(60)));
    }

    [Fact]
    public void Csv_pemain_30_baris_dengan_judul_dan_titik_koma()
    {
        var text = "nomor;nama;posisi\r\n" +
                   string.Join("\r\n", Enumerable.Range(1, 30).Select(i => $"{i};\"Pemain; {i}\";CM"));
        var players = PlayerCsv.Parse(text, Guid.NewGuid());
        Assert.Equal(30, players.Count);
        Assert.Equal("Pemain; 30", players[29].Name);
        var rejected = false;
        try { PlayerCsv.Parse("1,Andi\nx,Budi", Guid.NewGuid()); }
        catch (FormatException) { rejected = true; }
        Assert.True(rejected);
    }
}
