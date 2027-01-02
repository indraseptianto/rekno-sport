using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.Win32;
using ReknoSport.Data;
using Match = ReknoSport.Domain.Match;
using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Interop;

namespace ReknoSport.App;

public partial class MainWindow : Window
{
    private sealed record EventItem(Guid Id, string Minute, string Time, string Code, string Detail, Brush Color)
    {
        public override string ToString() => $"{Minute} {Code} {Detail}";
    }

    private sealed record VideoItem(Video Video, string Text)
    {
        public override string ToString() => Text;
    }

    private sealed record PlayerItem(Guid? Id, string Text)
    {
        public override string ToString() => Text;
    }


    private readonly Library _library;
    private readonly Match _match;
    private TaggingSession _session;
    private IReadOnlyList<CodeButton> _codes;
    private List<Video> _videos = [];
    private List<Period> _periods = [];
    private List<Player> _players = [];
    private List<LineupEntry> _lineup = [];
    private Video? _video;
    private List<MatchEvent> _shown = [];
    private long? _pendingSeekMs;
    private int? _stripMinute;
    private readonly Dictionary<string, Button> _codeButtons = [];
    private bool _playing;
    private bool _refreshing;

    public MainWindow(Library library, Match match)
    {
        _library = library;
        _match = match;
        _codes = library.LoadTemplate(match.Id);
        _session = new TaggingSession(library.LoadEvents(match.Id));
        InitializeComponent();
        Moving.Source = MovingScene;

        ShowScoreboard();

        _refreshing = true;
        SpeedBox.ItemsSource = new[] { 0.25, 0.5, 1.0, 1.5, 2.0, 4.0 };
        SpeedBox.SelectedItem = 1.0;
        SetChoices(FilterTeam, "Semua tim", "Kita", "Lawan");
        SetChoices(FilterLabel, "Semua label", "Berhasil", "Gagal", "Kiri", "Tengah", "Kanan", "Ditekan", "Bebas");
        SetChoices(FilterHalf, "Semua babak", "1", "2");
        SetChoices(FilterRating, "Semua nilai", nameof(Rating.Good), nameof(Rating.Bad));
        LoadSquad();
        BuildCodePanel();
        _refreshing = false;

        Pitch.Picked += point => Change(id => _session.AddPoint(id, point));
        UpdateItem.Header = $"Cek pembaruan (versi {Updates.Current})";
        Goal.Picked += point => Change(id => _session.SetGoalPoint(id, point));
        Timeline.Selected += id =>
        {
            SelectEvent(id);
            SideTabs.SelectedIndex = 1;
        };
        Timeline.Selected += _ =>
        {
            (_piece, _selectedFreeze) = (null, null);
            Timeline.SelectVideo(null, null);
        };
        Closing += (_, _) => CommitNote();
        WireEditing();
        Timeline.SeekRequested += SeekTo;
        Timeline.DragStarted += PauseVideo;
        Timeline.ZoomRequested += ZoomAt;
        Timeline.Adjusted += (id, start, end) =>
        {
            _session.AdjustTimes(id, start, end);
            Persist();
        };
        Timeline.DeleteRequested += DeleteClips;
        Timeline.CodeDropped += DropCode;
        TimelineScroll.SizeChanged += (_, _) => ResizeTimeline();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Closing += (_, _) =>
        {
            timer.Stop();
            _filmstrip?.Cancel();
            if (_video is not null) { _session.StopAll(NowMs); SaveEvents(); }
            Video.Close();
        };
        Loaded += (_, _) =>
        {
            if (!App.Smoke) WindowState = WindowState.Maximized;
            LoadVideos(null);
        };
    }

    private long NowMs => (long)Video.Position.TotalMilliseconds;
    // Nilai yang disimpan tetap "Kita"/"Lawan"; tombol menampilkan nama tim.
    private string Team => TeamThem.IsChecked == true ? "Lawan" : "Kita";

    private void ShowScoreboard()
    {
        var teams = _library.Teams().ToDictionary(t => t.Id, t => t.Name);
        OurName.Text = teams.GetValueOrDefault(_match.OurTeamId) ?? "Kita";
        OpponentName.Text = teams.GetValueOrDefault(_match.OpponentTeamId) ?? "Lawan";
        ScoreText.Text = _match.ScoreOur is null || _match.ScoreOpponent is null
            ? "vs" : $"{_match.ScoreOur} - {_match.ScoreOpponent}";
        MatchInfo.Text = $"{_match.Competition}  {_match.Date:dd MMM yyyy}".Trim();
        TeamUs.Content = OurName.Text;
        TeamThem.Content = OpponentName.Text;
        TeamUs.Checked += (_, _) => { _armed.Clear(); BuildArmedPlayers(); };
        TeamThem.Checked += (_, _) => { _armed.Clear(); BuildArmedPlayers(); };
    }

    private Brush CodeBrush(string name) =>
        _codes.FirstOrDefault(c => c.Name == name) is { } code
            ? (Brush)new BrushConverter().ConvertFromString(code.Color)!
            : Brushes.Gray;

