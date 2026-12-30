using ReknoSport.Domain;
using ReknoSport.Export;
using Xunit;

namespace ReknoSport.Tests;

public sealed class MediaEditTests
{
    [Fact]
    public void Waktu_hasil_memperhitungkan_potongan_kecepatan_dan_beku()
    {
        var edit = new VideoEdit()
            .SetSpeed(new Span(10_000, 20_000), 0.5, 60_000)
            .Remove(new Span(30_000, 40_000), 60_000)
            .SetFreeze(5_000, 4_000);
        var items = edit.ExportItems(Guid.NewGuid(), 60_000, []);

        Assert.Equal(4, items.Count);
        Assert.Equal(19_000, edit.OutputMs(items, 12_500));
        Assert.Equal(34_000, edit.OutputMs(items, 20_000));
        Assert.Equal(44_000, edit.OutputMs(items, 35_000));
        Assert.Equal(0.5, edit.SpeedAt(10_000));
        Assert.Empty(edit.SetSpeed(new Span(10_000, 20_000), 1, 60_000).Speeds);
    }

    [Fact]
    public void Zoom_otomatis_masuk_halus_tahan_lalu_kembali()
    {
        var edit = new VideoEdit().AddZoom(10_000, 3_000, 2, 0.1, 0.5);
        Assert.Equal(4, edit.Zooms.Count);
        Assert.Equal(1, edit.ZoomAt(9_200).Scale);
        Assert.Equal(1.5, edit.ZoomAt(9_600).Scale, 3);
        // Pusat dijepit agar jendela zoom tidak keluar frame.
        Assert.Equal((2.0, 0.25, 0.5), edit.ZoomAt(11_000));
        Assert.Equal(1, edit.ZoomAt(20_000).Scale);

        var bigger = edit.ChangeZoom(10_000, 3, 0.5, 0.5);
        Assert.Equal([1, 3, 3, 1], bigger.Zooms.Select(k => k.Scale));
    }

    [Fact]
    public async Task Ekspor_dengan_slow_motion_zoom_dan_suara()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var folder = Directory.CreateTempSubdirectory("rekno-media").FullName;
        try
        {
            var exporter = new VideoExporter(ffmpeg, "");
            var video = Path.Combine(folder, "contoh.mp4");
            await exporter.MakeSampleAsync(video, 8, default);
            var edit = new VideoEdit().SetSpeed(new Span(2_000, 4_000), 0.25, 8_000).AddZoom(3_000, 1_000, 3, 0.5, 0.5);
            var clips = edit.ExportItems(Guid.NewGuid(), 8_000, [])
                .Select(i => new ExportClip(i, video) { Speed = edit.SpeedAt(i.StartMs), Zoom = edit, Clamp = true })
                .ToList();
            var output = (await exporter.ExportAsync(clips,
                new ExportOptions { OutputFolder = folder, Name = "hasil", ShowCode = false, ShowMinute = false, ShowPlayers = false },
                null, default))[0];
            // 8 dtk, dengan 2 dtk diperlambat empat kali.
            Assert.InRange((await exporter.DurationAsync(output, default)).TotalMilliseconds, 13_500, 14_500);

            var tone = Path.Combine(folder, "nada.wav");
            using (var process = System.Diagnostics.Process.Start(ffmpeg,
                       ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=660:d=2", tone])!)
                await process.WaitForExitAsync();
            var mixed = Path.Combine(folder, "campur.mp4");
            await exporter.MixVoiceoversAsync(output, [(tone, 1_000, 2_000), (tone, 6_000, 2_000)], mixed, default);
            Assert.InRange((await exporter.DurationAsync(mixed, default)).TotalMilliseconds, 13_500, 14_500);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
