using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NAudio.Wave;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Slow motion, zoom dengan keyframe, dan rekaman suara.</summary>
public partial class MainWindow
{
    private long? _selectedZoom;
    private (long At, double Scale)? _aimNew;

    private WaveInEvent? _microphone;
    private WaveFileWriter? _writer;
    private readonly object _writerLock = new();
    private long _recordAtMs;
    private string _recordFile = "";

    private MediaPlayer? _voice;
    private Guid? _playingVoice;

    private bool IsRecording => _microphone is not null;

    private delegate Button ActionMaker(string text, System.Action action, string style = "Chip");

    // ---- Kecepatan ----

    private void ApplySpeed(long ms)
    {
        var target = (SpeedBox.SelectedItem as double? ?? 1) * _edit.SpeedAt(ms);
        if (Math.Abs(Video.SpeedRatio - target) > 0.001) Video.SpeedRatio = target;
    }

    private void SetSpeed(Span span, double factor)
    {
        var next = _edit.SetSpeed(span, factor, DurationMs);
        _piece = span;
        SaveEdit(next, factor == 1 ? "Kecepatan kembali normal." : $"Bagian itu diputar {factor:0.##}x.");
    }

    private void SlowFromHere()
    {
        if (_video is null) return;
        var start = Math.Min(NowMs, Math.Max(0, DurationMs - 5_000));
        var span = new Span(start, Math.Min(DurationMs, start + 5_000));
        SetSpeed(span, 0.5);
    }

    private void AddSpeedSection(
        Action<string> heading, Func<UIElement[], WrapPanel> row, ActionMaker button, Func<string, double, TextBlock> muted)
    {
        heading("Slow motion");
        if (_piece is { } piece)
        {
            var current = _edit.SpeedAt(piece.StartMs);
            row(new[] { 0.25, 0.5, 0.75, 1.0, 2.0 }
                .Select(f => (UIElement)button($"{f:0.##}x", () => SetSpeed(piece, f),
                    Math.Abs(current - f) < 0.01 ? "ChipOn" : "Chip")).ToArray());
        }
        else EditPanel.Children.Add(muted("Klik bagian di strip video untuk mengatur kecepatannya.", 0));
        row([button("Perlambat 5 detik dari sini", SlowFromHere)]);
    }

    // ---- Zoom ----

    private void SelectZoom(long at)
    {
        (_selectedZoom, _selectedFreeze, _piece) = (at, null, null);
        Timeline.SelectVideo(null, null);
        BuildEditPanel();
    }

    private void StartAim((long At, double Scale)? create)
    {
        if (_video is null) return;
        if (_playing) TogglePlay();
        _aimNew = create;
        Aim.Visibility = Visibility.Visible;
    }

    private void CancelAim()
    {
        _aimNew = null;
        Aim.Visibility = Visibility.Collapsed;
    }

    /// <summary>Persegi video di dalam area pemutar (Stretch="Uniform").</summary>
    private Rect VideoArea()
    {
        double width = Stage.ActualWidth, height = Stage.ActualHeight;
        if (Video.NaturalVideoWidth == 0 || width <= 0 || height <= 0) return new Rect(0, 0, width, height);
        var scale = Math.Min(width / Video.NaturalVideoWidth, height / Video.NaturalVideoHeight);
        var (w, h) = (Video.NaturalVideoWidth * scale, Video.NaturalVideoHeight * scale);
        return new Rect((width - w) / 2, (height - h) / 2, w, h);
    }

    private void OnAim(object sender, MouseButtonEventArgs e)
    {
        var area = VideoArea();
        var point = e.GetPosition(Stage);
        if (area.Width <= 0 || !area.Contains(point)) return;
        var (x, y) = ((point.X - area.Left) / area.Width, (point.Y - area.Top) / area.Height);
        var create = _aimNew;
        CancelAim();
        if (create is { } z)
        {
            var next = _edit.AddZoom(z.At, 3_000, z.Scale, x, y);
            _selectedZoom = next.Zooms.First(k => k.Scale > 1 && k.AtMs >= z.At - 100).AtMs;
            SaveEdit(next, "Zoom ditambahkan. Putar dari sedikit sebelumnya untuk melihat.");
            SeekTo(_selectedZoom.Value);
        }
        else if (_edit.Zooms.FirstOrDefault(k => k.AtMs == _selectedZoom) is { } key)
            SaveEdit(_edit.ChangeZoom(key.AtMs, key.Scale, x, y), "Pusat zoom dipindah.");
    }