    private void OnMore(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu!.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void Tick()
    {
        PlayEdit();
        TimeText.Text = Format(NowMs);
        _editTime?.SetValue(TextBlock.TextProperty, $"Posisi {Format(NowMs)}");
        Timeline.PositionMs = NowMs;
        if (_playing && !Timeline.IsDragging) FollowPlayhead();
        PlayButton.Content = _playing ? "Jeda" : "Putar";
        if (CurrentMinute != _stripMinute) BuildPlayerStrip();
    }

    private int? CurrentMinute =>
        _video is null ? null : MatchClock.Minute(_periods.Where(p => p.VideoId == _video.Id), NowMs);

    private void LoadSquad()
    {
        _players = [.. _library.Players(_match.OurTeamId), .. _library.Players(_match.OpponentTeamId)];
        _lineup = _library.Lineup(_match.Id);
        var items = new List<PlayerItem> { new(null, "Semua pemain") };
        items.AddRange(_players.Select(p => new PlayerItem(p.Id, $"{p.Number} {p.Name}")));
        FilterPlayer.ItemsSource = items;
        FilterPlayer.SelectedIndex = 0;
        Timeline.Players = _players;
        BuildSquadList();
        BuildArmedPlayers();
    }

    private void LoadVideos(Guid? select)
    {
        _videos = _library.Videos(_match.Id);
        _periods = _library.Periods(_match.Id);
        var items = _videos.Select((v, i) => new VideoItem(v, $"{i + 1}. {Path.GetFileName(v.Path)}")).ToList();
        VideoBox.ItemsSource = items;
        VideoBox.SelectedItem = items.FirstOrDefault(i => i.Video.Id == select) ?? items.FirstOrDefault();
        Refresh();
    }

    private static string Format(long ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}";

    // Item pertama berarti tidak disaring.
    private static void SetChoices(ComboBox box, string all, params string[] values)
    {
        box.ItemsSource = new[] { all }.Concat(values).ToList();
        box.SelectedIndex = 0;
    }

    private static string? Choice(ComboBox box) => box.SelectedIndex > 0 ? (string)box.SelectedItem : null;

    private void BuildCodePanel()
    {
        var names = _codes.Select(c => c.Name).ToArray();
        CodeBox.ItemsSource = names;
        // Event lama bisa memakai kode yang sudah tidak ada di template.
        SetChoices(FilterCode, "Semua kode", names.Union(_session.Events.Select(e => e.Code)).ToArray());
        CodePanel.Children.Clear();
        _codeButtons.Clear();
        foreach (var group in _codes.Where(c => c.Visible).GroupBy(c => c.Group))
        {
            CodePanel.Children.Add(new TextBlock
            {
                Text = group.Key, Margin = new Thickness(0, 10, 0, 5),
                Style = (Style)FindResource("MutedText")
            });
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var code in group)
            {
                var button = CodeTile(code);
                _codeButtons[code.Name] = button;
                grid.Children.Add(button);
            }
            CodePanel.Children.Add(grid);
        }
    }

