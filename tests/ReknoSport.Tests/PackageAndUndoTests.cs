using System.IO.Compression;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public sealed class PackageAndUndoTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string At(string name) => Path.Combine(_folder, name);

    private (Library Library, Match Match, Player Player) Seed()
    {
        var library = new Library(At("asal.db"));
        var our = library.GetOrAddTeam("Garuda");
        var match = new Match
        {
            OurTeamId = our.Id, OpponentTeamId = library.GetOrAddTeam("Elang").Id, Date = new DateOnly(2026, 12, 29)
        };
        library.SaveMatch(match);
        library.ImportPlayers(our.Id, [new Player { TeamId = our.Id, Number = 9, Name = "Budi" }]);
        var player = library.Players(our.Id).Single();
        library.SaveLineup(match.Id, [new LineupEntry { MatchId = match.Id, PlayerId = player.Id, IsStarter = true }]);

        File.WriteAllBytes(At("babak1.mp4"), [1, 2, 3, 4]);
        File.WriteAllBytes(At("suara.wav"), [5, 6]);
        var video = new Video { MatchId = match.Id, Path = At("babak1.mp4"), Order = 1, DurationMs = 60_000 };
        library.SaveVideo(video);
        library.SetPeriod(match.Id, new Period(1, 500, 0, video.Id));

        var session = new TaggingSession { VideoId = video.Id };
        session.Press(FootballTemplate.Default.Single(c => c.Name == "Gol"), 20_000, "Kita");
        session.TogglePlayer(session.Events[0].Id, player.Id);
        library.SaveEvents(match.Id, session.Events);
        library.SavePlaylist(new Playlist
        {
            MatchId = match.Id, Name = "Gol",
            Items = [PlaylistItem.From(session.Events[0], [player], [])]
        });
        library.SaveVideoEdit(video.Id, new VideoEdit()
            .SetFreeze(10_000, 5_000)
            .AddVoiceover(new Voiceover(Guid.NewGuid(), At("suara.wav"), 1_000, 2_000)));
        return (library, match, player);
    }

    private static int Matches(Library library) => library.Matches().Count;

    [Fact]
    public void Paket_dengan_video_utuh_di_database_lain()
    {
        var (library, match, _) = Seed();
        var warnings = ProjectPackage.Export(library, match.Id, At("p.zip"), true, null, default);
        Assert.Empty(warnings);

        var other = new Library(At("tujuan.db"));
        var imported = ProjectPackage.Import(other, At("p.zip"), At("data"), null, default).Match;

        var video = Assert.Single(other.Videos(imported.Id));
        Assert.StartsWith(Path.GetFullPath(At("data")), video.Path);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(video.Path));
        var player = Assert.Single(other.Players(imported.OurTeamId));
        var tag = Assert.Single(other.LoadEvents(imported.Id));
        Assert.Equal(video.Id, tag.VideoId);
        Assert.Equal(player.Id, Assert.Single(tag.PlayerIds));
        Assert.Equal(player.Id, Assert.Single(other.Lineup(imported.Id)).PlayerId);
        Assert.Equal(video.Id, Assert.Single(other.Periods(imported.Id)).VideoId);
        var item = Assert.Single(Assert.Single(other.Playlists(imported.Id)).Items);
        Assert.Equal((video.Id, tag.Id), (item.VideoId, item.SourceEventId));
        var edit = other.LoadVideoEdit(video.Id);
        Assert.Equal(5_000, Assert.Single(edit.Freezes).DurationMs);
        Assert.Equal([5, 6], File.ReadAllBytes(Assert.Single(edit.Voiceovers).File));
        Assert.Equal(library.LoadTemplate(match.Id).Count, other.LoadTemplate(imported.Id).Count);
    }

    [Fact]
    public void Impor_ulang_jadi_salinan_dan_tim_tidak_ganda()
    {
        var (library, match, _) = Seed();
        ProjectPackage.Export(library, match.Id, At("p.zip"), false, null, default);

        var result = ProjectPackage.Import(library, At("p.zip"), At("data"), null, default);

        Assert.Equal(2, Matches(library));
        Assert.Equal(2, library.Teams().Count);
        Assert.Single(library.Players(match.OurTeamId));
        Assert.Single(library.LoadEvents(match.Id));
        Assert.Single(library.LoadEvents(result.Match.Id));
        Assert.Contains(result.Warnings, w => w.Contains("salinan"));
        // Tanpa video, alamat aslinya dipertahankan.
        Assert.Equal(At("babak1.mp4"), Assert.Single(library.Videos(result.Match.Id)).Path);
    }

    [Fact]
    public void Paket_rusak_ditolak_tanpa_meninggalkan_apa_pun()
    {
        var (library, match, _) = Seed();
        ProjectPackage.Export(library, match.Id, At("p.zip"), true, null, default);
        using (var zip = ZipFile.Open(At("p.zip"), ZipArchiveMode.Update))
            zip.Entries.Single(e => e.FullName.StartsWith("video/")).Delete();

        var other = new Library(At("tujuan.db"));
        Assert.Throws<InvalidDataException>(
            () => ProjectPackage.Import(other, At("p.zip"), At("data"), null, default));
        Assert.Empty(other.Matches());
        Assert.Empty(other.Teams());

        using (ZipFile.Open(At("kosong.zip"), ZipArchiveMode.Create)) { }
        Assert.Throws<InvalidDataException>(
            () => ProjectPackage.Import(other, At("kosong.zip"), At("data"), null, default));
    }

    [Fact]
    public void Urungkan_mengikuti_urutan_tag_dan_editan_video()
    {
        var video = Guid.NewGuid();
        var session = new TaggingSession { VideoId = video };
        var empty = new VideoEdit();
        var frozen = empty.SetFreeze(5_000, 3_000);
        session.RecordEdit(video, empty, frozen);
        session.Press(FootballTemplate.Default.Single(c => c.Name == "Gol"), 20_000, "Kita");

        Assert.True(session.Undo());
        Assert.Null(session.EditChange);
        Assert.Empty(session.Events);
        Assert.True(session.Undo());
        Assert.Same(empty, session.EditChange!.Edit);
        Assert.False(session.Undo());

        Assert.True(session.Redo());
        Assert.Same(frozen, session.EditChange!.Edit);
        Assert.True(session.Redo());
        Assert.Null(session.EditChange);
        Assert.Single(session.Events);
    }

    [Fact]
    public void Klip_playlist_mengikuti_editan_video()
    {
        var edit = new VideoEdit()
            .SetSpeed(new Span(2_000, 3_000), 0.5, 20_000)
            .Remove(new Span(4_000, 5_000), 20_000)
            .SetFreeze(5_500, 3_000);
        var item = new PlaylistItem { StartMs = 1_000, EndMs = 6_000, Title = "Gol" };

        var parts = edit.Apply(item, 20_000);

        Assert.Equal(
            [(1_000L, 2_000L), (2_000L, 3_000L), (3_000L, 4_000L), (5_000L, 6_000L)],
            parts.Select(p => (p.StartMs, p.EndMs)));
        Assert.Equal(3_000, Assert.Single(parts[^1].Drawings).FreezeMs);
        // 1 + 2 (setengah kecepatan) + 1 + 1 + 3 detik beku.
        Assert.Equal(8_000, edit.OutputMs(parts, 6_000));
        Assert.Empty(edit.Apply(item with { StartMs = 4_100, EndMs = 4_900 }, 20_000));
    }

    [Theory]
    [InlineData("xlsx")]
    [InlineData("json")]
    public void Tabel_statistik_bolak_balik(string type)
    {
        var events = new List<MatchEvent>
        {
            new() { Id = Guid.NewGuid(), Code = "=Gol", StartMs = 0, EndMs = 1_500, Location = new(0.25, 0.5) }
        };
        var summary = StatPanels.FromSummary(Statistics.ByCode(events), []);
        var file = At($"r.{type}");
        StatSheet.Save(summary, file);
        var read = StatPanels.Check(StatPanels.Summary, StatSheet.Load(file));
        Assert.Equal(["=Gol", "1", "0", "0", "", "1.5"], read.Single(t => t.Name == "Kode").Rows.Single());

        StatSheet.Save([StatPanels.FromEvents(events)], file);
        var point = Assert.Single(StatPanels.ToEvents(StatPanels.Check(StatPanels.Map, StatSheet.Load(file))[0]));
        Assert.Equal(new PitchPoint(0.25, 0.5), point.Location);
        Assert.Null(point.EndLocation);
    }

    [Fact]
    public void Tabel_statistik_yang_salah_ditolak()
    {
        static StatTable Matrix(params string[] row) => new("Matrix", ["Kode", "Total"], [[.. row]]);
        Assert.Throws<FormatException>(() => StatPanels.Check(StatPanels.Matrix, [Matrix("Gol", "banyak")]));
        Assert.Throws<FormatException>(() => StatPanels.Check(StatPanels.Matrix, [Matrix("", "")]));
        Assert.Throws<FormatException>(() => StatPanels.Check(StatPanels.Map, [Matrix("Gol", "1")]));
    }

    [Fact]
    public void Statistik_impor_ikut_di_paket_proyek()
    {
        var (library, match, _) = Seed();
        library.SaveStats(match.Id, StatPanels.Matrix, [new("Matrix", ["Kode", "Total"], [["Gol", "3"]])]);
        ProjectPackage.Export(library, match.Id, At("p.zip"), false, null, default);
        var other = new Library(At("tujuan.db"));
        var imported = ProjectPackage.Import(other, At("p.zip"), At("data"), null, default).Match;
        Assert.Equal("3", other.LoadStats(imported.Id)[StatPanels.Matrix][0].Rows[0][1]);
        other.DeleteStats(imported.Id, StatPanels.Matrix);
        Assert.Empty(other.LoadStats(imported.Id));
    }

    [Fact]
    public void Potong_klip_jadi_dua_satu_langkah_urungkan()
    {
        var session = new TaggingSession();
        var id = session.Insert(FootballTemplate.Default.Single(c => c.Name == "Gol"), 20_000, "Kita");
        var whole = session.Events[0];
        Assert.False(session.Split(id, whole.StartMs + 50));
        Assert.True(session.Split(id, whole.StartMs + 1_000));
        Assert.Equal(2, session.Events.Count);
        Assert.Equal(session.Events[0].EndMs, session.Events[1].StartMs);
        session.Undo();
        Assert.Equal(whole, Assert.Single(session.Events));
    }

    [Fact]
    public void Menyeret_slider_jadi_satu_langkah()
    {
        var video = Guid.NewGuid();
        var session = new TaggingSession();
        var start = new VideoEdit().SetFreeze(5_000, 3_000);
        var current = start;
        foreach (var seconds in new[] { 4, 5, 6 })
        {
            var next = current.SetFreeze(5_000, seconds * 1_000);
            session.RecordEdit(video, current, next, "freeze:5000");
            current = next;
        }

        Assert.True(session.Undo());
        Assert.Same(start, session.EditChange!.Edit);
        Assert.False(session.Undo());
        Assert.True(session.Redo());
        Assert.Same(current, session.EditChange!.Edit);
    }
}
