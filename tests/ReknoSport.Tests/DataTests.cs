using ReknoSport.Data;
using ReknoSport.Domain;
using Xunit;

namespace ReknoSport.Tests;

public sealed class DataTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno").FullName;
    private string DbPath => Path.Combine(_folder, "library.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static (Library, Match) Seed(string path)
    {
        var library = new Library(path);
        var match = new Match
        {
            OurTeamId = library.GetOrAddTeam("Garuda").Id,
            OpponentTeamId = library.GetOrAddTeam("Elang").Id,
            Date = new DateOnly(2026, 12, 27)
        };
        library.SaveMatch(match);
        return (library, match);
    }

    [Fact]
    public void Event_tambah_ubah_hapus_bertahan_setelah_dibuka_lagi()
    {
        var (library, match) = Seed(DbPath);
        var video = new Video { MatchId = match.Id, Path = "babak1.mp4" };
        library.SaveVideo(video);
        var session = new TaggingSession(library.LoadEvents(match.Id)) { VideoId = video.Id };
        var gol = FootballTemplate.Default.Single(c => c.Name == "Gol");
        session.Press(gol, 10_000, "Kita");
        session.Press(gol, 20_000, "Lawan");
        library.SaveEvents(match.Id, session.Events);

        session.SetLabel(session.Events[0].Id, new("Hasil", "Berhasil"));
        session.AddPoint(session.Events[0].Id, new(0.25, 0.75));
        session.Delete(session.Events[1].Id);
        library.SaveEvents(match.Id, session.Events);
        session.Undo();
        library.SaveEvents(match.Id, session.Events);
        session.Redo();
        library.SaveEvents(match.Id, session.Events);

        var saved = Assert.Single(new Library(DbPath).LoadEvents(match.Id));
        Assert.Equal("Berhasil", Assert.Single(saved.Labels).Text);
        Assert.Equal(new PitchPoint(0.25, 0.75), saved.Location);
        Assert.Equal(video.Id, saved.VideoId);
    }

    [Fact]
    public void Kickoff_lineup_template_dan_impor_pemain()
    {
        var (library, match) = Seed(DbPath);
        var video = new Video { MatchId = match.Id, Path = "a.mp4" };
        library.SaveVideo(video);
        library.SaveVideo(video with { DurationMs = 5_000 });
        Assert.Equal(5_000L, Assert.Single(library.Videos(match.Id)).DurationMs);

        library.SetPeriod(match.Id, new(1, 1_000, 0, video.Id));
        library.SetPeriod(match.Id, new(1, 2_000, 0, video.Id));
        Assert.Equal(2_000L, Assert.Single(library.Periods(match.Id)).KickoffVideoMs);

        var player = new Player { TeamId = match.OurTeamId, Name = "Andi", Number = 7 };
        library.ImportPlayers(match.OurTeamId, [player]);
        library.ImportPlayers(match.OurTeamId, [player with { Id = Guid.NewGuid(), Name = "Andi P" }]);
        var stored = Assert.Single(library.Players(match.OurTeamId));
        Assert.Equal("Andi P", stored.Name);

        var entry = new LineupEntry { MatchId = match.Id, PlayerId = stored.Id, IsStarter = true };
        library.SaveLineup(match.Id, [entry]);
        library.SaveLineup(match.Id, [entry with { OffMinute = 70 }]);
        Assert.Equal(70, Assert.Single(library.Lineup(match.Id)).OffMinute);

        library.SaveTemplate(match.Id, [FootballTemplate.Default[0]]);
        Assert.Single(new Library(DbPath).LoadTemplate(match.Id));
        Assert.Single(library.Matches());
    }

    [Fact]
    public void File_json_lama_bisa_diimpor()
    {
        var path = Path.Combine(_folder, "v.mp4.rekno.json");
        File.WriteAllText(path,
            """{"Version":1,"Events":[{"Id":"6f1c2b1e-0000-0000-0000-000000000001","Code":"Gol","StartMs":1,"EndMs":2}],"Periods":[{"Number":1,"KickoffVideoMs":5,"ClockStartMs":0}]}""");
        var video = Guid.NewGuid();
        var (events, periods) = LegacyImport.Read(path, video);
        Assert.Equal(video, Assert.Single(events).VideoId);
        Assert.Equal(video, Assert.Single(periods).VideoId);
    }
}