    private void OnRenderZoom(object? sender, EventArgs e)
    {
        var area = VideoArea();
        // Saat memilih pusat, tampilan penuh agar titiknya bisa diklik.
        var (scale, x, y) = Aim.Visibility == Visibility.Visible || _video is null
            ? (1, 0.5, 0.5)
            : _edit.ZoomAt(_frozen?.AtMs ?? NowMs);
        if (scale <= 1.001 || area.Width <= 0)
        {
            if (Stage.RenderTransform != Transform.Identity) Stage.RenderTransform = Transform.Identity;
            if (Viewport.Clip is not null) Viewport.Clip = null;
            return;
        }
        var centre = new Point(area.Left + x * area.Width, area.Top + y * area.Height);
        var middle = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        var matrix = new System.Windows.Media.Matrix(scale, 0, 0, scale, middle.X - centre.X * scale, middle.Y - centre.Y * scale);
        if (Stage.RenderTransform is MatrixTransform old && old.Matrix == matrix) return;
        Stage.RenderTransform = new MatrixTransform(matrix);
        Viewport.Clip = new RectangleGeometry(area);
    }

    private void AddZoomSection(
        Action<string> heading, Func<UIElement[], WrapPanel> row, ActionMaker button, Func<string, double, TextBlock> muted)
    {
        heading("Zoom");
        row([
            button("Zoom di sini", () => StartAim((NowMs, 2))),
            button("Tambah keyframe", () =>
            {
                var at = NowMs;
                var (scale, x, y) = _edit.ZoomAt(at);
                _selectedZoom = at;
                SaveEdit(_edit.SetZoomKey(new ZoomKey(at, scale, x, y)), "Keyframe ditambahkan.");
            })
        ]);
        if (_edit.Zooms.FirstOrDefault(k => k.AtMs == _selectedZoom) is not { } key)
        {
            if (_edit.Zooms.Count == 0)
                EditPanel.Children.Add(muted("Zoom di sini: klik titik di video, gambar membesar halus selama 3 detik.", 0));
        }
        else
        {
            var label = muted($"Keyframe {Format(key.AtMs)}, {key.Scale:0.0}x", 0);
            var slider = new Slider
            {
                Minimum = 1, Maximum = VideoEdit.MaximumZoom, Value = key.Scale, TickFrequency = 0.1,
                IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, Focusable = false,
                Margin = new Thickness(0, 0, 0, 8)
            };
            slider.ValueChanged += (_, e) =>
            {
                if (_video is null || _edit.Zooms.FirstOrDefault(k => k.AtMs == key.AtMs) is not { } now) return;
                // Panel tidak dibangun ulang agar slider bisa terus diseret.
                _edit = _edit.ChangeZoom(now.AtMs, e.NewValue, now.X, now.Y);
                _library.SaveVideoEdit(_video.Id, _edit);
                Timeline.Edit = _edit;
                label.Text = $"Keyframe {Format(key.AtMs)}, {e.NewValue:0.0}x";
            };
            EditPanel.Children.Add(label);
            EditPanel.Children.Add(slider);
            row([
                button("Atur titik pusat", () =>
                {
                    SeekTo(key.AtMs);
                    StartAim(null);
                }),
                button("Hapus keyframe", () =>
                {
                    _selectedZoom = null;
                    SaveEdit(_edit.RemoveZoomKey(key.AtMs), "Keyframe dihapus.");
                })
            ]);
        }
        if (_edit.Zooms.Count == 0) return;
        row(_edit.Zooms.Select(k => (UIElement)button($"{Format(k.AtMs)} {k.Scale:0.#}x", () =>
        {
            SeekTo(k.AtMs);
            SelectZoom(k.AtMs);
        }, k.AtMs == _selectedZoom ? "ChipOn" : "Chip")).ToArray());
        row([button("Hapus semua zoom", () =>
        {
            _selectedZoom = null;
            SaveEdit(_edit with { Zooms = [] }, "Semua zoom dihapus.");
        })]);
    }

    // ---- Rekaman suara ----

