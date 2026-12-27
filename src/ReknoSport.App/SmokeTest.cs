using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ReknoSport.Data;
using ReknoSport.Domain;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Membuka setiap layar dengan data contoh dan menyimpan gambarnya. Dipakai di CI.</summary>
internal static class SmokeTest
{
    public static void Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var library = new Library(Path.Combine(folder, $"{Guid.NewGuid():N}.db"));
        var our = library.GetOrAddTeam("Garuda");
        var opponent = library.GetOrAddTeam("Elang");
        library.ImportPlayers(our.Id, Enumerable.Range(1, 11)
            .Select(i => new Player { TeamId = our.Id, Number = i, Name = $"Pemain {i}" }));
        var match = new Match
        {
            OurTeamId = our.Id, OpponentTeamId = opponent.Id, Date = new DateOnly(2026, 12, 27),
            Competition = "Liga Contoh", ScoreOur = 2, ScoreOpponent = 1
        };
        library.SaveMatch(match);
        library.SaveLineup(match.Id, library.Players(our.Id)
            .Select(p => new LineupEntry { MatchId = match.Id, PlayerId = p.Id, IsStarter = true }));
        var file = Path.Combine(folder, "contoh.mp4");
        File.WriteAllBytes(file, new byte[1024]);
        var video = new Video
        {
            MatchId = match.Id, Path = file, Order = 1, DurationMs = 2_700_000, Fingerprint = Fingerprint.Of(file)
        };
        library.SaveVideo(video);
        library.SetPeriod(match.Id, new Period(1, 0, 0, video.Id));

        Capture(new LibraryWindow(library), folder, "library");
        Capture(new MatchDialog(library, match), folder, "match");
        Capture(new TeamsWindow(library), folder, "teams");
        Capture(new LineupWindow(library, match), folder, "lineup");
        Capture(new TemplateWindow(library.LoadTemplate(match.Id)), folder, "template");
        var main = new MainWindow(library, match);
        Capture(main, folder, "tagging", main.RunSmoke);

        var saved = new Library(Path.Combine(folder, Directory.GetFiles(folder, "*.db")[0])).LoadEvents(match.Id);
        // Penguasaan Kita berdurasi nol (ditekan di detik 0), jadi tidak disimpan.
        if (saved.Count != 4) throw new InvalidOperationException($"Harusnya 4 event tersimpan, ada {saved.Count}.");
    }

    private static void Capture(Window window, string folder, string name, Action? act = null)
    {
        window.Show();
        Pump();
        act?.Invoke();
        Pump();
        var root = (FrameworkElement)window.Content;
        var width = (int)Math.Ceiling(root.ActualWidth);
        var height = (int)Math.Ceiling(root.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var area = new Rect(0, 0, width, height);
            dc.DrawRectangle(window.Background ?? Brushes.White, null, area);
            dc.DrawRectangle(new VisualBrush(root), null, area);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(folder, name + ".png")))
            encoder.Save(stream);
        window.Close();
    }

    /// <summary>Menjalankan antrean dispatcher sampai layout selesai.</summary>
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
