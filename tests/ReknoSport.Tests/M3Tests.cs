using ReknoSport.Data;
using ReknoSport.Domain;
using Xunit;

namespace ReknoSport.Tests;

public sealed class M3Tests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Scene At(long ms, long freeze = 2_000) => new()
    {
        TimeMs = ms, FreezeMs = freeze,
        Shapes = [new Shape { Kind = ShapeKind.Arrow, Points = [new(0.1, 0.2), new(0.5, 0.6)] }]
    };

    [Fact]
    public void Frame_beku_disisipkan_di_antara_potongan_video()
    {
        var parts = Segments.Build(1_000, 5_000, [At(3_000), At(9_000), At(1_000, 500)]);
        Assert.Equal([(1_000L, 1_500L), (1_000L, 3_000L), (3_000L, 5_000L), (3_000L, 5_000L)],
            parts.Select(p => (p.StartMs, p.EndMs)));
        Assert.Equal([true, false, true, false], parts.Select(p => p.Scene is not null));
        Assert.Single(Segments.Build(1_000, 5_000, []));
    }

    [Fact]
    public void Gambar_tersimpan_bisa_diundo_dan_disalin_ke_playlist()
    {
        var path = Path.Combine(_folder, "library.db");
        var library = new Library(path);
        var match = new Match
        {
            OurTeamId = library.GetOrAddTeam("A").Id, OpponentTeamId = library.GetOrAddTeam("B").Id
        };
        library.SaveMatch(match);
        var session = new TaggingSession(library.LoadEvents(match.Id));
        session.Press(FootballTemplate.Default.Single(c => c.Name == "Gol"), 10_000, "Kita");
        var id = session.Events[0].Id;
        var scene = At(10_000);
        session.SetScene(id, scene);
        session.SetScene(id, scene with { FreezeMs = 5_000 });
        library.SaveEvents(match.Id, session.Events);

        var saved = Assert.Single(new Library(path).LoadEvents(match.Id));
        var drawing = Assert.Single(saved.Drawings);
        Assert.Equal(5_000L, drawing.FreezeMs);
        Assert.Equal(new FramePoint(0.5, 0.6), drawing.Shapes[0].Points[1]);
        Assert.Single(PlaylistItem.From(saved, [], []).Drawings);

        session.RemoveScene(id, scene.Id);
        Assert.Empty(session.Events[0].Drawings);
        Assert.True(session.Undo());
        Assert.Single(session.Events[0].Drawings);
        session.SetScene(id, scene with { Shapes = [] });
        Assert.Empty(session.Events[0].Drawings);
    }

    [Fact]
    public void Cadangan_harian_hanya_menyimpan_tujuh_terbaru()
    {
        var library = new Library(Path.Combine(_folder, "library.db"));
        library.GetOrAddTeam("A");
        var backups = Path.Combine(_folder, "backup");
        for (var day = 1; day <= 9; day++) library.Backup(backups, new DateOnly(2026, 12, day));
        library.Backup(backups, new DateOnly(2026, 12, 9));
        var files = Directory.GetFiles(backups).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(7, files.Count);
        Assert.Equal("library-2026-12-03.db", files[0]);
        Assert.Single(new Library(Path.Combine(backups, files[^1]!)).Teams());
    }
}