    private void StartRecording()
    {
        if (_video is null || IsRecording) return;
        if (WaveInEvent.DeviceCount == 0)
        {
            Ui.Error(this, "Mikrofon tidak ditemukan. Pasang mikrofon, lalu coba lagi.");
            return;
        }
        StopVoice();
        CancelAim();
        // Direkam pada kecepatan normal supaya waktunya sama dengan hasil ekspor.
        SpeedBox.SelectedItem = 1.0;
        _recordAtMs = NowMs;
        _recordFile = Path.Combine(App.DataFolder, "voiceover", $"{Guid.NewGuid():N}.wav");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_recordFile)!);
            var microphone = new WaveInEvent { WaveFormat = new WaveFormat(48_000, 16, 1), BufferMilliseconds = 100 };
            _writer = new WaveFileWriter(_recordFile, microphone.WaveFormat);
            microphone.DataAvailable += (_, e) =>
            {
                lock (_writerLock) _writer?.Write(e.Buffer, 0, e.BytesRecorded);
            };
            microphone.StartRecording();
            _microphone = microphone;
        }
        catch (Exception ex)
        {
            _writer?.Dispose();
            _writer = null;
            App.Log(ex);
            Ui.Error(this, $"Rekaman tidak bisa dimulai: {ex.Message}. Periksa izin mikrofon di Windows.");
            return;
        }
        // Suara video dimatikan agar tidak ikut terekam lewat speaker.
        Video.Volume = 0;
        (_lastTickMs, _doneFreezeMs) = (_recordAtMs, null);
        if (!_playing)
        {
            Video.Play();
            _playing = true;
        }
        BuildEditPanel();
        StatusText.Text = "Merekam suara… klik Berhenti merekam bila selesai.";
    }

    private void StopRecording()
    {
        if (_microphone is not { } microphone) return;
        _microphone = null;
        long length = 0;
        try
        {
            microphone.StopRecording();
            microphone.Dispose();
            lock (_writerLock)
            {
                if (_writer is not null) length = (long)_writer.TotalTime.TotalMilliseconds;
                _writer?.Dispose();
                _writer = null;
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
        Video.Volume = 0.5;
        Video.Pause();
        _playing = false;
        _frozen = null;
        if (length < 500)
        {
            BuildEditPanel();
            StatusText.Text = "Rekaman terlalu pendek, tidak disimpan.";
            return;
        }
        SaveEdit(_edit.AddVoiceover(new Voiceover(Guid.NewGuid(), _recordFile, _recordAtMs, length)),
            $"Suara {length / 1000} detik disimpan di {Format(_recordAtMs)}.");
    }

    private void PlayVoice(Voiceover voice)
    {
        StopVoice();
        if (!File.Exists(voice.File)) return;
        _voice = new MediaPlayer();
        _voice.Open(new Uri(voice.File));
        _voice.MediaEnded += (_, _) =>
        {
            Video.Volume = 0.5;
        };
        _voice.SpeedRatio = SpeedBox.SelectedItem as double? ?? 1;
        _voice.Play();
        _playingVoice = voice.Id;
        // Suara asli dikecilkan selama narasi.
        Video.Volume = 0.12;
    }

    private void PauseVoice() => _voice?.Pause();

    private void ResumeVoice() => _voice?.Play();

    private void StopVoice()
    {
        if (_voice is null) return;
        _voice.Close();
        _voice = null;
        _playingVoice = null;
        Video.Volume = 0.5;
    }

    /// <summary>
    /// Titik tahan saat diputar. Bila video punya narasi (atau sedang direkam), gambar juga menahan
    /// video seperti di hasil ekspor, supaya suara tetap pas.
    /// </summary>
    private IEnumerable<Freeze> Holds()
    {
        if (!IsRecording && _edit.Voiceovers.Count == 0) return _edit.Freezes;
        var drawings = _session.Events.Where(e => e.VideoId == _video?.Id).SelectMany(e => e.Drawings)
            .Where(s => _edit.FreezeNear(s.TimeMs) is null)
            .Select(s => new Freeze(s.TimeMs, s.FreezeMs));
        return _edit.Freezes.Concat(drawings).OrderBy(f => f.AtMs);
    }

    private void AddVoiceSection(
        Action<string> heading, Func<UIElement[], WrapPanel> row, ActionMaker button, Func<string, double, TextBlock> muted)
    {
        heading("Suara");
        row([IsRecording
            ? button("Berhenti merekam", StopRecording, "ChipOn")
            : button("Rekam voiceover", StartRecording)]);
        if (_edit.Voiceovers.Count == 0)
            EditPanel.Children.Add(muted("Video berjalan dari posisi ini sambil lu bicara.", 0));
        foreach (var voice in _edit.Voiceovers)
            row([
                button($"{Format(voice.AtMs)}, {voice.LengthMs / 1000} dtk", () =>
                {
                    SeekTo(Math.Max(0, voice.AtMs - 200));
                    if (!_playing) TogglePlay();
                }),
                button("Hapus", () =>
                {
                    StopVoice();
                    SaveEdit(_edit.RemoveVoiceover(voice.Id), "Rekaman suara dihapus.");
                    try { File.Delete(voice.File); }
                    catch (IOException) { /* masih dipakai; dibiarkan */ }
                })
            ]);
    }

    /// <summary>Untuk uji otomatis: slow motion, zoom, dan satu rekaman suara dari file.</summary>
    internal void RunMediaSmoke(string sound)
    {
        var duration = DurationMs is > 0 and < long.MaxValue ? DurationMs : 120_000;
        _session.DurationMs = duration;
        if (_video is { DurationMs: <= 0 }) _video = _video with { DurationMs = duration };
        SetSpeed(new Span(duration * 7 / 8, duration * 15 / 16), 0.5);
        var zoom = _edit.AddZoom(duration * 5 / 8, 3_000, 2.5, 0.4, 0.5);
        _selectedZoom = zoom.Zooms.First(k => k.Scale > 1).AtMs;
        SaveEdit(zoom.AddVoiceover(new Voiceover(Guid.NewGuid(), sound, duration * 5 / 8, 3_000)), "Uji");
        var saved = _library.LoadVideoEdit(_video!.Id);
        if (saved.Speeds.Count != 1 || saved.Zooms.Count != 4 || saved.Voiceovers.Count != 1)
            throw new InvalidOperationException("Slow motion, zoom, atau suara tidak tersimpan.");
        SideTabs.SelectedItem = EditTab;
    }
}
