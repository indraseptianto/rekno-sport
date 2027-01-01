using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Interop;
using ReknoSport.Reports;

namespace ReknoSport.App;

/// <summary>Salin-tempel klip, catatan, potong dan bekukan video, serta impor/ekspor Excel dan JSON.</summary>
public partial class MainWindow
{
    private MatchEvent? _clipboard;
    private VideoEdit _edit = new();
    private Span? _piece;
    private long? _selectedFreeze;
    private int _freezeSeconds = 3;
    private int _exportHeight = 1080;
    private bool _exporting;
    private TextBlock? _editTime;

    // Pemutaran frame beku.
    private Freeze? _frozen;
    private long _frozenUntil;
    private long _lastTickMs;
    private long? _doneFreezeMs;

    private long DurationMs => _video is { DurationMs: > 0 } v ? v.DurationMs : _session.DurationMs;

    private void WireEditing()
    {
        Timeline.CopyRequested += Copy;
        Timeline.PasteRequested += Paste;
        Timeline.NoteRequested += EditNote;
        Timeline.SplitRequested += SplitAt;
        Timeline.FreezeRequested += FreezeAt;
        Timeline.RemovePieceRequested += RemovePiece;
        Timeline.RestorePieceRequested += RestorePiece;
        Timeline.SplitClipRequested += SplitClip;
        Timeline.MomentNoteRequested += EditMomentNote;
        Timeline.MomentNoteRemoved += RemoveMomentNote;
        Timeline.PlayerDropped += (clip, player) =>
        {
            if (_session.Events.FirstOrDefault(e => e.Id == clip) is not { } target) return;
            if (!target.PlayerIds.Contains(player)) _session.TogglePlayer(clip, player);
            Persist();
            SelectEvent(clip);
        };
        Timeline.VideoClicked += ms =>
        {
            ClearClipSelection();
            SelectPiece(ms);
            SideTabs.SelectedItem = EditTab;
        };
        Timeline.FreezeClicked += at =>
        {
            ClearClipSelection();
            SelectFreeze(at);
            SideTabs.SelectedItem = EditTab;
        };
        Timeline.ZoomClicked += at =>
        {
            SelectZoom(at);
            SideTabs.SelectedItem = EditTab;
        };
        Timeline.VoiceClicked += _ =>
        {
            BuildEditPanel();
            SideTabs.SelectedItem = EditTab;
        };
        System.Windows.Media.CompositionTarget.Rendering += OnRenderZoom;
        Closed += (_, _) =>
        {
            System.Windows.Media.CompositionTarget.Rendering -= OnRenderZoom;
            StopRecording();
            StopVoice();
        };
        BuildEditPanel();
    }

    // ---- Toolbar timeline ----

    /// <summary>Memilih bagian video membatalkan pilihan klip, agar Hapus tidak salah sasaran.</summary>
    private void ClearClipSelection()
    {
        EventList.SelectedItem = null;
        Timeline.Select(null);
    }

    private void OnToolUndo(object sender, RoutedEventArgs e) => UndoRedo(false);
    private void OnToolRedo(object sender, RoutedEventArgs e) => UndoRedo(true);
    private void OnToolSplit(object sender, RoutedEventArgs e) => SplitHere();
    private void OnToolTrimLeft(object sender, RoutedEventArgs e) => Trim(left: true);
    private void OnToolTrimRight(object sender, RoutedEventArgs e) => Trim(left: false);
    private void OnToolFreeze(object sender, RoutedEventArgs e) => FreezeAt(NowMs, _freezeSeconds * 1000L);
    private void OnToolEdit(object sender, RoutedEventArgs e) => SideTabs.SelectedItem = EditTab;

    private void OnToolDelete(object sender, RoutedEventArgs e)
    {
        if (!DeleteSelection()) StatusText.Text = "Pilih dulu klip, bagian di strip video, atau frame beku.";
    }

