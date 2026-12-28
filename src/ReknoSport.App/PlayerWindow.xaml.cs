using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ReknoSport.Domain;
using ReknoSport.Export;

namespace ReknoSport.App;

/// <summary>Memutar klip berurutan (PRD PLY-02 dan klik sel matrix).</summary>
public partial class PlayerWindow : Window
{
    private IReadOnlyList<ExportClip> _clips;
    private readonly string _stills = Ffmpeg.TempFolder();
    private readonly Queue<Scene> _freezes = new();
    private double _freezeLeftMs;
    private Scene? _following;
    private Scene? _frozen;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly ExportOptions _caption = new() { OutputFolder = "", ShowNote = true };
    private int _index;
    private string _path = "";
    private bool _ready;
    private bool _playing = true;

    public PlayerWindow(IReadOnlyList<ExportClip> clips)
    {
        _clips = clips;
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
        Moving.Source = () =>
        {
            if (_following is null || Still.Visibility == Visibility.Visible || Video.NaturalVideoWidth == 0) return null;
            var offset = (long)Video.Position.TotalMilliseconds - _following.TimeMs;
            return offset < 0 || offset > _following.FollowMs
                ? null
                : (_following, offset, new Size(Video.NaturalVideoWidth, Video.NaturalVideoHeight));
        };
        Loaded += async (_, _) =>
        {
            try
            {
                _clips = await Ffmpeg.PrepareStillsAsync(_clips, _stills, layers: false);
            }
            catch (Exception ex)
            {
                // Tetap bisa presentasi, tanpa gambar.
                if (!App.Smoke) Ui.Error(this, $"Gambar tidak bisa ditampilkan: {ex.Message}");
            }
            if (!IsLoaded) return;
            Go(0);
            _timer.Start();
        };
        Closed += (_, _) => { _timer.Stop(); Video.Close(); Ffmpeg.TryDelete(_stills); };
    }

    private void Tick()
    {
        if (!_ready || !_playing) return;
        if (Still.Visibility == Visibility.Visible)
        {
            _freezeLeftMs -= _timer.Interval.TotalMilliseconds;
            ShowIntro();
            if (_freezeLeftMs > 0) return;
            Still.Visibility = Visibility.Collapsed;
            Video.Play();
            return;
        }
        var position = Video.Position.TotalMilliseconds;
        if (_freezes.TryPeek(out var scene) && position >= scene.TimeMs)
        {
            _freezes.Dequeue();
            Video.Pause();
            Still.Source = DrawingRenderer.Load(_clips[_index].Stills[scene.Id]);
            Still.Visibility = Visibility.Visible;
            _freezeLeftMs = scene.FreezeMs;
            _following = scene.Follows ? scene : null;
            _frozen = scene;
            ShowIntro();
            return;
        }
        var end = _clips[_index].Item.EndMs;
        if (_following is not null) end = Math.Max(end, _following.TimeMs + _following.FollowMs);
        if (position < end) return;
        if (_index + 1 < _clips.Count) Go(_index + 1);
        else TogglePlay();
    }

    // Animasi masuk: ganti gambar beku tiap langkah sampai gambarnya lengkap.
    private void ShowIntro()
    {
        if (_frozen is not { } scene || !_clips[_index].Intros.TryGetValue(scene.Id, out var folder)) return;
        var frame = (int)((scene.FreezeMs - _freezeLeftMs) / Follow.StepMs);
        var file = System.IO.Path.Combine(folder, $"f{frame:00000}.png");
        if (System.IO.File.Exists(file)) Still.Source = DrawingRenderer.Load(file);
        else
        {
            Still.Source = DrawingRenderer.Load(_clips[_index].Stills[scene.Id]);
            _frozen = null;
        }
    }

    private void Go(int index)
    {
        _index = Math.Clamp(index, 0, _clips.Count - 1);
        var clip = _clips[_index];
        CaptionText.Text = $"{_index + 1}/{_clips.Count}  {VideoExporter.Overlay(clip.Item, _caption)}";
        _playing = true;
        _following = null;
        Still.Visibility = Visibility.Collapsed;
        if (clip.VideoPath == _path && _ready)
        {
            Start();
            return;
        }
        _path = clip.VideoPath;
        _ready = false;
        Video.Source = new Uri(_path);
        Video.Play();
    }

    private void Start()
    {
        Still.Visibility = Visibility.Collapsed;
        _freezes.Clear();
        _following = null;
        _frozen = null;
        var clip = _clips[_index];
        foreach (var scene in clip.Item.Drawings.Where(d => clip.Stills.ContainsKey(d.Id)).OrderBy(d => d.TimeMs))
            _freezes.Enqueue(scene);
        Video.Position = TimeSpan.FromMilliseconds(_clips[_index].Item.StartMs);
        Video.Play();
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        _ready = true;
        Start();
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e) =>
        CaptionText.Text = $"Video tidak bisa diputar: {_path}";

    private void TogglePlay()
    {
        _playing = !_playing;
        // Saat frame beku, jeda hanya menghentikan hitungan.
        if (Still.Visibility == Visibility.Visible) return;
        if (!_playing) Video.Pause();
        else if (Video.Position.TotalMilliseconds >= _clips[_index].Item.EndMs) Start();
        else Video.Play();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) TogglePlay();
        else if (e.Key == Key.Left) Go(_index - 1);
        else if (e.Key == Key.Right) Go(_index + 1);
        else if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.F11)
        {
            var full = WindowStyle == WindowStyle.None;
            WindowState = WindowState.Normal;
            WindowStyle = full ? WindowStyle.SingleBorderWindow : WindowStyle.None;
            if (!full) WindowState = WindowState.Maximized;
        }
        else return;
        e.Handled = true;
    }
}
