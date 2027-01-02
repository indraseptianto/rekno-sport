using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Membuka setiap layar dengan data contoh dan menyimpan gambarnya. Dipakai di CI.</summary>
internal static class SmokeTest
{
    public static void Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var database = Path.Combine(folder, $"{Guid.NewGuid():N}.db");
        var library = new Library(database);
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
        foreach (var (side, bottom, name) in new[] { (1, 0, "tagging-detail"), (0, 1, "tagging-daftar") })
        {
            var window = new MainWindow(library, match);
            window.SideTabs.SelectedIndex = side;
            window.BottomTabs.SelectedIndex = bottom;
            Capture(window, folder, name, side == 1 ? window.ShowFirstEventDetail : null);
        }

        // Paket proyek: ekspor lalu impor ke database kosong.
        var package = Path.Combine(folder, "proyek.zip");
        ProjectPackage.Export(library, match.Id, package, includeVideo: true, null, CancellationToken.None);
        var other = new Library(Path.Combine(folder, $"{Guid.NewGuid():N}.db"));
        var imported = ProjectPackage.Import(
            other, package, Path.Combine(folder, "impor"), null, CancellationToken.None);
        if (other.LoadEvents(imported.Match.Id).Count != new Library(database).LoadEvents(match.Id).Count ||
            other.Videos(imported.Match.Id).Any(v => !File.Exists(v.Path)))
            throw new InvalidOperationException("Paket proyek tidak utuh.");

        List<MatchEvent> shown = [.. new Library(database).LoadEvents(match.Id)];
        var stats = new StatsWindow(library, match, shown);
        Capture(stats, folder, "statistik-matrix");
        foreach (var (tab, name) in new[] { (1, "statistik-ringkasan"), (2, "statistik-peta") })
        {
            var window = new StatsWindow(library, match, shown);
            window.Tabs.SelectedIndex = tab;
            Capture(window, folder, name);
        }
        // Tiap panel: ekspor, template, dan impor kembali lewat Excel dan JSON.
        var panels = new StatsWindow(library, match, shown);
        foreach (var panel in new[] { StatPanels.Matrix, StatPanels.Summary, StatPanels.Map })
        {
            panels.SaveTemplate(panel, Path.Combine(folder, $"template-{panel}.xlsx"));
            foreach (var type in new[] { "xlsx", "json" })
            {
                var statFile = Path.Combine(folder, $"statistik-{panel}.{type}");
                panels.ExportPanel(panel, statFile);
                if (panel != StatPanels.Map || shown.Any(e => e.Location is not null))
                    panels.ImportPanel(panel, statFile);
            }
        }
        Capture(panels, folder, "statistik-impor");
        foreach (var panel in library.LoadStats(match.Id).Keys) library.DeleteStats(match.Id, panel);

        var pdf = Path.Combine(folder, "laporan.pdf");
        new StatsWindow(library, match, shown).SavePdf(pdf);
        if (new FileInfo(pdf).Length < 1_000) throw new InvalidOperationException("PDF kosong.");

        var playlists = new PlaylistWindow(library, match, shown, shown[0]);
        Capture(playlists, folder, "playlist", playlists.RunSmoke);
        var items = library.Playlists(match.Id).Single().Items;
        if (items.Count != shown.Count) throw new InvalidOperationException("Isi playlist tidak sesuai.");
        List<ExportClip> clips = [.. items.Select(i => new ExportClip(i, file))];
        Capture(new ExportWindow(clips, "Contoh"), folder, "ekspor");
        Capture(new PlayerWindow(clips), folder, "presentasi");

        CheckDrawing(folder);