    /// <summary>Petak kode: garis warna, nama, dan tombol keyboard.</summary>
    private Button CodeTile(CodeButton code)
    {
        var content = new DockPanel { MinHeight = 30 };
        var bar = new Border
        {
            Width = 4, CornerRadius = new CornerRadius(2), Background = CodeBrush(code.Name),
            Margin = new Thickness(0, 0, 8, 0)
        };
        var key = new Border
        {
            CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1, 1, 1, 2),
            BorderBrush = (Brush)FindResource("Line"), Width = 20, Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = code.Hotkey.ToString(), FontFamily = (FontFamily)FindResource("ScoreFont"),
                Foreground = (Brush)FindResource("Muted"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        DockPanel.SetDock(bar, Dock.Left);
        DockPanel.SetDock(key, Dock.Right);
        content.Children.Add(bar);
        content.Children.Add(key);
        content.Children.Add(new TextBlock
        {
            Text = code.Name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        });
        var button = new Button
        {
            Content = content, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 6, 6),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = code.Name
        };
        button.Style = (Style)FindResource(typeof(Button));
        button.Click += (_, _) => Press(code);
        button.ToolTip = $"{code.Name}: klik untuk menandai, atau seret ke timeline";
        Point? pressed = null;
        button.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(button);
        button.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        button.PreviewMouseMove += (_, e) =>
        {
            if (pressed is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            var moved = e.GetPosition(button) - start;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            pressed = null;
            // Lepas tombol dulu supaya seretan tidak dihitung sebagai klik.
            button.ReleaseMouseCapture();
            BottomTabs.SelectedIndex = 0;
            DragDrop.DoDragDrop(button, new DataObject(TimelineView.CodeFormat, code.Name), DragDropEffects.Copy);
        };
        return button;
    }

    private void Press(CodeButton code)
    {
        if (_video is null)
        {
            StatusText.Text = "Tambah video dulu.";
            return;
        }
        var chosen = _armed.Count;
        // Pilihan pemain hanya berlaku untuk satu tag.
        if (_session.Press(code, NowMs, Team, [.. _armed])) _armed.Clear();
        Persist();
        BuildArmedPlayers();
        if (chosen > 0 && _armed.Count == 0) StatusText.Text = $"{code.Name} ditandai untuk {chosen} pemain.";
    }

    private void DropCode(string name, long ms)
    {
        if (_video is null || _codes.FirstOrDefault(c => c.Name == name) is not { } code)
        {
            StatusText.Text = "Tambah video dulu.";
            return;
        }
        var id = _session.Insert(code, ms, Team, [.. _armed]);
        _armed.Clear();
        Persist();
        BuildArmedPlayers();
        SelectEvent(id);
        SeekTo(_session.Events.First(e => e.Id == id).StartMs);
    }

    private void DeleteClips(IReadOnlyCollection<Guid> ids)
    {
        _session.Delete(ids);
        Persist();
        StatusText.Text = $"{ids.Count} klip dihapus. Ctrl+Z untuk mengembalikan.";
    }

    private void SaveEvents()
    {
        try
        {
            _library.SaveEvents(_match.Id, _session.Events);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Gagal menyimpan: {ex.Message}");
        }
    }

    private void Persist()
    {
        SaveEvents();
        Refresh();
    }

    private void Refresh()
    {
        if (_refreshing) return;
        var selected = (EventList.SelectedItem as EventItem)?.Id;
        var filter = new EventFilter(
            Code: Choice(FilterCode),
            Team: Choice(FilterTeam),
            Label: Choice(FilterLabel),
            Half: int.TryParse(Choice(FilterHalf), out var half) ? half : null,
            MinuteFrom: int.TryParse(MinuteFromBox.Text, out var from) ? from : null,
            MinuteTo: int.TryParse(MinuteToBox.Text, out var to) ? to : null,
            FavoriteOnly: FilterFavorite.IsChecked == true,
            Rating: Enum.TryParse<Rating>(Choice(FilterRating), out var rating) ? rating : null,
            PlayerId: (FilterPlayer.SelectedItem as PlayerItem)?.Id);
        var order = _videos.Select((v, i) => (v.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var shown = filter.Apply(_session.Events, _periods)
            .OrderBy(e => order.GetValueOrDefault(e.VideoId)).ThenBy(e => e.StartMs).ToList();
        _shown = shown;
        BuildSquadList();
        BuildNotes();
        var numbers = _players.ToDictionary(p => p.Id, p => p.Number);
        var items = shown.Select(e =>
        {
            var minute = MatchClock.Minute(_periods, e);
            var labels = string.Join(", ", e.Labels.Select(l => l.Text));
            var who = string.Join(" ", e.PlayerIds.Where(numbers.ContainsKey).Select(id => $"#{numbers[id]}"));
            var marks = (e.Drawings.Count > 0 ? " \u270e" : "") + (e.IsFavorite ? " \u2605" : "") + (e.Rating == Rating.None ? "" : $" {e.Rating}");
            var video = _videos.Count > 1 ? $"V{order.GetValueOrDefault(e.VideoId) + 1} " : "";
            var detail = string.Join("   ", new[]
            {
                e.Team == "Lawan" ? OpponentName.Text : OurName.Text, who, labels + marks, e.Note
            }.Where(x => x.Length > 0));
            return new EventItem(e.Id, minute is null ? "--" : minute + "'",
                $"{video}{Format(e.StartMs)}-{Format(e.EndMs)}", e.Code, detail, CodeBrush(e.Code));
        }).ToList();
        _refreshing = true;
        EventList.ItemsSource = items;
        EventList.SelectedItem = items.FirstOrDefault(i => i.Id == selected);
        _refreshing = false;
        var recording = _session.Recording.Count == 0 ? "" : "Merekam: " + string.Join(", ", _session.Recording);
        StatusText.Text = $"{items.Count} dari {_session.Events.Count} event   {recording}";
        // Kode kontinu yang sedang merekam diberi bingkai aksen.
        foreach (var (name, button) in _codeButtons)
        {
            var on = _session.Recording.Contains(name);
            button.BorderBrush = on ? (Brush)FindResource("Accent") : Brushes.Transparent;
            button.BorderThickness = new Thickness(on ? 2 : 1);
        }

        EmptyVideo.Visibility = _videos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var onVideo = shown.Where(e => e.VideoId == _video?.Id).ToList();
        var duration = _video is { DurationMs: > 0 } v ? v.DurationMs : onVideo.Select(e => e.EndMs).DefaultIfEmpty(1).Max();
        Timeline.Periods = _periods.Where(p => p.VideoId == _video?.Id).ToList();
        Timeline.Show(onVideo, _codes, duration, (EventList.SelectedItem as EventItem)?.Id);
        ShowSelection();
    }

    /// <summary>Catatan, lokasi, dan pemain mengikuti event yang menjadi sasaran.</summary>
    private void ShowSelection()
    {
        var target = Target;
        if (!NoteBox.IsKeyboardFocused) NoteBox.Text = target?.Note ?? "";
        Pitch.Show(target?.Location, target?.EndLocation);
        Goal.Show(target?.GoalPoint);
        GoalText.Text = target?.GoalPoint is { } shot
            ? $"Arah tembakan: {GoalMouth.Describe(shot)}"
            : "Arah tembakan: klik di gawang, atau di luarnya bila melenceng.";
        TargetTitle.Text = target?.Code ?? "Belum ada event";
        TargetTime.Text = target is null
            ? "Tandai dari tab Kode, atau pilih event di daftar."
            : $"{Format(target.StartMs)} sampai {Format(target.EndMs)}";
        Mark(SuccessButton, target?.Labels.Any(l => l.Text == "Berhasil") == true);
        Mark(FailButton, target?.Labels.Any(l => l.Text == "Gagal") == true);
        Mark(FavoriteButton, target?.IsFavorite == true);
        Mark(GoodButton, target?.Rating == Rating.Good);
        Mark(BadButton, target?.Rating == Rating.Bad);
        foreach (var chip in LabelPanel.Children.OfType<Button>().Where(b => ((string)b.Tag).Contains('|')))
            Mark(chip, target?.Labels.Any(l => $"{l.Group}|{l.Text}" == (string)chip.Tag) == true);
        BuildPlayerStrip();
        BuildSceneList(target);
    }

    private void BuildSceneList(MatchEvent? target)
    {
        ScenePanel.Children.Clear();
        foreach (var scene in target?.Drawings ?? [])
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var remove = new Button { Content = "Hapus", Padding = new Thickness(10, 4, 10, 4) };
            var edit = new Button
            {
                Content = "Ubah", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0)
            };
            var eventId = target!.Id;
            var current = scene;
            remove.Click += (_, _) => { _session.RemoveScene(eventId, current.Id); Persist(); };
            edit.Click += async (_, _) => await EditSceneAsync(eventId, current);
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(edit, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(edit);
            if (scene.Follows && scene.Tracks.Count > 0)
            {
                var correct = new Button
                {
                    Content = "Koreksi", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = "Betulkan cincin yang lepas dari pemain"
                };
                correct.Click += (_, _) => CorrectTracking(eventId, current);
                DockPanel.SetDock(correct, Dock.Right);
                row.Children.Add(correct);
            }
            row.Children.Add(new TextBlock
            {
                Text = $"{Format(scene.TimeMs)}, berhenti {scene.FreezeMs / 1000} dtk" +
                       (scene.Follows ? $", ikut {scene.FollowMs / 1000} dtk" : ""),
                VerticalAlignment = VerticalAlignment.Center
            });
            ScenePanel.Children.Add(row);
        }
        if (ScenePanel.Children.Count == 0)
            ScenePanel.Children.Add(new TextBlock
            {
                Text = "Belum ada. Jeda di momennya, lalu klik Gambar.", TextWrapping = TextWrapping.Wrap,
                Style = (Style)FindResource("MutedText")
            });
    }

    private async void OnDraw(object sender, RoutedEventArgs e) => await DrawAsync();

    /// <summary>Gambar menempel pada event yang mencakup posisi video saat ini.</summary>
    private async Task DrawAsync()
    {
        if (_video is null)
        {
            StatusText.Text = "Tambah video dulu.";
            return;
        }
        PauseVideo();
        var now = NowMs;
        bool Covers(MatchEvent x) => x.VideoId == _video.Id && now >= x.StartMs && now < x.EndMs;
        var target = Target is { } selected && Covers(selected)
            ? selected
            // Yang terpendek paling spesifik (bukan rekaman penguasaan yang panjang).
            : _session.Events.Where(Covers).MinBy(x => x.EndMs - x.StartMs);
        var scene = target?.Drawings.FirstOrDefault(s => Math.Abs(s.TimeMs - now) < 200) ?? new Scene { TimeMs = now };
        await EditSceneAsync(target?.Id, scene);
    }

    /// <param name="existing">Null: belum ada event di momen ini; dibuat saat gambar disimpan.</param>
    private async Task EditSceneAsync(Guid? existing, Scene scene)
    {
        var target = _session.Events.FirstOrDefault(x => x.Id == existing);
        if (_video is null || (existing is not null && target is null)) return;
        if (target is not null && target.VideoId != _video.Id)
        {
            StatusText.Text = "Buka dulu video tempat event ini berada.";
            return;
        }
        var ffmpeg = Ffmpeg.Find();
        if (ffmpeg.Length == 0)
        {
            Ui.Error(this, Ffmpeg.Missing);
            return;
        }
        var folder = Ffmpeg.TempFolder();
        DrawButton.IsEnabled = false;
        try
        {
            Directory.CreateDirectory(folder);
            var png = Path.Combine(folder, "frame.png");
            await Ffmpeg.Exporter(ffmpeg).GrabFrameAsync(_video.Path, scene.TimeMs, png, CancellationToken.None);
            var editor = new DrawWindow(DrawingRenderer.Load(png), scene) { Owner = this };
            if (editor.ShowDialog() != true) return;
            var result = editor.Result!;
            if (existing is null && result.Shapes.Count == 0) return;
            var eventId = existing ?? NewDrawingEvent(result);
            _session.SetScene(eventId, result);
            Persist();
            SelectEvent(eventId);
            SideTabs.SelectedIndex = 1;
            await TrackAsync(ffmpeg, _video.Path, eventId, result);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, $"Gambar gagal dibuka: {ex.Message}");
        }
        finally
        {
            DrawButton.IsEnabled = true;
            Ffmpeg.TryDelete(folder);
        }
    }

    private void CorrectTracking(Guid eventId, Scene scene)
    {
        if (_video is null || _session.Events.FirstOrDefault(x => x.Id == eventId)?.VideoId != _video.Id) return;
        var ffmpeg = Ffmpeg.Find();
        if (ffmpeg.Length == 0)
        {
            Ui.Error(this, Ffmpeg.Missing);
            return;
        }
        PauseVideo();
        var window = new CorrectWindow(ffmpeg, _video.Path, scene) { Owner = this };
        if (window.ShowDialog() != true) return;
        _session.SetScene(eventId, window.Result!);
        Persist();
        SelectEvent(eventId);
        SideTabs.SelectedIndex = 1;
    }

    // Menggambar tanpa menandai dulu: dibuatkan event berkode "Gambar".
    private Guid NewDrawingEvent(Scene scene)
    {
        var code = new CodeButton("Gambar", "Lainnya", 'G', CodeMode.Instant,
            3_000, Math.Max(5_000, scene.FollowMs), "#F59E0B", null, true);
        _session.Press(code, scene.TimeMs, Team);
        return _session.LastCreatedId!.Value;
    }

    /// <summary>Melacak pemain yang diberi gambar, lalu menyimpan jalurnya di scene.</summary>
    private async Task TrackAsync(string ffmpeg, string video, Guid eventId, Scene scene)
    {
        if (scene.FollowMs <= 0 || scene.Shapes.Count == 0 || scene.Follows) return;
        if (!Follow.CanFollow(scene.Shapes))
        {
            StatusText.Text = "Gambar tersimpan. Supaya bisa mengikuti, pakai Cakram, Cincin, Formasi, atau Zona pemain.";
            return;
        }
        using var cancel = new CancellationTokenSource();
        void Stop(object? sender, EventArgs e) => cancel.Cancel();
        Closed += Stop;
        try
        {
            var progress = new Progress<double>(p => StatusText.Text = $"Melacak pemain… {p:P0}");
            var found = await new PlayerTracker(ffmpeg).TrackAsync(video, scene, progress, cancel.Token);
            // Gambar bisa sudah dihapus atau diubah selama pelacakan.
            var current = _session.Events.FirstOrDefault(x => x.Id == eventId)?.Drawings
                .FirstOrDefault(s => s.Id == scene.Id);
            if (!ReferenceEquals(current, scene)) return;
            _session.SetScene(eventId, scene with { Tracks = found.Tracks, Camera = found.Camera });
            Persist();
            StatusText.Text = "Pelacakan selesai. Putar dari momen gambar untuk melihat hasilnya.";
            SeekTo(scene.TimeMs);
        }
        catch (OperationCanceledException) { /* jendela ditutup */ }
        finally
        {
            Closed -= Stop;
        }
    }

    /// <summary>Gambar bergerak yang berlaku pada posisi video sekarang.</summary>
    private (Scene, long, Size)? MovingScene()
    {
        if (_video is null || Video.NaturalVideoWidth == 0) return null;
        var now = NowMs;
        var drawings = _session.Events.Where(e => e.VideoId == _video.Id).SelectMany(e => e.Drawings);
        // Saat frame ditahan, gambar di momen itu ikut tampil.
        if (_frozen is { } held && drawings.FirstOrDefault(s => Math.Abs(s.TimeMs - held.AtMs) <= 200) is { } still)
            return (still, 0, new Size(Video.NaturalVideoWidth, Video.NaturalVideoHeight));
        var scene = drawings
            .LastOrDefault(s => s.Follows && now >= s.TimeMs && now <= s.TimeMs + s.FollowMs);
        return scene is null ? null : (scene, now - scene.TimeMs, new Size(Video.NaturalVideoWidth, Video.NaturalVideoHeight));
    }

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(App.DataFolder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(App.DataFolder)
        {
            UseShellExecute = true
        });
    }

