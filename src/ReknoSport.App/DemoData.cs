using System.IO;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Pertandingan contoh lengkap dengan video buatan, untuk mencoba semua fitur.</summary>
internal static class DemoData
{
    private const int Seconds = 120;

    public static async Task<Match> CreateAsync(Library library, string folder, CancellationToken token = default)
    {
        var path = Ffmpeg.Find();
        if (path.Length == 0) throw new InvalidOperationException(Ffmpeg.Missing);
        var file = Path.Combine(folder, "contoh.mp4");
        if (!File.Exists(file))
        {
            var partial = Path.Combine(folder, "sedang-dibuat.mp4");
            await Ffmpeg.Exporter(path).MakeSampleAsync(partial, Seconds, token);
            File.Move(partial, file);
        }

        var our = library.GetOrAddTeam("Contoh FC");
        var opponent = library.GetOrAddTeam("Latihan United");
        string[] names = ["Andi", "Bima", "Candra", "Dedi", "Eko", "Fajar", "Gilang", "Hadi", "Irfan", "Joko", "Krisna"];
        foreach (var team in new[] { our, opponent })
            library.ImportPlayers(team.Id, names.Select((n, i) => new Player { TeamId = team.Id, Number = i + 1, Name = n }));

        var match = new Match
        {
            OurTeamId = our.Id, OpponentTeamId = opponent.Id, Date = DateOnly.FromDateTime(DateTime.Today),
            Competition = "Pertandingan contoh", ScoreOur = 1, ScoreOpponent = 0
        };
        library.SaveMatch(match);
        var players = library.Players(our.Id);
        library.SaveLineup(match.Id, players.Select(p => new LineupEntry
        {
            MatchId = match.Id, PlayerId = p.Id, IsStarter = true
        }));
        var video = new Video
        {
            MatchId = match.Id, Path = file, Order = 1, DurationMs = Seconds * 1000, Fingerprint = Fingerprint.Of(file)
        };
        library.SaveVideo(video);
        library.SetPeriod(match.Id, new Period(1, 0, 0, video.Id));

        var session = new TaggingSession { VideoId = video.Id, DurationMs = video.DurationMs };
        var codes = library.LoadTemplate(match.Id);
        var number = 0;
        foreach (var (code, at, outcome) in new[]
        {
            ("Build-up", 12_000L, "Berhasil"), ("Duel", 28_000L, "Gagal"), ("Final Third", 45_000L, "Berhasil"),
            ("Tembakan", 63_000L, "Gagal"), ("Build-up", 80_000L, "Berhasil"), ("Gol", 101_000L, "Berhasil")
        })
        {
            session.Press(codes.Single(c => c.Name == code), at, "Kita");
            var id = session.LastCreatedId!.Value;
            session.TogglePlayer(id, players[number++ % players.Count].Id);
            session.SetLabel(id, new EventLabel("Hasil", outcome));
            session.AddPoint(id, new PitchPoint(0.3 + number * 0.09, 0.25 + number % 3 * 0.2));
        }
        // Satu contoh telestrasi pada gol: cincin di empat pemain, lalu mengikuti mereka.
        var feet = new[] { 0, 3, 4, 6 }.Select(i => VideoExporter.SampleFeet(i, 101)).ToList();
        var scene = new Scene
        {
            TimeMs = 101_000, FollowMs = 5_000, Trail = true, BehindPlayers = true, Animate = true,
            Shapes =
            [
                new Shape { Kind = ShapeKind.Formation, Color = "#3B82F6", Points = feet },
                new Shape { Kind = ShapeKind.Tag, Color = "#FFFFFF", Points = [new(feet[0].X, feet[0].Y - 0.11)], Text = "Candra" },
                new Shape { Kind = ShapeKind.Tag, Color = "#FFFFFF", Points = [new(feet[2].X, feet[2].Y - 0.11)], Text = "Irfan" },
                new Shape { Kind = ShapeKind.Run, Points = [feet[3], new(feet[3].X + 0.12, feet[3].Y - 0.18)] }
            ]
        };
        var found = await new PlayerTracker(path).TrackAsync(file, scene, null, token);
        session.SetScene(session.LastCreatedId!.Value, scene with { Tracks = found.Tracks, Camera = found.Camera });
        library.SaveEvents(match.Id, session.Events);
        return match;
    }
}