        var saved = new Library(database).LoadEvents(match.Id);
        // Penguasaan Kita berdurasi nol (ditekan di detik 0), jadi tidak disimpan.
        if (saved.Count != 4) throw new InvalidOperationException($"Harusnya 4 event tersimpan, ada {saved.Count}.");
    }

    /// <summary>Video presentasi sungguhan: slide, gambar, slow motion, dan transisi.</summary>
    private static void CheckReel(
        string folder, Library library, Match match, Video video, List<MatchEvent> events)
    {
        var playlist = new Playlist
        {
            MatchId = match.Id, Name = "Presentasi uji",
            Items = [.. events.Where(e => e.Drawings.Count > 0).Concat(events.Where(e => e.Drawings.Count == 0).Take(1))
                .Select(e => PlaylistItem.From(e, [], []) with { Note = "Catatan pelatih untuk klip ini" })]
        };
        var previous = library.LoadVideoEdit(video.Id);
        var first = playlist.Items[0];
        library.SaveVideoEdit(video.Id, new VideoEdit().SetSpeed(
            new Span(first.StartMs, first.StartMs + 1_000), 0.5, video.DurationMs > 0 ? video.DurationMs : long.MaxValue));
        var card = Path.Combine(folder, "slide-presentasi.png");
        SlideRenderer.Save(card, first.Title, "Menit 12, 9 Budi", first.Note, "1");
        var settings = new ReelSettings("Presentasi uji", "Garuda vs Elang", true, true, true, true, 720);
        var (file, skipped) = Wait(Reel.RenderAsync(
            library, playlist, settings, Path.Combine(folder, "presentasi-video"), Ffmpeg.Find(),
            new Progress<string>(), default));
        var length = Wait(Ffmpeg.Exporter(Ffmpeg.Find()).DurationAsync(file, default));
        var minimum = playlist.Items.Sum(i => i.EndMs - i.StartMs) + 3_000 * (playlist.Items.Count + 1);
        if (skipped != 0 || length.TotalMilliseconds < minimum)
            throw new InvalidOperationException($"Video presentasi terlalu pendek: {length}.");
        library.SaveVideoEdit(video.Id, previous);
        Capture(new ReelWindow(library, match, playlist), folder, "video-presentasi");
    }

    /// <summary>Data contoh, editor gambar, dan ekspor beku sungguhan bila FFmpeg tersedia.</summary>
    private static void CheckDrawing(string folder)
    {
        if (Ffmpeg.Find().Length == 0) throw new InvalidOperationException("FFmpeg tidak ada untuk uji gambar.");
        var library = new Library(Path.Combine(folder, "contoh.db"));
        var match = Wait(DemoData.CreateAsync(library, Path.Combine(folder, "contoh")));
        var events = library.LoadEvents(match.Id);
        var gol = events.Single(e => e.Drawings.Count > 0);
        var video = library.Videos(match.Id).Single();

        var exporter = Ffmpeg.Exporter(Ffmpeg.Find());
        var png = Path.Combine(folder, "frame-gol.png");
        Wait(exporter.GrabFrameAsync(video.Path, gol.Drawings[0].TimeMs, png, default));
        var frame = DrawingRenderer.Load(png);

        // Semua jenis bentuk dalam satu editor.
        var every = new Scene
        {
            TimeMs = gol.Drawings[0].TimeMs,
            Shapes = Enum.GetValues<ShapeKind>().Select((kind, i) => new Shape
            {
                Kind = kind, Text = "Contoh teks",
                Points = [new(0.08 + i % 5 * 0.19, 0.12 + i / 5 * 0.45), new(0.2 + i % 5 * 0.19, 0.3 + i / 5 * 0.45),
                    new(0.1 + i % 5 * 0.19, 0.4 + i / 5 * 0.45)]
            }).ToList()
        };
        Capture(new DrawWindow(frame, every), folder, "gambar");

        var feet = new[] { 0, 3, 4, 5, 6, 7, 8, 9 }.Select(i => VideoExporter.SampleFeet(i, 101)).ToList();

        // Semua efek baru sekaligus di atas frame, lengkap dan di tengah animasi.
        FramePoint Near(int i, double dx, double dy) => new(feet[i].X + dx, feet[i].Y + dy);
        List<Shape> effects =
        [
            new() { Kind = ShapeKind.Unit, Color = "#EF4444", Points = [feet[0], feet[1], feet[2]] },
            new() { Kind = ShapeKind.Disc, Color = "#FFFFFF", Points = [feet[3], feet[3]] },
            new() { Kind = ShapeKind.Beam, Color = "#EF4444", Points = [feet[4], feet[4]] },
            new() { Kind = ShapeKind.BlockArrow, Color = "#EF4444", Points = [feet[5], Near(5, 0.14, 0.12)] },
            new() { Kind = ShapeKind.Formation, Color = "#3B82F6", Points = [feet[6], feet[7]] },
            new() { Kind = ShapeKind.Run, Color = "#FFC53D", Points = [feet[7], Near(7, -0.12, -0.1)] }
        ];
        DrawingRenderer.SavePng(DrawingRenderer.Compose(frame, effects, behindPlayers: true),
            Path.Combine(folder, "efek.png"));
        DrawingRenderer.SavePng(DrawingRenderer.Compose(frame, effects, true, 0.25),
            Path.Combine(folder, "efek-animasi.png"));
        Capture(new DrawWindow(frame, gol.Drawings[0]), folder, "gambar-seret");

        // Zona, sorot kaki, teks lapangan, dan keterangan.
        List<Shape> zones =
        [
            new() { Kind = ShapeKind.ZoneSolid, Color = "#FFC53D", Points = [feet[0], feet[1], feet[2]] },
            new() { Kind = ShapeKind.ZoneStripes, Color = "#FFFFFF", Points = [feet[3], feet[4], feet[7], feet[6]] },
            new() { Kind = ShapeKind.Glow, Color = "#22C55E", Points = [feet[5], feet[5]] },
            new() { Kind = ShapeKind.GroundText, Color = "#FFFFFF", Text = "5v4 In Build Up",
                Points = [new(0.12, 0.93), new(0.55, 0.84)] },
            new() { Kind = ShapeKind.Caption, Color = "#FFFFFF", Text = "Attacking system: 3-box-3",
                Points = [new(0.72, 0.92)] }
        ];
        DrawingRenderer.SavePng(DrawingRenderer.Compose(frame, zones, behindPlayers: true),
            Path.Combine(folder, "zona.png"));

        // Kalibrasi lapangan: perspektif, garis offside, jarak, dan teks rebah.
        var pitch = new PitchCalibration(
            [new(0.55, 0.22), new(0.86, 0.80), new(0.42, 0.80), new(0.30, 0.22)], 40.32, 16.5);
        if (!pitch.IsValid) throw new InvalidOperationException("Kalibrasi uji tidak sah.");
        List<Shape> field =
        [
            new() { Kind = ShapeKind.Disc, Color = "#FFFFFF", Points = [new(0.50, 0.45), new(0.55, 0.45)] },
            new() { Kind = ShapeKind.Offside, Color = "#FFC53D", Points = [new(0.50, 0.45)] },
            new() { Kind = ShapeKind.Distance, Color = "#FFFFFF", Points = [new(0.50, 0.45), new(0.66, 0.68)] },
            new() { Kind = ShapeKind.GroundText, Color = "#FFFFFF", Text = "Jarak antar lini",
                Points = [new(0.46, 0.74), new(0.74, 0.74)] }
        ];
        DrawingRenderer.SavePng(DrawingRenderer.Compose(frame, field, false, 1, pitch),
            Path.Combine(folder, "lapangan.png"));
        Capture(new DrawWindow(frame, new Scene { Shapes = field, Pitch = pitch }), folder, "kalibrasi");

        // Jendela koreksi pelacakan, setelah frame-nya siap.
        var correct = new CorrectWindow(Ffmpeg.Find(), video.Path, gol.Drawings[0]);
        Capture(correct, folder, "koreksi", () =>
        {
            Wait(correct.Ready);
            correct.ShowStep(40);
        });

        CheckReel(folder, library, match, video, events);

        // Simpan proyek menghasilkan file yang bisa dibuka lagi.
        var saving = new MainWindow(library, match);
        Capture(saving, folder, "simpan", () =>
        {
            var file = saving.SaveProject(Path.Combine(folder, "proyek-simpan"));
            if (new FileInfo(file).Length < 500) throw new InvalidOperationException("File proyek kosong.");
        });

        // Timeline dengan strip gambar, klip terpilih, dan zoom.
        var editing = new MainWindow(library, match);
        Capture(editing, folder, "timeline", () =>
        {
            Wait(editing.FilmstripTask);
            editing.ShowFirstEventDetail();
            editing.SideTabs.SelectedIndex = 0;
        });

        // Tampilan saat kode sedang diseret ke timeline.
        var dragging = new MainWindow(library, match);
        Capture(dragging, folder, "seret-kode", () =>
        {
            Wait(dragging.FilmstripTask);
            dragging.Timeline.PreviewDrop("Tembakan", gol.StartMs + 2_000);
        });

        // Potong, buang satu bagian, dan bekukan dua momen.
        var cutting = new MainWindow(library, match);
        Capture(cutting, folder, "potong-beku", () =>
        {
            Wait(cutting.FilmstripTask);
            cutting.RunEditSmoke();
        });

        // Catatan momen, pemain dua tim, lineup, dan klip pemain.
        var lineup = new LineupWindow(library, match);
        var lineupFile = Path.Combine(folder, "lineup.xlsx");
        lineup.ExportFile(lineupFile);
        lineup.ImportFile(lineupFile);
        library.ImportPlayers(match.OpponentTeamId,
            [new Player { TeamId = match.OpponentTeamId, Number = 9, Name = "Penyerang Lawan" }]);
        var listed = new MainWindow(library, match);
        Capture(listed, folder, "catatan", () =>
        {
            Wait(listed.FilmstripTask);
            listed.RunListSmoke();
        });
        var players = new MainWindow(library, match);
        players.BottomTabs.SelectedItem = players.PlayerTab;
        Capture(players, folder, "klip-pemain");
        var tagged = library.LoadEvents(match.Id).SelectMany(x => x.PlayerIds).First();
        var player = library.Players(match.OurTeamId).Concat(library.Players(match.OpponentTeamId))
            .First(x => x.Id == tagged);
        var report = Path.Combine(folder, "pemain.pdf");
        players.SavePlayerPdf(player, report);
        if (new FileInfo(report).Length < 2_000) throw new InvalidOperationException("Laporan pemain kosong.");
        // Salinan ringan: dibuat, dipakai, dan posisi tetap bisa dikendalikan.
        var light = new MainWindow(library, match);
        Capture(light, folder, "salinan-ringan", () =>
        {
            Wait(light.FilmstripTask);
            Wait(light.CreateProxyAsync(light.CurrentVideo!));
            if (!light.PlayingProxy) throw new InvalidOperationException("Salinan ringan tidak dipakai.");
        });

        // Peta gawang: arah beberapa tembakan.
        var aimed = library.LoadEvents(match.Id);
        PitchPoint[] aims = [new(0.1, 0.15), new(0.85, 0.8), new(0.9, 0.2), new(1.12, 0.5), new(0.45, -0.2)];
        var aim = 0;
        library.SaveEvents(match.Id, [.. aimed.Select((x, i) => aim < aims.Length && i % 2 == 0
            ? x with { GoalPoint = aims[aim++], Code = aim % 3 == 0 ? "Gol" : "Tembakan" } : x)]);
        var goals = new StatsWindow(library, match, [.. library.LoadEvents(match.Id)]);
        goals.Tabs.SelectedIndex = 4;
        Capture(goals, folder, "statistik-gawang");
        var shooting = new MainWindow(library, match);
        shooting.SideTabs.SelectedIndex = 1;
        Capture(shooting, folder, "arah-tembakan", shooting.ShowFirstEventDetail);

        // Edit tabel: simpan lalu dimuat sebagai hasil edit.
        var tableEdit = new StatsWindow(library, match, [.. library.LoadEvents(match.Id)]);
        Capture(tableEdit, folder, "statistik-edit", () => tableEdit.StartEdit(StatPanels.Matrix));
        var tableSave = new StatsWindow(library, match, [.. library.LoadEvents(match.Id)]);
        Capture(tableSave, folder, "statistik-edit-ringkasan", () =>
        {
            tableSave.Tabs.SelectedIndex = 1;
            tableSave.StartEdit(StatPanels.Summary);
            tableSave.SaveEdit(StatPanels.Summary);
            if (!library.LoadStats(match.Id).ContainsKey(StatPanels.Summary))
                throw new InvalidOperationException("Hasil edit tidak tersimpan.");
            tableSave.StartEdit(StatPanels.Summary);
        });

        // Pass map: gambar, ekspor, template, dan impor kembali.
        var passing = new StatsWindow(library, match, [.. library.LoadEvents(match.Id)]);
        passing.Tabs.SelectedIndex = 3;
        Capture(passing, folder, "pass-map", () =>
        {
            foreach (var (a, b, c, d) in new[] { (0.2, 0.3, 0.45, 0.2), (0.45, 0.2, 0.6, 0.65), (0.5, 0.8, 0.88, 0.5) })
            {
                passing.Passes.Pick(new PitchPoint(a, b));
                passing.Passes.Pick(new PitchPoint(c, d));
            }
            var sheet = Path.Combine(folder, "operan.xlsx");
            passing.Passes.Export(sheet);
            passing.Passes.SaveTemplate(Path.Combine(folder, "template-operan.json"));
            if (passing.Passes.Import(sheet) != 0 || passing.Passes.Count != 3)
                throw new InvalidOperationException("Impor pass map menggandakan atau menghilangkan operan.");
        });

        // Perbandingan: dua pertandingan tambahan berisi tag.
        foreach (var (day, rival, count) in new[] { (6, "Latihan United", 4), (13, "Garuda Muda", 7) })
        {
            var other = new Match
            {
                OurTeamId = match.OurTeamId, OpponentTeamId = library.GetOrAddTeam(rival).Id,
                Date = new DateOnly(2026, 12, day)
            };
            library.SaveMatch(other);
            library.SaveEvents(other.Id, [.. Enumerable.Range(0, count * 3).Select(i => new MatchEvent
            {
                Id = Guid.NewGuid(), Code = new[] { "Build-up", "Duel", "Tembakan" }[i % 3], Team = i % 4 == 0 ? "Lawan" : "Kita",
                StartMs = i * 10_000, EndMs = i * 10_000 + 5_000,
                Labels = [new EventLabel("Hasil", i % 5 < 3 ? "Berhasil" : "Gagal")]
            })]);
        }
        var compare = new CompareWindow(library);
        Capture(compare, folder, "bandingkan", () =>
        {
            if (compare.RowCount == 0) throw new InvalidOperationException("Tabel perbandingan kosong.");
            var sheet = Path.Combine(folder, "perbandingan.xlsx");
            compare.Export(sheet);
            if (ReknoSport.Reports.StatSheet.Load(sheet).Count != 4)
                throw new InvalidOperationException("Ekspor perbandingan tidak lengkap.");
        });

        var updating = new LibraryWindow(library);
        updating.PreviewUpdate();
        Capture(updating, folder, "pembaruan");

        // Slow motion, zoom, dan rekaman suara (nada uji sebagai pengganti mikrofon).
        var tone = Path.Combine(folder, "suara.wav");
        using (var ffmpeg = System.Diagnostics.Process.Start(Ffmpeg.Find(),
                   ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=660:d=3", tone])!)
            ffmpeg.WaitForExit();
        var rich = new MainWindow(library, match);
        Capture(rich, folder, "zoom-suara", () =>
        {
            Wait(rich.FilmstripTask);
            rich.RunMediaSmoke(tone);
        });

        // Ekspor hasil edit: bagian dibuang hilang, frame beku menambah panjang.
        var edit = library.LoadVideoEdit(video.Id);
        var full = Wait(exporter.DurationAsync(video.Path, default)).TotalMilliseconds;
        var removedMs = edit.Removed.Sum(r => r.EndMs - r.StartMs);
        var heldMs = edit.Freezes.Sum(f => f.DurationMs) + library.LoadEvents(match.Id)
            .Where(x => x.VideoId == video.Id).SelectMany(x => x.Drawings)
            .Where(s => edit.RemovedAt(s.TimeMs) is null && edit.FreezeNear(s.TimeMs) is null)
            .Sum(s => s.FreezeMs);
        // Slow motion memanjangkan bagiannya.
        var slowedMs = edit.Speeds.Sum(s => (s.EndMs - s.StartMs) * (1 / s.Factor - 1));
        heldMs += (long)slowedMs;
        var edited = Wait(rich.RenderEditAsync(
            Ffmpeg.Find(), Path.Combine(folder, "hasil-edit.mp4"), null, 720, null, default));
        var editedMs = Wait(exporter.DurationAsync(edited, default)).TotalMilliseconds;
        Console.WriteLine($"Hasil edit {editedMs} ms, harapan {full - removedMs + heldMs} ms.");
        if (Math.Abs(editedMs - (full - removedMs + heldMs)) > 1_500)
            throw new InvalidOperationException("Panjang hasil edit tidak sesuai.");
        File.Delete(edited);

        var item = PlaylistItem.From(gol, library.Players(match.OurTeamId), library.Periods(match.Id));
        var stills = Path.Combine(folder, "beku");
        var clips = Wait(Ffmpeg.PrepareStillsAsync([new ExportClip(item, video.Path)], stills));
        var output = Wait(exporter.ExportAsync(clips,
            new ExportOptions { OutputFolder = Path.Combine(folder, "hasil"), ShowCode = false, ShowPlayers = false, ShowMinute = false },
            null, default)).Single();

        var length = Wait(exporter.DurationAsync(output, default)).TotalMilliseconds;
        var expected = item.EndMs - item.StartMs + gol.Drawings[0].FreezeMs;
        if (Math.Abs(length - expected) > 500)
            throw new InvalidOperationException($"Durasi ekspor {length} ms, harusnya {expected} ms.");

        // Gambar di hasil ekspor harus sama dengan pratinjau (PRD 5.5).
        var exported = Path.Combine(folder, "ekspor-beku.png");
        Wait(exporter.GrabFrameAsync(output, gol.Drawings[0].TimeMs - item.StartMs + 1_000, exported, default));
        if (clips[0].Intros.Count != 1) throw new InvalidOperationException("Animasi masuk tidak dibuat.");
        var preview = DrawingRenderer.Load(clips[0].Stills.Values.Single());
        var difference = Difference(preview, DrawingRenderer.Load(exported));
        Console.WriteLine($"Selisih rata-rata ekspor vs pratinjau: {difference:0.00}");
        if (difference > 8) throw new InvalidOperationException($"Ekspor berbeda dari pratinjau: {difference:0.00}");
        File.Copy(exported, Path.Combine(folder, "hasil-ekspor.png"), overwrite: true);

        // Dua detik setelah video jalan lagi: cincin harus sudah berpindah bersama pemain.
        var scene = gol.Drawings[0];
        if (!scene.Follows) throw new InvalidOperationException("Data contoh tidak punya hasil pelacakan.");
        Wait(exporter.GrabFrameAsync(output, scene.TimeMs - item.StartMs + scene.FreezeMs + 2_000,
            Path.Combine(folder, "hasil-ikut.png"), default));
    }

    /// <summary>Selisih rata-rata per kanal warna pada ukuran pratinjau.</summary>
    private static double Difference(BitmapSource expected, BitmapSource actual)
    {
        byte[] Pixels(BitmapSource image)
        {
            var scaled = new TransformedBitmap(image, new ScaleTransform(
                (double)expected.PixelWidth / image.PixelWidth, (double)expected.PixelHeight / image.PixelHeight));
            var converted = new FormatConvertedBitmap(scaled, PixelFormats.Bgr32, null, 0);
            var data = new byte[expected.PixelWidth * expected.PixelHeight * 4];
            converted.CopyPixels(data, expected.PixelWidth * 4, 0);
            return data;
        }
        var (a, b) = (Pixels(expected), Pixels(actual));
        long total = 0;
        for (var i = 0; i < a.Length; i++)
            if (i % 4 != 3) total += Math.Abs(a[i] - b[i]);
        return total / (a.Length * 0.75);
    }

    private static T Wait<T>(Task<T> task)
    {
        Wait((Task)task);
        return task.Result;
    }

    // Menunggu tanpa memblokir dispatcher.
    private static void Wait(Task task)
    {
        while (!task.IsCompleted)
        {
            Pump();
            Thread.Sleep(20);
        }
        task.GetAwaiter().GetResult();
    }

    private static void Capture(Window window, string folder, string name, Action? act = null)
    {
        window.Show();
        Pump();
        act?.Invoke();
        Pump();
        Snapshot.Save((FrameworkElement)window.Content, window.Background, Path.Combine(folder, name + ".png"));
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