    private void Mark(Button button, bool on)
    {
        if (on) button.Style = (Style)FindResource("ChipOn");
        else button.Style = (Style)FindResource(button.Parent == LabelPanel ? "Chip" : typeof(Button));
        // Tombol di bilah kontrol tidak memakai jarak chip.
        if (button.Parent != LabelPanel) button.Margin = new Thickness(0, 0, 6, 0);
        button.Padding = new Thickness(12, 6, 12, 6);
    }

    private void BuildPlayerStrip()
    {
        var target = Target;
        _stripMinute = CurrentMinute;
        BuildTimelinePlayers(target);
        PlayerPanel.Children.Clear();
        var side = target?.Team.Length > 0 ? target.Team : Team;
        var teamId = side == "Lawan" ? _match.OpponentTeamId : _match.OurTeamId;
        var minute = target is null ? _stripMinute : MatchClock.Minute(_periods, target);
        var active = _lineup.Where(l => minute is null ? l.IsStarter : l.IsActive(minute.Value))
            .Select(l => l.PlayerId).ToHashSet();
        var squad = _players.Where(p => p.TeamId == teamId);
        // Tanpa lineup, tampilkan seluruh skuad.
        if (_lineup.Count > 0)
            squad = squad.Where(p => active.Contains(p.Id) || target?.PlayerIds.Contains(p.Id) == true);
        foreach (var player in squad)
        {
            var button = new Button
            {
                Content = $"{player.Number} {player.Name}",
                Style = (Style)FindResource(target?.PlayerIds.Contains(player.Id) == true ? "ChipOn" : "Chip")
            };
            button.Click += (_, _) => Change(id => _session.TogglePlayer(id, player.Id));
            PlayerPanel.Children.Add(button);
        }
    }

