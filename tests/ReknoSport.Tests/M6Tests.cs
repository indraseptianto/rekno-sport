using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Interop;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public sealed class M6Tests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno6").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static MatchEvent Event(string code, string team = "Kita", string? outcome = null) => new()
    {
        Id = Guid.NewGuid(), Code = code, Team = team, StartMs = 1_000, EndMs = 2_000,
        Labels = outcome is null ? [] : [new EventLabel("Hasil", outcome)]
    };

    [Theory]
    [InlineData(0.1, 0.1, true, "Atas kiri")]
    [InlineData(1.0, 1.0, true, "Bawah kanan")]
    [InlineData(0.5, 0.5, true, "Tengah tengah")]
    [InlineData(-0.1, 0.5, false, "Melenceng kiri")]
    [InlineData(1.1, 0.5, false, "Melenceng kanan")]
    [InlineData(0.5, -0.1, false, "Di atas mistar")]
    public void Titik_gawang_diberi_nama_zona(double x, double y, bool onTarget, string name)
    {
        var point = new PitchPoint(x, y);
        Assert.Equal(onTarget, GoalMouth.OnTarget(point));
        Assert.Equal(name, GoalMouth.Describe(point));
    }

    [Fact]
    public void Titik_gawang_dibatasi_dan_bisa_diurungkan()
    {
        var session = new TaggingSession([Event("Tembakan")]);
        var id = session.Events[0].Id;
        session.SetGoalPoint(id, new PitchPoint(9, -9));
        Assert.Equal(new PitchPoint(GoalMouth.Right, GoalMouth.Top), session.Events[0].GoalPoint);
        session.SetGoalPoint(id, null);
        Assert.Null(session.Events[0].GoalPoint);
        Assert.True(session.Undo());
        Assert.NotNull(session.Events[0].GoalPoint);
    }

    [Fact]
    public void Titik_gawang_ikut_ekspor_Excel_JSON_dan_CSV()
    {
        var shot = Event("Tembakan") with { GoalPoint = new PitchPoint(0.75, 0.25) };
        var path = Path.Combine(_folder, "event.xlsx");
        EventSheet.Save([shot], [], [], [], path);
        Assert.Equal(shot.GoalPoint, EventSheet.Load(path, [], Guid.Empty, []).Single().GoalPoint);
        Assert.Equal(shot.GoalPoint, EventJson.Parse(EventJson.Build([shot], [], [])).Events.Single().GoalPoint);
        var lines = CsvExport.Build([shot], []).Split("\r\n");
        Assert.EndsWith("gawang_x,gawang_y", lines[0]);
        Assert.EndsWith("0.75,0.25", lines[1]);
    }

    [Fact]
    public void Perbandingan_menghitung_per_pertandingan_per_sisi()
    {
        var first = new ComparedMatch("06/12 B", [Event("Duel", outcome: "Berhasil"), Event("Duel", outcome: "Gagal"),
            Event("Duel", "Lawan")]);
        var second = new ComparedMatch("06/12 B", [Event("Duel"), Event("Corner")]);

        var count = Comparison.Build([first, second], opponent: false, ComparisonValue.Jumlah);
        Assert.Equal(["Kode", "06/12 B", "06/12 B (2)", "Rata-rata"], count.Headers);
        Assert.Equal(["Corner", "0", "1", "0.5"], count.Rows[0]);
        Assert.Equal(["Duel", "2", "1", "1.5"], count.Rows[1]);

        var percent = Comparison.Build([first, second], opponent: false, ComparisonValue.PersenBerhasil);
        // Tanpa hasil berarti kosong, dan tidak ikut rata-rata.
        Assert.Equal(["Duel", "50", "", "50"], percent.Rows[1]);

        var theirs = Comparison.Build([first, second], opponent: true, ComparisonValue.Jumlah);
        Assert.Equal(["Duel", "1", "0", "0.5"], theirs.Rows.Single());
    }

    /// <summary>Hanya jalan bila REKNO_FFMPEG diisi (dipasang di CI).</summary>
    [Fact]
    public async Task Salinan_ringan_lebih_kecil_dan_durasinya_sama()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var font = Environment.GetEnvironmentVariable("REKNO_FONT") ?? @"C:\Windows\Fonts\arial.ttf";
        var exporter = new VideoExporter(ffmpeg, font);
        exporter.Encoder = Environment.GetEnvironmentVariable("REKNO_ENCODER")
                           ?? await exporter.FindEncoderAsync(default);
        var source = Path.Combine(_folder, "sumber.mp4");
        await exporter.MakeSampleAsync(source, 6, default);
        var proxy = Path.Combine(_folder, "proxy", "ringan.mp4");
        await exporter.ProxyAsync(source, proxy, new Progress<int>(), default);

        var (a, b) = (await exporter.DurationAsync(source, default), await exporter.DurationAsync(proxy, default));
        Assert.InRange((a - b).Duration().TotalSeconds, 0, 0.2);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(proxy)!));
        var png = Path.Combine(_folder, "frame.png");
        await exporter.GrabFrameAsync(proxy, 1_000, png, default);
        // Tinggi gambar ada di byte 20-23 header PNG.
        var header = File.ReadAllBytes(png).AsSpan(20, 4);
        Assert.InRange(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header), 2, VideoExporter.ProxyHeight);
    }
}
