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
            var tracker = new PlayerTracker(ffmpeg);
            var result = await tracker.TrackAsync(video, scene, null, default);
            var tracks = result.Tracks;
            // Kamera video contoh diam.
            var still = result.Camera[^1].Map(new(0.5, 0.5))!;
            Assert.True(Math.Abs(still.X - 0.5) < 0.005 && Math.Abs(still.Y - 0.5) < 0.005, $"Kamera: {still}");

            // Koreksi manual di detik ke-2: jalur sesudahnya dilacak ulang dari posisi yang diberikan.
            var fixedTrack = await tracker.RetrackAsync(video, scene with { Tracks = tracks }, 0, 50,
                VideoExporter.SampleFeet(players[0], 10), null, default);
            Assert.Equal(tracks[0].Positions.Count, fixedTrack.Positions.Count);
            var end = VideoExporter.SampleFeet(players[0], 13);
            Assert.True(Math.Abs(fixedTrack.Positions[^1].X - end.X) < 0.02 &&
                        Math.Abs(fixedTrack.Positions[^1].Y - end.Y) < 0.03, $"Setelah koreksi: {fixedTrack.Positions[^1]}");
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

public class EffectTests
{
    private static byte[] Fill(int width, int height, byte b, byte g, byte r)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255);
        return pixels;
    }

    [Fact]
    public void Pemain_tampil_di_atas_grafis_dan_rumput_tetap_tertutup()
    {
        const int width = 200, height = 200;
        var frame = Fill(width, height, 60, 140, 40);
        // "Pemain" merah berdiri di (100, 120).
        for (var y = 100; y <= 120; y++)
            for (var x = 97; x <= 103; x++)
                (frame[(y * width + x) * 4], frame[(y * width + x) * 4 + 1], frame[(y * width + x) * 4 + 2]) = (30, 30, 220);
        var layer = Fill(width, height, 255, 255, 255);
        PlayerKey.Cut(frame, layer, width, height, [new(0.5, 0.6)]);
        Assert.Equal(0, layer[(110 * width + 100) * 4 + 3]);   // di badan pemain: dilubangi
        Assert.Equal(255, layer[(110 * width + 105) * 4 + 3]); // rumput di sampingnya: tetap
        Assert.Equal(255, layer[(160 * width + 100) * 4 + 3]); // di bawah kaki: tetap
    }

    [Fact]
    public void Tanpa_lapangan_hijau_tidak_ada_yang_dilubangi()
    {
        var frame = Fill(100, 100, 120, 120, 120);
        var layer = Fill(100, 100, 255, 255, 255);
        PlayerKey.Cut(frame, layer, 100, 100, [new(0.5, 0.5)]);
        Assert.All(layer, b => Assert.Equal(255, b));
    }

    [Fact]
    public void Zona_dan_cakram_ikut_dilacak()
    {
        var anchors = Follow.Anchors(
        [
            new Shape { Kind = ShapeKind.Unit, Points = [new(0, 0), new(1, 0), new(1, 1)] },
            new Shape { Kind = ShapeKind.Disc, Points = [new(0.5, 0.5), new(0.6, 0.5)] },
            new Shape { Kind = ShapeKind.Run, Points = [new(0, 0), new(1, 1)] }
        ]).ToList();
        Assert.Equal([(0, 0), (0, 1), (0, 2), (1, 0)], anchors);
    }
}

public class ZoneTests
{
    [Fact]
    public void Sudut_zona_dilacak_dan_keterangan_tetap_di_layar()
    {
        var scene = new Scene
        {
            Shapes =
            [
                new Shape { Kind = ShapeKind.ZoneStripes, Points = [new(0.2, 0.5), new(0.4, 0.5), new(0.3, 0.7)] },
                new Shape { Kind = ShapeKind.Caption, Points = [new(0.2, 0.5)], Text = "3-box-3" }
            ],
            Tracks = [new Track(0, 0, [new(0.2, 0.5), new(0.3, 0.5)])]
        };
        Assert.Equal(3, Follow.Anchors(scene.Shapes).Count());
        var moved = Follow.At(scene, Follow.StepMs);
        Assert.Equal(0.3, moved[0].Points[0].X, 6);
        Assert.Equal(new FramePoint(0.2, 0.5), moved[1].Points[0]);
    }
}

public class PitchTests
{
    private static readonly PitchCalibration Box = new(
        [new(0.55, 0.2), new(0.85, 0.8), new(0.35, 0.8), new(0.30, 0.2)], 40.32, 16.5);

