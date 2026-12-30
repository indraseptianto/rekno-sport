using Microsoft.Data.Sqlite;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public sealed class IntegrationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rekno").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    private static Match NewMatch(Library library) => new()
    {
        OurTeamId = library.GetOrAddTeam("A").Id, OpponentTeamId = library.GetOrAddTeam("B").Id
    };

    [Fact]
    public void Database_versi_1_ditingkatkan_tanpa_kehilangan_data()
    {
        var path = Path.Combine(_folder, "v1.db");
        var library = new Library(path);
        var match = NewMatch(library);
        library.SaveMatch(match);
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "DROP TABLE \"Playlists\"; ALTER TABLE \"Teams\" DROP COLUMN \"LogoPath\"; PRAGMA user_version = 1;";
            command.ExecuteNonQuery();
        }

        var upgraded = new Library(path);
        Assert.Single(upgraded.Matches());
        Assert.Equal(2, upgraded.Teams().Count);
        var playlist = new Playlist { MatchId = match.Id, Name = "p", Items = [new PlaylistItem { Title = "x" }] };
        upgraded.SavePlaylist(playlist);
        upgraded.SavePlaylist(playlist with { Name = "baru" });
        Assert.Equal("baru", Assert.Single(new Library(path).Playlists(match.Id)).Name);
        upgraded.DeletePlaylist(playlist.Id);
        Assert.Empty(upgraded.Playlists(match.Id));
        Assert.True(File.Exists(path + ".v1.bak"));
    }

    [Fact]
    public void Laporan_xlsx_dan_pdf_terbentuk()
    {
        var player = new Player { TeamId = Guid.NewGuid(), Name = "=Andi", Number = 7 };
        var data = new ReportData
        {
            Title = "A vs B", Players = [player], Periods = [], Codes = FootballTemplate.Default,
            Events = [new MatchEvent
            {
                Id = Guid.NewGuid(), Code = "Gol", StartMs = 0, EndMs = 1_000,
                PlayerIds = [player.Id], Note = "=1+1"
            }]
        };
        var xlsx = Path.Combine(_folder, "a.xlsx");
        var pdf = Path.Combine(_folder, "a.pdf");
        XlsxReport.Save(data, xlsx);
        PdfReport.Save(data, pdf);
        using var book = new ClosedXML.Excel.XLWorkbook(xlsx);
        var note = book.Worksheet("Event").Cell(2, 9);
        Assert.False(note.HasFormula);
        Assert.Equal("=1+1", note.GetString());
        Assert.True(new FileInfo(pdf).Length > 1_000);
    }

    /// <summary>Hanya jalan bila REKNO_FFMPEG diisi (dipasang di CI).</summary>
    [Fact]
    public async Task Ekspor_video_gabungan_dan_folder()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var font = Environment.GetEnvironmentVariable("REKNO_FONT") ?? @"C:\Windows\Fonts\arial.ttf";

        var source = Path.Combine(_folder, "sumber.mp4");
        var exporter = new VideoExporter(ffmpeg, font);
        exporter.Encoder = Environment.GetEnvironmentVariable("REKNO_ENCODER")
                           ?? await exporter.FindEncoderAsync(default);
        var make = System.Diagnostics.Process.Start(ffmpeg,
            ["-y", "-f", "lavfi", "-i", "testsrc=s=640x360:r=25:d=6", "-pix_fmt", "yuv420p",
             "-c:v", exporter.Encoder, source]);
        await make.WaitForExitAsync();
        Assert.Equal(0, make.ExitCode);

        var item = new PlaylistItem
        {
            StartMs = 1_000, EndMs = 3_000, Title = "Gol: 100%", Code = "Gol", Players = "7 Andi, 9 Budi", Minute = 1
        };
        var outputs = await exporter.ExportAsync(
            [new(item, source), new(item with { StartMs = 3_000, EndMs = 5_000 }, source)],
            new ExportOptions
            {
                OutputFolder = Path.Combine(_folder, "hasil"), Name = "gabungan",
                FoldersByCode = true, FoldersByPlayer = true
            }, null, default);

        Assert.Equal(7, outputs.Count);
        Assert.All(outputs, f => Assert.True(new FileInfo(f).Length > 1_000));
    }

    [Fact]
    public async Task Video_presentasi_berisi_slide_klip_dan_suara()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var font = Environment.GetEnvironmentVariable("REKNO_FONT") ?? @"C:\Windows\Fonts\arial.ttf";
        var exporter = new VideoExporter(ffmpeg, font);
        exporter.Encoder = Environment.GetEnvironmentVariable("REKNO_ENCODER")
                           ?? await exporter.FindEncoderAsync(default);
        var source = Path.Combine(_folder, "contoh.mp4");
        await exporter.MakeSampleAsync(source, 8, default);
        var card = Path.Combine(_folder, "slide.png");
        await exporter.GrabFrameAsync(source, 0, card, default);

        var edit = new VideoEdit().SetSpeed(new Span(2_000, 3_000), 0.5, 8_000);
        var parts = edit.Apply(new PlaylistItem { StartMs = 1_000, EndMs = 4_000, Title = "Gol" }, 8_000);
        var clips = parts.Select(p => new ExportClip(p, source) { Speed = edit.SpeedAt(p.StartMs) }).ToList();
        var file = await exporter.ExportReelAsync(
            card, [new ReelClip(clips, card) { Voices = [new VoiceTrack(source, 500, 1_000)] }],
            new ExportOptions { OutputFolder = Path.Combine(_folder, "reel"), Name = "presentasi" },
            2_000, true, null, default);

        // Dua slide 2 detik, klip 3 detik, ditambah 1 detik dari slow motion.
        var length = await exporter.DurationAsync(file, default);
        Assert.InRange(length.TotalSeconds, 7.7, 8.5);
    }

    [Fact]
    public async Task Ekspor_dengan_frame_beku_menambah_durasi()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("REKNO_FFMPEG");
        if (string.IsNullOrEmpty(ffmpeg)) return;
        var font = Environment.GetEnvironmentVariable("REKNO_FONT") ?? @"C:\Windows\Fonts\arial.ttf";
        var exporter = new VideoExporter(ffmpeg, font);
        exporter.Encoder = Environment.GetEnvironmentVariable("REKNO_ENCODER")
                           ?? await exporter.FindEncoderAsync(default);
        var source = Path.Combine(_folder, "contoh.mp4");
        await exporter.MakeSampleAsync(source, 6, default);
        var still = Path.Combine(_folder, "still.png");
        await exporter.GrabFrameAsync(source, 2_000, still, default);

        var scene = new Scene { TimeMs = 2_000, FreezeMs = 2_000 };
        var item = new PlaylistItem { StartMs = 1_000, EndMs = 4_000, Title = "Gol", Code = "Gol", Drawings = [scene] };
        var outputs = await exporter.ExportAsync(
            [new(item, source) { Stills = new Dictionary<Guid, string> { [scene.Id] = still } }],
            new ExportOptions { OutputFolder = Path.Combine(_folder, "beku") }, null, default);

        var length = await exporter.DurationAsync(Assert.Single(outputs), default);
        Assert.InRange(length.TotalSeconds, 4.7, 5.4);
    }
}