    private Guid? TargetId =>
        (EventList.SelectedItem as EventItem)?.Id ?? _session.LastCreatedId;

    /// <summary>Event terpilih, atau yang terakhir dibuat bila tidak ada pilihan.</summary>
    private MatchEvent? Target => _session.Events.FirstOrDefault(e => e.Id == TargetId);

    private void Change(Action<Guid> action)
    {
        if (Target is not { } target) return;
        action(target.Id);
        Persist();
    }

    private void SelectEvent(Guid id)
    {
        EventList.SelectedItem = EventList.Items.OfType<EventItem>().FirstOrDefault(i => i.Id == id);
        EventList.ScrollIntoView(EventList.SelectedItem);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        ShowSelection();
        Timeline.Select((EventList.SelectedItem as EventItem)?.Id);
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e) => Refresh();

    private void OnSpeedChanged(object sender, SelectionChangedEventArgs e)
    {
        // Video bisa masih null saat InitializeComponent.
        if (Video is not null && SpeedBox.SelectedItem is double) ApplySpeed(NowMs);
    }

    private void OnFavorite(object sender, RoutedEventArgs e) => Change(_session.ToggleFavorite);

    private void OnRating(object sender, RoutedEventArgs e)
    {
        var rating = Enum.Parse<Rating>((string)((Button)sender).Tag);
        Change(id => _session.ToggleRating(id, rating));
    }

    private void OnAdjust(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        Change(id => _session.AdjustTimes(id, long.Parse(parts[0]), long.Parse(parts[1])));
    }

    private void OnShiftAll(object sender, RoutedEventArgs e)
    {
        if (_video is null) return;
        if (_session.ShiftAll(long.Parse((string)((Button)sender).Tag))) Persist();
        else StatusText.Text = "Tidak bisa digeser: ada event di batas video.";
    }

    private void OnChangeCode(object sender, RoutedEventArgs e)
    {
        if (CodeBox.SelectedItem is string code) Change(id => _session.ChangeCode(id, code));
    }

    private void OnSwapTeam(object sender, RoutedEventArgs e) =>
        Change(id => _session.SetTeam(id, Target?.Team == "Kita" ? "Lawan" : "Kita"));