    [Fact]
    public void Sudut_kalibrasi_jatuh_tepat_di_meternya()
    {
        Assert.True(Box.IsValid);
        var corner = Box.ToWorld(Box.Corners[2])!;
        Assert.Equal(16.5, corner.X, 6);
        Assert.Equal(40.32, corner.Y, 6);
        Assert.Equal(40.32, Box.Metres(Box.Corners[0], Box.Corners[1])!.Value, 6);
        var back = Box.ToImage(Box.ToWorld(new(0.5, 0.5))!)!;
        Assert.Equal(0.5, back.X, 6);
        Assert.Equal(48, Box.Circle(new(0.5, 0.5), 0.03)!.Count);
        // Garis offside sejajar garis gawang: kedalaman semua titiknya sama.
        var depth = Box.ToWorld(new(0.5, 0.5))!.X;
        Assert.All(Box.OffsideLine(new(0.5, 0.5)), p => Assert.Equal(depth, Box.ToWorld(p)!.X, 4));
        Assert.False(new PitchCalibration([new(0, 0), new(1, 1), new(1, 0), new(0, 1)], 40, 16).IsValid);
    }

    [Fact]
    public void Gerak_kamera_menggeser_lapangan_tapi_tidak_dihitung_sebagai_lari()
    {
        // Kamera bergeser; pemain diam di lapangan, jadi di layar ikut bergeser.
        var camera = Enumerable.Range(0, 51).Select(i => new Homography([1, 0, i * 0.002, 0, 1, 0, 0, 0, 1])).ToList();
        var scene = new Scene
        {
            FollowMs = 2_000, ShowSpeed = true, Pitch = Box, Camera = camera,
            Shapes =
            [
                new Shape { Kind = ShapeKind.Disc, Points = [new(0.5, 0.5), new(0.55, 0.5)] },
                new Shape { Kind = ShapeKind.Offside, Points = [new(0.6, 0.6)] }
            ],
            Tracks = [new Track(0, 0, Enumerable.Range(0, 51).Select(i => new FramePoint(0.5 - i * 0.002, 0.5)).ToList())]
        };
        Assert.Equal(0, Assert.Single(Follow.Speeds(scene, 1_000)).KilometresPerHour, 3);
        Assert.Equal(0.5, Follow.At(scene, 2_000)[1].Points[0].X, 6);
        Assert.Equal(Box.Corners[0].X - 0.1, Follow.PitchAt(scene, 2_000)!.Corners[0].X, 6);
        // Tanpa gerak kamera, geseran yang sama terbaca sebagai lari.
        var steady = scene with { Camera = Enumerable.Repeat(Homography.Identity, 51).ToList() };
        Assert.True(Assert.Single(Follow.Speeds(steady, 1_000)).KilometresPerHour > 3);
    }

    [Fact]
    public void Koreksi_menyambung_jalur_tanpa_loncatan()
    {
        var old = new Track(0, 0, Enumerable.Repeat(new FramePoint(0.2, 0.5), 30).ToList());
        var spliced = Follow.Splice(old, 20, Enumerable.Repeat(new FramePoint(0.33, 0.5), 10).ToList());
        Assert.Equal(30, spliced.Positions.Count);
        Assert.Equal(0.2, spliced.Positions[0].X, 6);
        Assert.Equal(0.33, spliced.Positions[29].X, 6);
        Assert.InRange(spliced.Positions[19].X - spliced.Positions[18].X, 0, 0.02);
    }

    [Fact]
    public async Task Tracker_membaca_kamera_yang_bergeser()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var folder = Directory.CreateTempSubdirectory("rekno-kamera").FullName;
        try
        {
            // Tekstur acak yang dipotong dengan jendela yang bergeser 40 piksel per detik.
            var video = Path.Combine(folder, "geser.mkv");
            using (var make = System.Diagnostics.Process.Start(ffmpeg,
            [
                "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i",
                "color=c=gray:s=1600x720:r=25:d=4,noise=alls=90:allf=u,gblur=sigma=2",
                "-vf", "crop=1280:720:x='t*40':y=0", "-c:v", "ffv1", video
            ])) await make.WaitForExitAsync();
            var scene = new Scene
            {
                TimeMs = 0, FollowMs = 3_000,
                Shapes = [new Shape { Kind = ShapeKind.Offside, Points = [new(0.5, 0.5)] }]
            };
            var result = await new PlayerTracker(ffmpeg).TrackAsync(video, scene, null, default);
            // 120 piksel dari 1280 setelah 3 detik.
            var moved = result.Camera[^1].Map(new(0.5, 0.5))!;
            Assert.InRange(moved.X - 0.5, 0.08, 0.108);
            Assert.InRange(moved.Y - 0.5, -0.01, 0.01);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
