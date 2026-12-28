using ReknoSport.Domain;
using ReknoSport.Export;
using Xunit;

namespace ReknoSport.Tests;

public class FollowTests
{
    private static Scene Moving() => new()
    {
        TimeMs = 2_000, FollowMs = 80, Trail = true,
        Shapes =
        [
            new Shape { Kind = ShapeKind.Formation, Points = [new(0.2, 0.5), new(0.7, 0.5)] },
            new Shape { Kind = ShapeKind.Tag, Points = [new(0.2, 0.4)] },
            new Shape { Kind = ShapeKind.Arrow, Points = [new(0.7, 0.5), new(0.95, 0.1)] }
        ],
        Tracks =
        [
            new Track(0, 0, [new(0.2, 0.5), new(0.3, 0.5), new(0.3, 0.6)]),
            new Track(0, 1, [new(0.7, 0.5), new(0.7, 0.5), new(0.6, 0.5)])
        ]
    };

    [Fact]
    public void Gambar_bergerak_bersama_pemain_terdekat()
    {
        var shapes = Follow.At(Moving(), 80);
        Assert.Equal(0.3, shapes[0].Points[0].X, 6);
        Assert.Equal(0.6, shapes[0].Points[1].X, 6);
        // Label ikut pemain di bawahnya.
        Assert.Equal(0.3, shapes[1].Points[0].X, 6);
        Assert.Equal(0.5, shapes[1].Points[0].Y, 6);
        // Pangkal panah ikut, ujung yang jauh tetap.
        Assert.Equal(0.6, shapes[2].Points[0].X, 6);
        Assert.Equal(new FramePoint(0.95, 0.1), shapes[2].Points[1]);
        // Di antara dua sampel dihaluskan.
        Assert.Equal(0.25, Follow.At(Moving(), 20)[0].Points[0].X, 6);
        Assert.Equal(2, Follow.Trails(Moving(), 40).Count);
    }

    [Fact]
    public void Jangkar_hanya_dari_bentuk_yang_menunjuk_pemain()
    {
        var anchors = Follow.Anchors(
        [
            new Shape { Kind = ShapeKind.Arrow, Points = [new(0, 0), new(1, 1)] },
            new Shape { Kind = ShapeKind.Spotlight, Points = [new(0.1, 0.1), new(0.3, 0.5)] },
            new Shape { Kind = ShapeKind.Highlight, Points = [new(0.5, 0.5), new(0.6, 0.5)] }
        ]).ToList();
        Assert.Equal([(1, -1), (2, 0)], anchors);
    }

    [Fact]
    public void Potongan_mengikuti_disisipkan_setelah_frame_beku()
    {
        var scene = Moving() with { FollowMs = 4_000, FreezeMs = 1_000 };
        var parts = Segments.Build(1_000, 4_000, [scene]);
        Assert.Equal(3, parts.Count);
        Assert.True(parts[2].Follow);
        Assert.Equal((2_000L, 6_000L), (parts[2].StartMs, parts[2].EndMs));
    }

    [Fact]
    public async Task Tracker_mengikuti_pemain_di_video_contoh()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var folder = Directory.CreateTempSubdirectory("rekno-lacak").FullName;
        try
        {
            var video = Path.Combine(folder, "contoh.mp4");
            await new VideoExporter(ffmpeg, "").MakeSampleAsync(video, 16, default);
            int[] players = [3, 4, 5, 8];
            var scene = new Scene
            {
                TimeMs = 8_000, FollowMs = 5_000,
                Shapes = [new Shape
                {
                    Kind = ShapeKind.Formation,
                    Points = players.Select(p => VideoExporter.SampleFeet(p, 8)).ToList()
                }]
            };
            var tracks = await new PlayerTracker(ffmpeg).TrackAsync(video, scene, null, default);
            Assert.Equal(4, tracks.Count);
            for (var i = 0; i < players.Length; i++)
            {
                var found = tracks[i].Positions[^1];
                var truth = VideoExporter.SampleFeet(players[i], 13);
                var start = tracks[i].Positions[0];
                Assert.True(Math.Abs(found.X - truth.X) < 0.02 && Math.Abs(found.Y - truth.Y) < 0.03,
                    $"Pemain {players[i]}: mulai {start}, dapat {found}, seharusnya {truth}");
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
