using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Interop;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public sealed class EditAndExchangeTests
{
    [Fact]
    public void Potong_buang_dan_kembalikan_bagian_video()
    {
        var edit = new VideoEdit().Split(10_000, 60_000).Split(20_000, 60_000).Split(20_050, 60_000);
        Assert.Equal([10_000, 20_000], edit.Splits);

        var cut = edit.Remove(new Span(10_000, 20_000), 60_000);
        Assert.Equal([false, true, false], cut.Pieces(60_000).Select(p => p.Removed));
        Assert.Equal(new Span(10_000, 20_000), cut.RemovedAt(15_000));
        Assert.Same(cut, cut.Remove(new Span(0, 60_000), 60_000));

        var back = cut.Restore(new Span(10_000, 20_000));
        Assert.Empty(back.Removed);
        Assert.Equal(3, back.Pieces(60_000).Count);
        Assert.Equal(2, back.Join(10_000).Pieces(60_000).Count);
    }

    [Fact]
    public void Frame_beku_dibatasi_2_sampai_30_detik_dan_masuk_hasil_ekspor()
    {
        var video = Guid.NewGuid();
        var edit = new VideoEdit().SetFreeze(5_000, 90_000).SetFreeze(5_100, 500).SetFreeze(40_000, 10_000);
        Assert.Equal([new Freeze(5_000, 2_000), new Freeze(40_000, 10_000)], edit.Freezes);

        var items = edit.Remove(new Span(20_000, 30_000), 60_000).ExportItems(video, 60_000, []);
        Assert.Equal([(0, 20_000), (30_000, 60_000)], items.Select(i => ((int)i.StartMs, (int)i.EndMs)));
        var segments = Segments.Build(items[1].StartMs, items[1].EndMs, items[1].Drawings);
        Assert.Equal(3, segments.Count);
        Assert.Equal(10_000, segments[1].EndMs - segments[1].StartMs);
    }

    [Fact]
    public void Edit_video_tersimpan_di_library()
    {
        var folder = Directory.CreateTempSubdirectory("rekno-edit").FullName;
        try
        {
            var path = Path.Combine(folder, "library.db");
            var id = Guid.NewGuid();
            var library = new Library(path);
            library.SaveVideoEdit(id, new VideoEdit().SetFreeze(1_000, 4_000));
            library.SaveVideoEdit(id, library.LoadVideoEdit(id).Split(9_000, 60_000));

            var loaded = new Library(path).LoadVideoEdit(id);
            Assert.Equal(new Freeze(1_000, 4_000), Assert.Single(loaded.Freezes));
            Assert.Equal([9_000], loaded.Splits);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static readonly Player Striker = new() { TeamId = Guid.NewGuid(), Number = 9, Name = "Irfan" };
    private static readonly Video Half = new() { MatchId = Guid.NewGuid(), Path = @"C:\v\babak1.mp4" };

    private static MatchEvent Event() => new()
    {
        Id = Guid.NewGuid(), Code = "Tembakan", Team = "Kita", StartMs = 61_500, EndMs = 70_000,
        Note = "=bukan rumus", IsFavorite = true, Rating = Rating.Good, VideoId = Half.Id,
        Labels = [new("Sisi", "Kiri")], PlayerIds = [Striker.Id], Location = new(0.25, 0.5),
        Drawings = [new Scene { TimeMs = 62_000, Shapes = [new Shape { Kind = ShapeKind.Arrow, Points = [new(0, 0), new(1, 1)] }] }]
    };

    [Fact]
    public void Excel_bolak_balik()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xlsx");
        try
        {
            var original = Event();
            EventSheet.Save([original], [], [Half], [Striker], path);
            var back = Assert.Single(EventSheet.Load(path, [Half], Guid.NewGuid(), [Striker]));

            Assert.Equal((original.Code, original.Team, original.StartMs, original.EndMs, original.Note),
                (back.Code, back.Team, back.StartMs, back.EndMs, back.Note));
            Assert.Equal((true, Rating.Good, Half.Id), (back.IsFavorite, back.Rating, back.VideoId));
            Assert.Equal(original.Labels, back.Labels);
            Assert.Equal(original.PlayerIds, back.PlayerIds);
            Assert.Equal(original.Location, back.Location);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Json_bolak_balik_termasuk_gambar()
    {
        var original = Event();
        var file = EventJson.Parse(EventJson.Build([original], [Half], [Striker]));
        // Di komputer lain ID video dan pemain berbeda; dicocokkan lewat nama.
        var video = Half with { Id = Guid.NewGuid() };
        var player = Striker with { Id = Guid.NewGuid() };
        var back = Assert.Single(EventJson.Adopt(file, [video], Guid.NewGuid(), [player]));

        Assert.NotEqual(original.Id, back.Id);
        Assert.Equal(video.Id, back.VideoId);
        Assert.Equal(player.Id, Assert.Single(back.PlayerIds));
        Assert.Equal(ShapeKind.Arrow, back.Drawings[0].Shapes[0].Kind);
        Assert.Equal(original.Note, back.Note);
    }

    [Fact]
    public void Tempel_menyalin_isi_tanpa_gambar_di_waktu_lain()
    {
        var session = new TaggingSession { VideoId = Half.Id };
        var source = Event();
        var id = session.Paste(source, 100_000);

        var pasted = session.Events.Single(e => e.Id == id);
        Assert.Equal((100_000, 108_500, source.Note), (pasted.StartMs, pasted.EndMs, pasted.Note));
        Assert.Empty(pasted.Drawings);
    }
}
