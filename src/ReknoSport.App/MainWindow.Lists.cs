using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Interop;
using ReknoSport.Reports;

namespace ReknoSport.App;

/// <summary>Daftar impor/ekspor event, tab Catatan, tab Klip pemain, dan baris pemain di timeline.</summary>
public partial class MainWindow
{
    // ---- Impor dan ekspor daftar event ----

    private ImportContext Context => new(
        _periods.Where(p => p.VideoId == _video?.Id).ToList(), OurName.Text, OpponentName.Text);

    private void OnImportList(object sender, RoutedEventArgs e) => ListMenu(false).IsOpen = true;
    private void OnExportList(object sender, RoutedEventArgs e) => ListMenu(true).IsOpen = true;

    internal ContextMenu ListMenu(bool export)
    {
        var menu = new ContextMenu();
        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        var verb = export ? "Ekspor" : "Impor";
        foreach (var group in new[] { EventFormats.Xml, EventFormats.OtherXml, EventFormats.Json })
        {
            foreach (var format in group)
                Add($"{verb} {format.Name}", () =>
                {
                    if (export) ExportFormat(format);
                    else ImportFormat(format);
                });
            menu.Items.Add(new Separator());
        }
        var self = new RoutedEventArgs();
        Add($"{verb} Excel", () => { if (export) OnExportExcel(this, self); else OnImportExcel(this, self); });
        Add($"{verb} JSON Rekno Sport", () => { if (export) OnExportJson(this, self); else OnImportJson(this, self); });
        if (export) Add("Ekspor CSV", () => OnExportCsv(this, self));
        return menu;
    }

    private void ImportFormat(EventFormat format)
    {
        var filter = format.IsJson ? $"{format.Name}|*.json" : $"{format.Name}|*.xml";
        Import(filter, path => EventFormats.Read(File.ReadAllText(path), Context)
            .Select(x => x with { VideoId = _video!.Id }).ToList());
    }

    private void ExportFormat(EventFormat format)
    {
        // Format tukar data merujuk ke satu video.
        Export(format.IsJson ? $"{format.Name}|*.json" : $"{format.Name}|*.xml", path => File.WriteAllText(path,
            EventFormats.Write(format, _session.Events.Where(x => x.VideoId == _video?.Id).ToList(), _codes, Context),
            new UTF8Encoding(false)));
    }

    /// <summary>Untuk uji otomatis: menu format, catatan momen, tautan pemain, dan tab Catatan.</summary>
    internal void RunListSmoke()
    {
        if (ListMenu(false).Items.Count < 16 || ListMenu(true).Items.Count < 16)
            throw new InvalidOperationException("Daftar format tidak lengkap.");
        SaveEdit(_edit.SetNote(new MomentNote(Guid.NewGuid(), 30_000, "Potong di momen ini untuk editor")), "Catatan.");
        _session.TogglePlayer(_session.Events[0].Id, _players[0].Id);
        _session.SetNote(_session.Events[0].Id, "Pergerakan tanpa bola bagus");
        Persist();
        if (NoteList.Items.Count < 2) throw new InvalidOperationException("Tab Catatan kosong.");
        if (!SquadList.Items.OfType<SquadItem>().Any(i => i.Player.Id == _players[0].Id) || TimelinePlayers.Children.Count < 3)
            throw new InvalidOperationException("Daftar pemain kosong.");
        _armed.Add(_players[1].Id);
        _armed.Add(_players[6].Id);
        BuildArmedPlayers();
        var before = _session.Events.Count;
        Press(_codes.First(c => c.Mode == CodeMode.Instant));
        var created = _session.Events.First(e => e.Id == _session.LastCreatedId);
        if (_session.Events.Count != before + 1 || created.PlayerIds.Count != 2 || _armed.Count != 0)
            throw new InvalidOperationException("Pemain yang dipilih tidak tertaut ke tag.");
        _armed.Add(_players[9].Id);
        BuildArmedPlayers();
        BottomTabs.SelectedItem = NotesTab;
    }

    // ---- Catatan ----

    private sealed record NoteItem(Guid? MomentId, Guid? EventId, long Ms, string Text)
    {
        public override string ToString() => Text;
    }

    private void BuildNotes()
    {
        var selected = NoteList.SelectedItem as NoteItem;
        var notes = _edit.Notes
            .Select(n => new NoteItem(n.Id, null, n.AtMs,
                $"{Format(n.AtMs)}   Momen{(_edit.RemovedAt(n.AtMs) is null ? "" : " (videonya dihapus)")}:   {OneLine(n.Text)}"))
            .Concat(_session.Events.Where(e => e.VideoId == _video?.Id && e.Note.Length > 0)
                .Select(e => new NoteItem(null, e.Id, e.StartMs, $"{Format(e.StartMs)}   {e.Code}:   {OneLine(e.Note)}")))
            .OrderBy(n => n.Ms).ToList();
        NoteList.ItemsSource = notes;
        NoteList.SelectedItem = notes.FirstOrDefault(n =>
            n.MomentId == selected?.MomentId && n.EventId == selected?.EventId);
        NotesTab.Header = notes.Count > 0 ? $"Catatan ({notes.Count})" : "Catatan";
    }

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    private void OnAddNote(object sender, RoutedEventArgs e) => EditMomentNote(NowMs, null);