    /// <summary>Menghapus yang dipilih: klip, frame beku, atau bagian video.</summary>
    private bool DeleteSelection()
    {
        if (EventList.SelectedItem is EventItem item) DeleteClips([item.Id]);
        else if (_selectedFreeze is { } at)
        {
            _selectedFreeze = null;
            SaveEdit(_edit.RemoveFreeze(at), "Frame beku dihapus.");
        }
        else if (_piece is { } piece) RemovePiece(piece.StartMs);
        else return false;
        return true;
    }

    // Potong selalu memotong video; klip dipotong lewat klik kanan pada klipnya.
    private void SplitHere() => SplitAt(NowMs);

    private void SplitClip(Guid id, long ms)
    {
        if (!_session.Split(id, ms))
        {
            StatusText.Text = "Terlalu dekat ujung klip.";
            return;
        }
        Persist();
        StatusText.Text = "Klip dipotong jadi dua.";
    }

    private void Trim(bool left)
    {
        if (_video is null) return;
        var now = NowMs;
        var side = left ? "kiri" : "kanan";
        var split = _edit.Split(now, DurationMs);
        var at = left ? now - 1 : now;
        var piece = split.Pieces(DurationMs).LastOrDefault(p => at >= p.StartMs);
        // Garis harus berada tepat di batas potongan yang akan dihapus.
        if (piece is null || piece.Removed || (left ? piece.EndMs != now : piece.StartMs != now))
        {
            StatusText.Text = "Geser garis ke tengah video dulu.";
            return;
        }
        var next = split.Remove(new Span(piece.StartMs, piece.EndMs), DurationMs);
        if (ReferenceEquals(next, split))
        {
            StatusText.Text = "Tidak bisa: tidak ada video yang tersisa.";
            return;
        }
        (_piece, _selectedFreeze) = (null, null);
        SaveEdit(next, $"Video di {side} garis dihapus dari timeline. Ctrl+Z untuk mengembalikan.");
        SkipRemoved();
    }

    /// <summary>Garis tidak boleh tertinggal di bagian yang sudah dihapus.</summary>
    private void SkipRemoved()
    {
        if (_edit.RemovedAt(NowMs) is not { } gap) return;
        SeekTo(gap.EndMs < DurationMs - 100 ? gap.EndMs : Math.Max(0, gap.StartMs - 100));
        Timeline.PositionMs = gap.EndMs < DurationMs - 100 ? gap.EndMs : Math.Max(0, gap.StartMs - 100);
    }

    // ---- Catatan momen ----

    private void EditMomentNote(long ms, Guid? id)
    {
        if (_video is null) return;
        var old = _edit.Notes.FirstOrDefault(n => n.Id == id);
        PauseVideo();
        if (AskText("Catatan momen", $"Momen {Format(old?.AtMs ?? ms)}", old?.Text ?? "") is not { } text) return;
        SaveEdit(_edit.SetNote(new MomentNote(old?.Id ?? Guid.NewGuid(), old?.AtMs ?? ms, text)), "Catatan disimpan.");
        BuildNotes();
    }

    private void RemoveMomentNote(Guid id)
    {
        SaveEdit(_edit.RemoveNote(id), "Catatan dihapus. Ctrl+Z untuk mengembalikan.");
        BuildNotes();
    }

    // ---- Simpan proyek ----

    private void OnSave(object sender, RoutedEventArgs e) => SaveProject();

    /// <summary>Catatan yang sedang diketik ikut disimpan.</summary>
    private void CommitNote()
    {
        if (NoteBox.IsKeyboardFocused && EventList.SelectedItem is EventItem item)
        {
            _session.SetNote(item.Id, NoteBox.Text);
            SaveEvents();
        }
    }