    private async void OnCheckUpdate(object sender, RoutedEventArgs e) =>
        await Updates.CheckAndInstallAsync(this, text => StatusText.Text = text);

    private void OnClearGoal(object sender, RoutedEventArgs e) => Change(id => _session.SetGoalPoint(id, null));

    private void OnClearPoints(object sender, RoutedEventArgs e) => Change(_session.ClearPoints);

    private void ApplyTemplate(IReadOnlyList<CodeButton> codes)
    {
        _library.SaveTemplate(_match.Id, codes);
        _session.StopAll(NowMs);
        _codes = codes;
        _refreshing = true;
        BuildCodePanel();
        _refreshing = false;
        Persist();
    }

    private void OnEditTemplate(object sender, RoutedEventArgs e)
    {
        var editor = new TemplateWindow(_codes) { Owner = this };
        if (editor.ShowDialog() == true) ApplyTemplate(editor.Result!);
    }

    private void OnImportTemplate(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Template|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ApplyTemplate(CodeTemplate.Parse(File.ReadAllText(dialog.FileName)));
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Template ditolak: {ex.Message}");
        }
    }

    private void OnLineup(object sender, RoutedEventArgs e)
    {
        new LineupWindow(_library, _match) { Owner = this }.ShowDialog();
        _refreshing = true;
        LoadSquad();
        _refreshing = false;
        Refresh();
    }

    private void OnExportTemplate(object sender, RoutedEventArgs e) =>
        Export("Template|*.json", path => File.WriteAllText(path, CodeTemplate.Serialize(_codes)));

    private void OnAddVideo(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video|*.mp4;*.mov;*.mkv;*.avi", Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        Guid? added = null;
        foreach (var file in dialog.FileNames.Order())
        {
            try
            {
                var video = new Video
                {
                    MatchId = _match.Id,
                    Path = file,
                    Order = _library.Videos(_match.Id).Select(v => v.Order).DefaultIfEmpty(0).Max() + 1,
                    Fingerprint = Fingerprint.Of(file)
                };
                _library.SaveVideo(video);
                added ??= video.Id;
                ImportLegacy(video);
            }
            catch (Exception ex)
            {
                Ui.Error(this, $"{Path.GetFileName(file)}: {ex.Message}");
            }
        }
        if (added is not null) LoadVideos(added);
    }

    private void ImportLegacy(Video video)
    {
        var path = video.Path + ".rekno.json";
        if (!File.Exists(path) || !Ui.Confirm(this, $"Ada tag versi lama untuk {Path.GetFileName(video.Path)}. Impor?"))
            return;
        var (events, periods) = LegacyImport.Read(path, video.Id);
        foreach (var period in periods) _library.SetPeriod(_match.Id, period);
        _library.SaveEvents(_match.Id, [.. _session.Events, .. events]);
        _session = new TaggingSession(_library.LoadEvents(_match.Id));
    }

    private void OnVideoSelected(object sender, SelectionChangedEventArgs e)
    {
        var next = (VideoBox.SelectedItem as VideoItem)?.Video;
        if (next is null || next.Id == _video?.Id) return;
        Open(next);
        Refresh();
    }

    private void Open(Video video)
    {
        // Rekaman suara harus selesai selagi video lama masih aktif.
        StopRecording();
        StopVoice();
        if (_video is not null)
        {
            _session.StopAll(NowMs);
            SaveEvents();
        }
        _video = video;
        _session.VideoId = video.Id;
        _session.DurationMs = video.DurationMs > 0 ? video.DurationMs : long.MaxValue;
        _playing = false;
        LoadEdit(video.Id);
        Video.Close();
        Video.Source = null;
        _filmstrip?.Cancel();
        Timeline.Thumbnails = [];
        _onProxy = false;
        if (!File.Exists(video.Path))
        {
            ShowProxyState();
            if (Ui.Confirm(this, $"Video tidak ditemukan:\n{video.Path}\n\nCari filenya sekarang?")) Relink();
            return;
        }
        Video.Source = new Uri(PlaybackPath(video));
        ShowProxyState();
        Video.Play();
        Video.Pause();
        LoadFilmstrip(video);
    }

    private void OnRelink(object sender, RoutedEventArgs e) => Relink();

    private void Relink()
    {
        if (_video is null) return;
        var dialog = new OpenFileDialog { Filter = "Video|*.mp4;*.mov;*.mkv;*.avi" };
        if (dialog.ShowDialog(this) != true) return;
        string fingerprint;
        try
        {
            fingerprint = Fingerprint.Of(dialog.FileName);
        }
        catch (Exception ex)
        {
            Ui.Error(this, ex.Message);
            return;
        }
        if (_video.Fingerprint != fingerprint &&
            !Ui.Confirm(this, "Isi file ini berbeda dari video asal. Tetap pakai?")) return;
        var updated = _video with { Path = dialog.FileName, Fingerprint = fingerprint };
        _library.SaveVideo(updated);
        _video = null;
        LoadVideos(updated.Id);
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        if (_video is null) return;
        if (!_onProxy && Video.NaturalDuration.HasTimeSpan)
        {
            var duration = (long)Video.NaturalDuration.TimeSpan.TotalMilliseconds;
            _session.DurationMs = duration;
            if (_video.DurationMs != duration)
            {
                _video = _video with { DurationMs = duration };
                _library.SaveVideo(_video);
                _videos = _library.Videos(_match.Id);
                LoadFilmstrip(_video);
                Refresh();
            }
        }
        if (SpeedBox.SelectedItem is double speed) Video.SpeedRatio = speed;
        if (_pendingSeekMs is { } ms)
        {
            Video.Position = TimeSpan.FromMilliseconds(ms);
            _pendingSeekMs = null;
        }
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (!App.Smoke) Ui.Error(this, $"Video tidak bisa diputar: {e.ErrorException.Message}");
    }

    private void OnPlayPause(object sender, RoutedEventArgs e) => TogglePlay();

    private void TogglePlay()
    {
        _frozen = null;
        // Menjeda saat merekam berarti rekaman selesai.
        if (IsRecording)
        {
            StopRecording();
            return;
        }
        if (_playing) Video.Pause(); else Video.Play();
        _playing = !_playing;
        if (_playing) ResumeVoice(); else PauseVoice();
    }

    private void Seek(long deltaMs) => SeekTo(NowMs + deltaMs);

    private void SeekTo(long ms)
    {
        StopRecording();
        StopVoice();
        // Mencari posisi lain mengakhiri frame beku yang sedang ditahan.
        if (_frozen is not null)
        {
            _frozen = null;
            if (_playing) Video.Play();
        }
        Video.Position = TimeSpan.FromMilliseconds(Math.Max(0, ms));
    }

    private void StepSpeed(int step)
    {
        SpeedBox.SelectedIndex = Math.Clamp(SpeedBox.SelectedIndex + step, 0, SpeedBox.Items.Count - 1);
    }

    private CancellationTokenSource? _filmstrip;

    internal Task FilmstripTask { get; private set; } = Task.CompletedTask;

    private void LoadFilmstrip(Video video)
    {
        _filmstrip?.Cancel();
        var source = _filmstrip = new CancellationTokenSource();
        FilmstripTask = Filmstrip.LoadAsync(video.Path, video.DurationMs,
            images => { if (!source.IsCancellationRequested) Timeline.Thumbnails = images; }, source.Token);
    }

    // Slider 0-1 dipetakan ke 1x-40x secara logaritmik agar halus di zoom kecil.
    private const double MaxZoom = 40;
    private double Zoom => Math.Pow(MaxZoom, ZoomSlider.Value);

    private void OnZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Timeline is not null && TimelineScroll is not null) ResizeTimeline();
    }

    private void ResizeTimeline()
    {
        Timeline.Width = Math.Max(300, TimelineScroll.ActualWidth - 20) * Zoom;
        Timeline.SetViewport(TimelineScroll.HorizontalOffset, TimelineScroll.ActualWidth);
    }

    /// <summary>Zoom dengan waktu di bawah kursor tetap di tempatnya.</summary>
    private void ZoomAt(double factor, double cursorX)
    {
        var screenX = cursorX - TimelineScroll.HorizontalOffset;
        var lane = Math.Max(1, Timeline.ActualWidth - TimelineView.LabelWidth - 12);
        var ratio = Math.Max(0, cursorX - TimelineView.LabelWidth) / lane;
        ZoomSlider.Value = Math.Clamp(Math.Log(Zoom * factor) / Math.Log(MaxZoom), 0, 1);
        TimelineScroll.UpdateLayout();
        var newLane = Math.Max(1, Timeline.ActualWidth - TimelineView.LabelWidth - 12);
        TimelineScroll.ScrollToHorizontalOffset(TimelineView.LabelWidth + ratio * newLane - screenX);
    }

    private void FollowPlayhead()
    {
        var x = Timeline.XOf(Timeline.PositionMs) - TimelineScroll.HorizontalOffset;
        if (x > TimelineScroll.ViewportWidth - 40 || x < TimelineView.LabelWidth)
            TimelineScroll.ScrollToHorizontalOffset(Timeline.XOf(Timeline.PositionMs) - TimelineView.LabelWidth - 40);
    }

    private void OnTimelineScroll(object sender, ScrollChangedEventArgs e) =>
        Timeline.SetViewport(e.HorizontalOffset, TimelineScroll.ActualWidth);

    private void OnTimelineWheel(object sender, MouseWheelEventArgs e)
    {
        // Ctrl+scroll diurus timeline (zoom); Shift, atau tanpa gulir vertikal, menggeser ke samping.
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0 && TimelineScroll.ScrollableHeight > 0) return;
        TimelineScroll.ScrollToHorizontalOffset(TimelineScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void OnResizeBottom(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e) =>
        BottomTabs.Height = Math.Clamp(BottomTabs.Height - e.VerticalChange, 160, Math.Max(160, ActualHeight - 340));

    private void OnKickoff(object sender, RoutedEventArgs e)
    {
        if (_video is null) return;
        var number = int.Parse((string)((Button)sender).Tag);
        try
        {
            _library.SetPeriod(_match.Id, new Period(number, NowMs, (number - 1) * 45 * 60_000L, _video.Id));
            _periods = _library.Periods(_match.Id);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Gagal menyimpan: {ex.Message}");
        }
        Refresh();
    }

    private void OnLabel(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        Change(id => _session.SetLabel(id, new EventLabel(parts[0], parts[1])));
    }

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteTarget();

    private void DeleteTarget() => Change(_session.Delete);

    private void OnEventDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var id = (EventList.SelectedItem as EventItem)?.Id;
        if (_session.Events.FirstOrDefault(x => x.Id == id) is not { } target) return;
        if (target.VideoId == _video?.Id)
        {
            SeekTo(target.StartMs);
            return;
        }
        _pendingSeekMs = target.StartMs;
        VideoBox.SelectedItem = VideoBox.Items.OfType<VideoItem>().FirstOrDefault(v => v.Video.Id == target.VideoId);
    }

    private void OnExportCsv(object sender, RoutedEventArgs e) =>
        Export("CSV|*.csv", path => File.WriteAllText(path,
            CsvExport.Build(_session.Events, _periods, _videos, _players), new UTF8Encoding(true)));

    private void PauseVideo()
    {
        if (_playing) TogglePlay();
    }

    private void OnStats(object sender, RoutedEventArgs e)
    {
        PauseVideo();
        new StatsWindow(_library, _match, _shown) { Owner = this }.ShowDialog();
    }

    private void OnPlaylists(object sender, RoutedEventArgs e)
    {
        PauseVideo();
        new PlaylistWindow(_library, _match, _shown, Target) { Owner = this }.ShowDialog();
    }

    private void Export(string filter, Action<string> write)
    {
        var dialog = new SaveFileDialog { Filter = filter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            write(dialog.FileName);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Ekspor gagal: {ex.Message}");
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Berlaku juga saat sedang mengetik.
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (!e.IsRepeat) SaveProject();
            return;
        }
        if (Keyboard.FocusedElement is TextBox box)
        {
            // Saat mengetik, hotkey nonaktif.
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            var note = box == NoteBox ? NoteBox.Text : null;
            Focus();
            if (e.Key == Key.Enter && note is not null) Change(id => _session.SetNote(id, note));
            else Refresh();
            e.Handled = true;
            return;
        }
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        e.Handled = true;
        if (e.Key == Key.Escape && Aim.Visibility == Visibility.Visible)
        {
            CancelAim();
            return;
        }

        if (ctrl && e.Key == Key.C) CopySelected();
        else if (ctrl && e.Key == Key.V) { if (!e.IsRepeat) Paste(NowMs); }
        else if (ctrl && e.Key == Key.B) { if (!e.IsRepeat) SplitHere(); }
        else if (ctrl && e.Key == Key.F) { if (!e.IsRepeat) FreezeAt(NowMs, _freezeSeconds * 1000L); }
        else if (ctrl && e.Key == Key.Z) UndoRedo(false);
        else if (ctrl && e.Key == Key.Y) UndoRedo(true);
        else if (Keyboard.Modifiers != ModifierKeys.None) e.Handled = false;
        else if (e.Key == Key.F2) { if (!e.IsRepeat && DrawButton.IsEnabled) _ = DrawAsync(); }
        else if (e.Key == Key.Space) TogglePlay();
        else if (e.Key == Key.Left) Seek(-5000);
        else if (e.Key == Key.Right) Seek(5000);
        else if (e.Key == Key.Down) Seek(-1000);
        else if (e.Key == Key.Up) Seek(1000);
        // MediaElement tidak punya frame step; 40 ms = perkiraan 1 frame pada 25 fps.
        else if (e.Key == Key.OemComma) Seek(-40);
        else if (e.Key == Key.OemPeriod) Seek(40);
        else if (e.Key == Key.OemOpenBrackets) StepSpeed(-1);
        else if (e.Key == Key.OemCloseBrackets) StepSpeed(1);
        else if (e.Key == Key.Enter) { _session.StopAll(NowMs); Persist(); }
        else if (e.Key == Key.Escape) { _session.CancelLastRecording(); Refresh(); }
        else if (e.Key == Key.Back) DeleteLast();
        else if (e.Key == Key.Delete)
        {
            // Hanya yang dipilih, bukan "yang terakhir dibuat".
            DeleteSelection();
        }
        else if (!e.IsRepeat && FindCode(e.Key) is { } code) Press(code);
        else e.Handled = false;
    }

    private void DeleteLast()
    {
        EventList.SelectedItem = null;
        DeleteTarget();
    }

    private CodeButton? FindCode(Key key)
    {
        var character = key switch
        {
            >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
            >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
            _ => '\0'
        };
        return _codes.FirstOrDefault(c => c.Visible && c.Hotkey == character);
    }

    internal List<MatchEvent> Shown => _shown;

    internal void ShowFirstEventDetail()
    {
        if (EventList.Items.Count > 0) EventList.SelectedIndex = EventList.Items.Count - 1;
        SideTabs.SelectedIndex = 1;
    }

    /// <summary>Menjalankan alur utama untuk uji otomatis.</summary>
    internal void RunSmoke()
    {
        foreach (var name in new[] { "Penguasaan Kita", "Penguasaan Lawan" })
            Press(_codes.Single(c => c.Name == name));
        _session.StopAll(600_000);
        if (_session.Recording.Count != 0) throw new InvalidOperationException("Rekaman belum berhenti.");
        foreach (var (name, at) in new[] { ("Build-up", 300_000L), ("Gol", 900_000L), ("Duel", 1_500_000L) })
            _session.Press(_codes.Single(c => c.Name == name), at, "Kita");
        Persist();
        var last = _session.LastCreatedId!.Value;
        SelectEvent(last);
        Change(id => _session.TogglePlayer(id, _players[0].Id));
        Change(id => _session.AddPoint(id, new PitchPoint(0.4, 0.3)));
        Change(id => _session.AddPoint(id, new PitchPoint(0.8, 0.55)));
        Change(id => _session.SetLabel(id, new EventLabel("Hasil", "Berhasil")));
        Change(_session.ToggleFavorite);
        if (PlayerPanel.Children.Count == 0) throw new InvalidOperationException("Strip pemain kosong.");

        // Seret kode ke timeline, lalu hapus lagi.
        var count = _session.Events.Count;
        DropCode("Tembakan", 1_200_000);
        if (_session.Events.Count != count + 1 && _video is not null)
            throw new InvalidOperationException("Klip yang diseret tidak masuk timeline.");
        if (_video is not null) DeleteClips([_session.LastCreatedId!.Value]);
        if (_session.Events.Count != count) throw new InvalidOperationException("Klip tidak terhapus.");
    }
}