    private void OnEditNote(object sender, RoutedEventArgs e)
    {
        if (NoteList.SelectedItem is not NoteItem note) return;
        if (note.EventId is { } id) EditNote(id);
        else EditMomentNote(note.Ms, note.MomentId);
    }

    private void OnRemoveNote(object sender, RoutedEventArgs e)
    {
        if (NoteList.SelectedItem is not NoteItem note) return;
        if (note.MomentId is { } moment) RemoveMomentNote(moment);
        else if (note.EventId is { } id)
        {
            _session.SetNote(id, "");
            Persist();
        }
    }

    private void OnNoteDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (NoteList.SelectedItem is not NoteItem note) return;
        SeekTo(note.Ms);
        Timeline.PositionMs = note.Ms;
        if (note.EventId is { } id) SelectEvent(id);
    }

    // ---- Pemain ----

    private sealed record SquadItem(Player Player, string Text)
    {
        public override string ToString() => Text;
    }

    private sealed record ClipItem(MatchEvent Event, string Text)
    {
        public override string ToString() => Text;
    }

    private string TeamName(Player player) =>
        player.TeamId == _match.OpponentTeamId ? OpponentName.Text : OurName.Text;

    private void BuildSquadList()
    {
        var selected = (SquadList.SelectedItem as SquadItem)?.Player.Id;
        var counts = _session.Events.SelectMany(e => e.PlayerIds).GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());
        var items = _players
            .OrderBy(p => p.TeamId == _match.OpponentTeamId).ThenBy(p => p.Number)
            .Select(p => new SquadItem(p, $"#{p.Number} {p.Name}  ({TeamName(p)}): {counts.GetValueOrDefault(p.Id)} klip"))
            .ToList();
        SquadList.ItemsSource = items;
        SquadList.SelectedItem = items.FirstOrDefault(i => i.Player.Id == selected)
            ?? items.FirstOrDefault(i => counts.ContainsKey(i.Player.Id)) ?? items.FirstOrDefault();
        ShowPlayerClips();
    }

    private void OnSquadSelected(object sender, SelectionChangedEventArgs e) => ShowPlayerClips();

    private void ShowPlayerClips()
    {
        var player = (SquadList.SelectedItem as SquadItem)?.Player;
        var order = _videos.Select((v, i) => (v.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var clips = player is null ? [] : _session.Events.Where(e => e.PlayerIds.Contains(player.Id))
            .OrderBy(e => order.GetValueOrDefault(e.VideoId)).ThenBy(e => e.StartMs)
            .Select(e => new ClipItem(e,
                $"{(MatchClock.Minute(_periods, e) is { } m ? $"{m}'   " : "")}{Format(e.StartMs)}   {e.Code}   " +
                string.Join(", ", e.Labels.Select(l => l.Text))))
            .ToList();
        PlayerClips.ItemsSource = clips;
        PlayPlayerButton.IsEnabled = ExportPlayerButton.IsEnabled = PlayerPdfButton.IsEnabled = clips.Count > 0;
        PlayerHint.Text = _players.Count == 0 ? "Belum ada pemain. Tambahkan lewat tombol Lineup."
            : clips.Count == 0 ? "Belum ada klip. Pilih klip di timeline lalu klik nama pemain di bawahnya." : "";
    }

    private List<ExportClip> PlayerExportClips()
    {
        var paths = _videos.ToDictionary(v => v.Id, v => v.Path);
        return PlayerClips.Items.OfType<ClipItem>().Where(c => paths.ContainsKey(c.Event.VideoId))
            .Select(c => new ExportClip(PlaylistItem.From(c.Event, _players, _periods), paths[c.Event.VideoId]))
            .ToList();
    }

    private void OnPlayPlayer(object sender, RoutedEventArgs e)
    {
        if (PlayerExportClips() is not { Count: > 0 } clips) return;
        PauseVideo();
        new PlayerWindow(clips) { Owner = this }.ShowDialog();
    }

    private void OnExportPlayer(object sender, RoutedEventArgs e)
    {
        if (SquadList.SelectedItem is not SquadItem item || PlayerExportClips() is not { Count: > 0 } clips) return;
        PauseVideo();
        var name = string.Concat($"{item.Player.Number} {item.Player.Name}".Split(Path.GetInvalidFileNameChars()));
        new ExportWindow(clips, name) { Owner = this }.ShowDialog();
    }

    private void OnPlayerPdf(object sender, RoutedEventArgs e)
    {
        if (SquadList.SelectedItem is not SquadItem item) return;
        var name = string.Concat($"Laporan {item.Player.Number} {item.Player.Name}".Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = name };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            SavePlayerPdf(item.Player, dialog.FileName);
            StatusText.Text = $"Laporan disimpan: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Gagal menyimpan: {ex.Message}");
        }
    }

    internal void SavePlayerPdf(Player player, string path)
    {
        var teams = _library.Teams().ToDictionary(t => t.Id);
        var score = _match.ScoreOur is null || _match.ScoreOpponent is null
            ? "vs" : $"{_match.ScoreOur}-{_match.ScoreOpponent}";
        var own = _session.Events.Where(e => e.PlayerIds.Contains(player.Id)).ToList();
        var image = "";
        if (own.Any(e => e.Location is not null))
        {
            var map = new PitchMap();
            map.Show(own, _codes, PitchMapMode.Titik);
            var size = new Size(840, 544);
            map.Measure(size);
            map.Arrange(new Rect(size));
            map.UpdateLayout();
            image = Path.Combine(Path.GetTempPath(), $"rekno-{Guid.NewGuid():N}.png");
            Snapshot.Save(map, null, image);
        }
        try
        {
            PdfReport.SavePlayer(new ReportData
            {
                Title = $"{OurName.Text} {score} {OpponentName.Text}",
                Subtitle = $"{_match.Date:dd-MM-yyyy}  {_match.Competition}".Trim(),
                OurLogo = teams[_match.OurTeamId].LogoPath,
                Events = _session.Events, Players = _players, Periods = _periods, Codes = _codes,
                PitchImage = image
            }, player, TeamName(player), path);
        }
        finally
        {
            if (image.Length > 0) File.Delete(image);
        }
    }

    private void OnPlayerClipDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PlayerClips.SelectedItem is not ClipItem clip) return;
        // Filter daftar event bisa menyembunyikan klipnya; pindah langsung ke waktunya.
        if (clip.Event.VideoId == _video?.Id)
        {
            SeekTo(clip.Event.StartMs);
            Timeline.PositionMs = clip.Event.StartMs;
        }
        SelectEvent(clip.Event.Id);
    }

    // Bilah pemain tanpa scrollbar agar hemat tempat; roda mouse menggesernya.
    private void OnPlayersWheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    // Pemain yang dipilih sebelum menekan kode.
    private readonly HashSet<Guid> _armed = [];

    private void BuildArmedPlayers()
    {
        var teamId = Team == "Lawan" ? _match.OpponentTeamId : _match.OurTeamId;
        var squad = _players.Where(p => p.TeamId == teamId).ToList();
        _armed.IntersectWith(squad.Select(p => p.Id));
        ArmedPanel.Children.Clear();
        ArmedTitle.Text = squad.Count == 0 ? "Belum ada pemain di tim ini (tombol Lineup)."
            : _armed.Count == 0 ? "Pemain untuk tag berikutnya"
            : "Tag berikutnya: " + string.Join(", ", squad.Where(p => _armed.Contains(p.Id)).Select(p => p.Name));
        // Starter dulu, lalu cadangan, supaya yang sering dipakai di atas.
        var starters = _lineup.Where(l => l.IsStarter).Select(l => l.PlayerId).ToHashSet();
        foreach (var player in squad.OrderBy(p => !starters.Contains(p.Id)).ThenBy(p => p.Number))
        {
            var button = new Button
            {
                Content = player.Number, MinWidth = 38, ToolTip = player.Name, Focusable = false,
                Style = (Style)FindResource(_armed.Contains(player.Id) ? "ChipOn" : "Chip")
            };
            button.Click += (_, _) =>
            {
                if (!_armed.Remove(player.Id)) _armed.Add(player.Id);
                BuildArmedPlayers();
            };
            ArmedPanel.Children.Add(button);
        }
    }

    private void BuildTimelinePlayers(MatchEvent? target)
    {
        TimelinePlayers.Children.Clear();
        if (_players.Count == 0)
        {
            TimelinePlayers.Children.Add(new TextBlock
            {
                Text = "Belum ada pemain. Tambahkan lewat tombol Lineup.",
                Style = (Style)FindResource("MutedText"), VerticalAlignment = VerticalAlignment.Center
            });
            return;
        }
        foreach (var squad in _players.GroupBy(p => p.TeamId).OrderBy(g => g.Key == _match.OpponentTeamId))
        {
            TimelinePlayers.Children.Add(new TextBlock
            {
                Text = TeamName(squad.First()), Style = (Style)FindResource("MutedText"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 6)
            });
            foreach (var player in squad.OrderBy(p => p.Number))
            {
                var button = new Button
                {
                    Content = $"{player.Number} {player.Name}",
                    Style = (Style)FindResource(target?.PlayerIds.Contains(player.Id) == true ? "ChipOn" : "Chip")
                };
                button.Click += (_, _) =>
                {
                    if (Target is null) StatusText.Text = "Pilih dulu klipnya di timeline.";
                    else Change(id => _session.TogglePlayer(id, player.Id));
                };
                var origin = new Point();
                button.PreviewMouseLeftButtonDown += (_, e) => origin = e.GetPosition(button);
                button.PreviewMouseMove += (_, e) =>
                {
                    if (e.LeftButton != MouseButtonState.Pressed ||
                        (e.GetPosition(button) - origin).Length < 6) return;
                    button.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(button, new DataObject(TimelineView.PlayerFormat, player.Id), DragDropEffects.Link);
                };
                TimelinePlayers.Children.Add(button);
            }
        }
    }
}