    /// <summary>
    /// Data sudah tersimpan otomatis di database; Simpan juga menulis satu file proyek (tanpa video)
    /// yang bisa disalin atau dibuka lagi lewat Impor proyek.
    /// </summary>
    internal string SaveProject(string? folder = null)
    {
        CommitNote();
        Persist();
        folder ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rekno Sport", "Proyek");
        var name = string.Concat($"{OurName.Text} vs {OpponentName.Text} {_match.Date:yyyy-MM-dd}"
            .Split(Path.GetInvalidFileNameChars()));
        var path = Path.Combine(folder, $"{name} {_match.Id.ToString("N")[..4]}.zip");
        try
        {
            Directory.CreateDirectory(folder);
            ProjectPackage.Export(_library, _match.Id, path, includeVideo: false, null, CancellationToken.None);
            StatusText.Text = $"Tersimpan pukul {DateTime.Now:HH.mm}: {path}";
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, $"File proyek gagal ditulis: {ex.Message}\nData tetap tersimpan di aplikasi.");
        }
        return path;
    }

    // ---- Salin, tempel, catatan ----

    private void CopySelected()
    {
        if (EventList.SelectedItem is EventItem item) Copy(item.Id);
    }

    private void Copy(Guid id)
    {
        if (_session.Events.FirstOrDefault(e => e.Id == id) is not { } source) return;
        _clipboard = source;
        Timeline.CanPaste = true;
        StatusText.Text = $"{source.Code} disalin. Geser playhead lalu tekan Ctrl+V.";
    }

    private void Paste(long ms)
    {
        if (_video is null || _clipboard is not { } source) return;
        var id = _session.Paste(source, ms);
        Persist();
        SelectEvent(id);
        if (source.Drawings.Count > 0 && _session.Events.First(e => e.Id == id).Drawings.Count == 0)
            StatusText.Text = "Klip ditempel. Gambarnya tidak ikut karena menempel pada frame aslinya.";
    }

    private void EditNote(Guid id)
    {
        if (_session.Events.FirstOrDefault(e => e.Id == id) is not { } target) return;
        if (AskText("Catatan klip", $"{target.Code}  {Format(target.StartMs)}", target.Note) is not { } text) return;
        _session.SetNote(id, text);
        Persist();
    }

    /// <summary>Jendela kecil untuk menulis catatan; null bila dibatalkan.</summary>
    private string? AskText(string title, string heading, string current)
    {
        var box = new TextBox
        {
            Text = current, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top
        };
        var save = new Button { Content = "Simpan catatan", Style = (Style)FindResource("Primary") };
        var cancel = new Button { Content = "Batal", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = heading, Margin = new Thickness(0, 0, 0, 8)
        });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var dialog = new Window
        {
            Owner = this, Title = title, Width = 420, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Style = (Style)FindResource("AppWindow"), Content = panel
        };
        save.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        return dialog.ShowDialog() == true ? box.Text : null;
    }

    // ---- Potong dan bekukan ----

    private void LoadEdit(Guid videoId)
    {
        StopRecording();
        StopVoice();
        CancelAim();
        _selectedZoom = null;
        _edit = _library.LoadVideoEdit(videoId);
        (_piece, _selectedFreeze, _frozen, _doneFreezeMs, _lastTickMs) = (null, null, null, null, 0);
        Timeline.Edit = _edit;
        Timeline.SelectVideo(null, null);
        BuildEditPanel();
        BuildNotes();
    }

    private void SaveEdit(VideoEdit next, string message)
    {
        if (_video is null) return;
        CommitEdit(next);
        Timeline.SelectVideo(_piece, _selectedFreeze);
        BuildEditPanel();
        StatusText.Text = message;
    }

    /// <summary>Menyimpan editan dan mencatatnya di riwayat Urungkan, tanpa membangun ulang panel.</summary>
    private void CommitEdit(VideoEdit next, string? mergeKey = null)
    {
        if (_video is null) return;
        _session.RecordEdit(_video.Id, _edit, next, mergeKey);
        _edit = next;
        StoreEdit(_video.Id, next);
        Timeline.Edit = _edit;
    }

    private void StoreEdit(Guid videoId, VideoEdit edit)
    {
        try
        {
            _library.SaveVideoEdit(videoId, edit);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Gagal menyimpan: {ex.Message}");
        }
    }

    // ---- Urungkan dan ulangi ----

    private void UndoRedo(bool redo)
    {
        if (IsRecording)
        {
            StatusText.Text = "Hentikan rekaman suara dulu.";
            return;
        }
        if (!(redo ? _session.Redo() : _session.Undo())) return;
        if (_session.EditChange is not { } change)
        {
            Persist();
            return;
        }
        StoreEdit(change.VideoId, change.Edit);
        var done = redo ? "diulang" : "dibatalkan";
        if (change.VideoId != _video?.Id)
        {
            StatusText.Text = $"Editan di video lain {done}.";
            return;
        }
        StopVoice();
        CancelAim();
        (_edit, _piece, _selectedFreeze, _selectedZoom, _frozen, _doneFreezeMs) =
            (change.Edit, null, null, null, null, null);
        Timeline.Edit = _edit;
        Timeline.SelectVideo(null, null);
        BuildEditPanel();
        BuildNotes();
        StatusText.Text = $"Editan video {done}.";
    }

    private void SelectPiece(long ms)
    {
        var piece = _edit.Pieces(DurationMs).LastOrDefault(p => ms >= p.StartMs);
        (_piece, _selectedFreeze) = (piece is null || _video is null ? null : new Span(piece.StartMs, piece.EndMs), null);
        Timeline.SelectVideo(_piece, null);
        BuildEditPanel();
    }

    private void SelectFreeze(long at)
    {
        (_piece, _selectedFreeze) = (null, at);
        Timeline.SelectVideo(null, at);
        BuildEditPanel();
    }

    private void SplitAt(long ms)
    {
        if (_video is null) return;
        var next = _edit.Split(ms, DurationMs);
        if (ReferenceEquals(next, _edit))
        {
            StatusText.Text = "Sudah ada potongan di situ, atau terlalu dekat ujung video.";
            return;
        }
        var piece = next.Pieces(DurationMs).First(p => p.StartMs == ms);
        ClearClipSelection();
        (_piece, _selectedFreeze) = (new Span(piece.StartMs, piece.EndMs), null);
        SaveEdit(next, $"Video dipotong di {Format(ms)}. Klik potongan lalu tekan Delete untuk menghapus.");
        SideTabs.SelectedItem = EditTab;
    }

    private void FreezeAt(long ms, long durationMs)
    {
        if (_video is null) return;
        var next = _edit.SetFreeze(ms, durationMs);
        var freeze = next.FreezeNear(ms)!;
        (_piece, _selectedFreeze) = (null, freeze.AtMs);
        SaveEdit(next, $"Frame {Format(freeze.AtMs)} dibekukan {freeze.DurationMs / 1000} detik.");
        SideTabs.SelectedItem = EditTab;
    }

    private Span? PieceAt(long ms) =>
        _edit.Pieces(DurationMs).LastOrDefault(p => ms >= p.StartMs) is { } p ? new(p.StartMs, p.EndMs) : null;

    private void RemovePiece(long ms)
    {
        if (_video is null || PieceAt(ms) is not { } span) return;
        var next = _edit.Remove(span, DurationMs);
        if (ReferenceEquals(next, _edit))
        {
            StatusText.Text = "Tidak bisa: tidak ada video yang tersisa.";
            return;
        }
        (_piece, _selectedFreeze) = (null, null);
        SaveEdit(next, "Bagian dihapus dari timeline. Ctrl+Z untuk mengembalikan.");
        SkipRemoved();
    }

    private void RestorePiece(long ms)
    {
        if (_video is null || _edit.RemovedAt(ms) is not { } span) return;
        SaveEdit(_edit.Restore(span), "Bagian dikembalikan.");
    }

    /// <summary>
    /// Dipanggil tiap tick: melompati bagian yang dibuang, menahan frame beku, mengatur slow motion,
    /// dan memulai rekaman suara pada waktunya.
    /// </summary>
    private void PlayEdit()
    {
        if (_video is null) return;
        var now = NowMs;
        ApplySpeed(_frozen?.AtMs ?? now);
        if (_frozen is { } held)
        {
            if (Environment.TickCount64 < _frozenUntil) return;
            _frozen = null;
            _lastTickMs = held.AtMs;
            Video.Play();
            return;
        }
        if (!_playing)
        {
            (_lastTickMs, _doneFreezeMs) = (now, null);
            return;
        }
        if (_edit.RemovedAt(now) is { } removed)
        {
            if (removed.EndMs >= DurationMs - 100) TogglePlay();
            else Video.Position = TimeSpan.FromMilliseconds(removed.EndMs);
            _lastTickMs = removed.EndMs;
            return;
        }
        if (_doneFreezeMs is { } done && Math.Abs(now - done) > 1_000) _doneFreezeMs = null;
        // Lompatan jauh (mencari posisi) tidak memicu yang terlewati.
        var continuous = now - _lastTickMs < 1_500;
        var freeze = continuous
            ? Holds().FirstOrDefault(f => f.AtMs >= _lastTickMs && f.AtMs <= now && f.AtMs != _doneFreezeMs)
            : null;
        if (continuous && !IsRecording &&
            _edit.Voiceovers.FirstOrDefault(v => v.AtMs >= _lastTickMs && v.AtMs <= now && v.Id != _playingVoice) is { } voice)
            PlayVoice(voice);
        _lastTickMs = now;
        if (freeze is null) return;
        Video.Pause();
        Video.Position = TimeSpan.FromMilliseconds(freeze.AtMs);
        (_frozen, _doneFreezeMs) = (freeze, freeze.AtMs);
        _frozenUntil = Environment.TickCount64 + freeze.DurationMs;
    }

    private void BuildEditPanel()
    {
        EditPanel.Children.Clear();
        TextBlock Muted(string text, double top = 0) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Style = (Style)FindResource("MutedText"),
            Margin = new Thickness(0, top, 0, 6)
        };
        Button Action(string text, System.Action action, string style = "Chip")
        {
            var button = new Button { Content = text };
            button.Style = (Style)FindResource(style == "Button" ? typeof(Button) : style);
            button.Focusable = false;
            button.Click += (_, _) => action();
            return button;
        }
        void Heading(string text) => EditPanel.Children.Add(new TextBlock
        {
            Text = text, Style = (Style)FindResource("Heading"), FontSize = 16, Margin = new Thickness(0, 14, 0, 6)
        });
        WrapPanel Row(params UIElement[] items)
        {
            var row = new WrapPanel();
            foreach (var item in items) row.Children.Add(item);
            EditPanel.Children.Add(row);
            return row;
        }

        _editTime = Muted($"Posisi {Format(NowMs)}");
        EditPanel.Children.Add(_editTime);
        Row(Action("Potong di sini", () => SplitAt(NowMs)),
            Action("Bekukan di sini", () => FreezeAt(NowMs, _freezeSeconds * 1000L)));
        EditPanel.Children.Add(Muted("Ctrl+B memotong, Ctrl+F membekukan. Klik strip video untuk memilih bagian."));

        // Lama frame beku: mengubah yang dipilih, atau bawaan untuk yang berikutnya.
        var selected = _edit.Freezes.FirstOrDefault(f => f.AtMs == _selectedFreeze);
        Heading(selected is null ? "Lama frame beku" : $"Frame beku di {Format(selected.AtMs)}");
        var seconds = selected is null ? _freezeSeconds : (int)(selected.DurationMs / 1000);
        var label = Muted($"Ditahan {seconds} detik");
        var slider = new Slider
        {
            Minimum = VideoEdit.MinimumFreezeMs / 1000, Maximum = VideoEdit.MaximumFreezeMs / 1000,
            Value = seconds, TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true,
            Focusable = false, Margin = new Thickness(0, 0, 0, 8)
        };
        slider.ValueChanged += (_, e) =>
        {
            _freezeSeconds = (int)e.NewValue;
            label.Text = $"Ditahan {_freezeSeconds} detik";
            if (selected is null || _video is null) return;
            // Panel tidak dibangun ulang agar slider bisa terus diseret.
            CommitEdit(_edit.SetFreeze(selected.AtMs, _freezeSeconds * 1000L), $"freeze:{selected.AtMs}");
        };
        EditPanel.Children.Add(label);
        EditPanel.Children.Add(slider);
        Row(new[] { 2, 3, 5, 10, 15, 30 }.Select(s => (UIElement)Action($"{s} dtk", () => slider.Value = s)).ToArray());
        if (selected is not null)
            Row(Action("Hapus frame beku", () =>
            {
                _selectedFreeze = null;
                SaveEdit(_edit.RemoveFreeze(selected.AtMs), "Frame beku dihapus.");
            }));

        if (_piece is { } piece && _video is not null)
        {
            var removed = _edit.RemovedAt(piece.StartMs) is not null;
            Heading("Bagian dipilih");
            EditPanel.Children.Add(Muted(
                $"{Format(piece.StartMs)} sampai {Format(piece.EndMs)}{(removed ? ", dihapus" : "")}"));
            var row = Row(removed
                ? Action("Kembalikan bagian", () => RestorePiece(piece.StartMs))
                : Action("Hapus bagian ini", () => RemovePiece(piece.StartMs)));
            if (_edit.Splits.Contains(piece.StartMs) && !removed && _edit.RemovedAt(piece.StartMs - 1) is null &&
                _edit.SpeedAt(piece.StartMs) == _edit.SpeedAt(piece.StartMs - 1))
                row.Children.Add(Action("Gabung dengan sebelumnya", () =>
                {
                    SaveEdit(_edit.Join(piece.StartMs), "Potongan digabung.");
                    SelectPiece(piece.StartMs);
                }));
            if (!removed)
                row.Children.Add(Action("Simpan bagian ini jadi video", async () => await ExportEditAsync(piece)));
        }

        AddSpeedSection(Heading, Row, Action, Muted);
        AddZoomSection(Heading, Row, Action, Muted);
        AddVoiceSection(Heading, Row, Action, Muted);

        if (_edit.Freezes.Count > 0)
        {
            Heading("Daftar frame beku");
            foreach (var freeze in _edit.Freezes)
                Row(Action($"{Format(freeze.AtMs)}, {freeze.DurationMs / 1000} dtk", () =>
                {
                    SeekTo(freeze.AtMs);
                    SelectFreeze(freeze.AtMs);
                }, freeze.AtMs == _selectedFreeze ? "ChipOn" : "Chip"));
        }
        if (_edit.Removed.Count > 0)
        {
            Heading("Bagian dihapus");
            foreach (var span in _edit.Removed)
                Row(Action($"Kembalikan {Format(span.StartMs)} sampai {Format(span.EndMs)}",
                    () => SaveEdit(_edit.Restore(span), "Bagian dikembalikan.")));
        }

        Heading("Ekspor hasil edit");
        var size = new ComboBox
        {
            ItemsSource = new[] { "720p", "1080p" }, SelectedItem = $"{_exportHeight}p",
            Width = 90, Focusable = false, Margin = new Thickness(0, 0, 8, 6)
        };
        size.SelectionChanged += (_, _) => _exportHeight = int.Parse(((string)size.SelectedItem).TrimEnd('p'));
        var export = Action("Ekspor video", async () => await ExportEditAsync(null), "Primary");
        export.IsEnabled = !_edit.IsEmpty && !_exporting;
        export.Margin = new Thickness(0, 0, 0, 6);
        Row(size, export);
        EditPanel.Children.Add(Muted(_edit.IsEmpty
            ? "Potong atau bekukan dulu, lalu hasilnya bisa diekspor."
            : "File asli tidak diubah. Gambar, slow motion, zoom, dan suara ikut masuk ke hasil."));
    }

    private async Task ExportEditAsync(Span? only)
    {
        if (_video is null || _exporting) return;
        var ffmpeg = Ffmpeg.Find();
        if (ffmpeg.Length == 0)
        {
            Ui.Error(this, Ffmpeg.Missing);
            return;
        }
        var dialog = new SaveFileDialog
        {
            Filter = "Video MP4|*.mp4",
            FileName = Path.GetFileNameWithoutExtension(_video.Path) + (only is null ? " edit" : " potongan")
        };
        if (dialog.ShowDialog(this) != true) return;

        using var cancel = new CancellationTokenSource();
        void Stop(object? sender, EventArgs e) => cancel.Cancel();
        Closed += Stop;
        _exporting = true;
        BuildEditPanel();
        try
        {
            StatusText.Text = "Menyiapkan ekspor… video panjang butuh waktu lama.";
            var progress = new Progress<(int Done, int Total)>(p =>
                StatusText.Text = $"Mengekspor video… bagian {p.Done} dari {p.Total}");
            var output = await RenderEditAsync(
                ffmpeg, dialog.FileName, only, _exportHeight, progress, cancel.Token);
            StatusText.Text = $"Selesai: {output}";
        }
        catch (OperationCanceledException) { /* jendela ditutup */ }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, $"Ekspor gagal: {ex.Message}");
        }
        finally
        {
            Closed -= Stop;
            _exporting = false;
            BuildEditPanel();
        }
    }

    /// <summary>Menulis hasil edit ke satu file; mengembalikan path file yang dibuat.</summary>
    internal async Task<string> RenderEditAsync(
        string ffmpeg, string file, Span? only, int height,
        IProgress<(int Done, int Total)>? progress, CancellationToken token)
    {
        var video = _video ?? throw new InvalidOperationException("Belum ada video.");
        var items = _edit.ExportItems(video.Id, DurationMs, _session.Events, only);
        var folder = Ffmpeg.TempFolder();
        try
        {
            var clips = await Ffmpeg.PrepareStillsAsync(items.Select(i => new ExportClip(i, video.Path)
            {
                Speed = _edit.SpeedAt(i.StartMs),
                Zoom = _edit.Zooms.Count > 0 ? _edit : null,
                Clamp = true
            }).ToList(), folder, token);
            var exporter = Ffmpeg.Exporter(ffmpeg);
            // Rekaman suara di bagian yang ikut diekspor, pada waktu hasilnya.
            var voices = _edit.Voiceovers
                .Where(v => File.Exists(v.File) && items.Any(i => v.AtMs >= i.StartMs && v.AtMs < i.EndMs))
                .Select(v => (v.File, AtMs: _edit.OutputMs(items, v.AtMs), v.LengthMs)).ToList();
            var outputs = await exporter.ExportAsync(clips, new ExportOptions
            {
                OutputFolder = voices.Count == 0 ? Path.GetDirectoryName(Path.GetFullPath(file))! : folder,
                Name = Path.GetFileNameWithoutExtension(file),
                Height = height,
                ShowCode = false, ShowPlayers = false, ShowMinute = false
            }, progress, token);
            if (voices.Count == 0) return outputs[0];
            var target = Path.GetFullPath(file);
            for (var i = 2; File.Exists(target); i++)
                target = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!,
                    $"{Path.GetFileNameWithoutExtension(file)} ({i}).mp4");
            await exporter.MixVoiceoversAsync(outputs[0], voices, target, token);
            return target;
        }
        finally
        {
            Ffmpeg.TryDelete(folder);
        }
    }

    // ---- Excel dan JSON ----

    private void OnExportExcel(object sender, RoutedEventArgs e) =>
        Export("Excel|*.xlsx", path => EventSheet.Save(_session.Events, _periods, _videos, _players, path));

    private void OnExportJson(object sender, RoutedEventArgs e) =>
        Export("JSON|*.json", path => File.WriteAllText(path, EventJson.Build(_session.Events, _videos, _players)));

    private void OnImportExcel(object sender, RoutedEventArgs e) =>
        Import("Excel|*.xlsx", path => EventSheet.Load(path, _videos, _video!.Id, _players));

    private void OnImportJson(object sender, RoutedEventArgs e) =>
        Import("JSON|*.json", path =>
            EventJson.Adopt(EventJson.Parse(File.ReadAllText(path)), _videos, _video!.Id, _players));

    private void Import(string filter, Func<string, List<MatchEvent>> read)
    {
        if (_video is null)
        {
            StatusText.Text = "Tambah video dulu.";
            return;
        }
        var dialog = new OpenFileDialog { Filter = filter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ApplyImport(read(dialog.FileName));
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Impor gagal: {ex.Message}");
        }
    }

    private void ApplyImport(List<MatchEvent> imported)
    {
        var valid = imported.Where(x => x.StartMs >= 0 && x.EndMs > x.StartMs).ToList();
        if (!Ui.Confirm(this, $"Tambahkan {valid.Count} event ke pertandingan ini?")) return;
        _session.StopAll(NowMs);
        _session.Add(valid);
        _refreshing = true;
        BuildCodePanel();
        _refreshing = false;
        Persist();
        StatusText.Text = $"{valid.Count} event diimpor. Ctrl+Z untuk membatalkan.";
    }

    /// <summary>Untuk uji otomatis: potong, buang, bekukan, salin, tempel, dan susun menu klik kanan.</summary>
    internal void RunEditSmoke()
    {
        var duration = DurationMs is > 0 and < long.MaxValue ? DurationMs : 120_000;
        _session.DurationMs = duration;
        if (_video is { DurationMs: <= 0 }) _video = _video with { DurationMs = duration };
        SplitAt(duration / 4);
        SplitAt(duration / 2);
        RemovePiece(duration / 4);
        FreezeAt(duration / 8, 5_000);
        FreezeAt(duration * 3 / 4, 10_000);
        var saved = _library.LoadVideoEdit(_video!.Id);
        if (saved.Freezes.Count != 2 || saved.Removed.Count != 1)
            throw new InvalidOperationException("Potongan atau frame beku tidak tersimpan.");

        var count = _session.Events.Count;
        Copy(_session.Events[0].Id);
        Paste(duration * 5 / 8);
        if (_session.Events.Count != count + 1) throw new InvalidOperationException("Tempel gagal.");
        if (Timeline.BuildMenu(new Point(Timeline.XOf(duration / 8), 30)).Items.Count < 3)
            throw new InvalidOperationException("Menu klik kanan kosong.");
        UndoRedo(false);
        if (_session.Events.Count != count) throw new InvalidOperationException("Urungkan tempel gagal.");

        // Urungkan juga berlaku untuk editan video.
        FreezeAt(duration * 7 / 16, 4_000);
        UndoRedo(false);
        if (_library.LoadVideoEdit(_video!.Id).Freezes.Count != 2)
            throw new InvalidOperationException("Urungkan frame beku gagal.");
        UndoRedo(true);
        if (_library.LoadVideoEdit(_video!.Id).Freezes.Count != 3)
            throw new InvalidOperationException("Ulangi frame beku gagal.");
        UndoRedo(false);
        SideTabs.SelectedItem = EditTab;
    }
}
