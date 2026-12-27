using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ReknoSport.Export;

namespace ReknoSport.App;

/// <summary>Memutar klip berurutan (PRD PLY-02 dan klik sel matrix).</summary>
public partial class PlayerWindow : Window
{
    private readonly IReadOnlyList<ExportClip> _clips;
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
        _timer.Tick += (_, _) =>
        {
            if (!_ready || !_playing || Video.Position.TotalMilliseconds < _clips[_index].Item.EndMs) return;
            if (_index + 1 < _clips.Count) Go(_index + 1);
            else TogglePlay();
        };
        Loaded += (_, _) => { Go(0); _timer.Start(); };
        Closed += (_, _) => { _timer.Stop(); Video.Close(); };
    }

    private void Go(int index)
    {
        _index = Math.Clamp(index, 0, _clips.Count - 1);
        var clip = _clips[_index];
        CaptionText.Text = $"{_index + 1}/{_clips.Count}  {VideoExporter.Overlay(clip.Item, _caption)}";
        _playing = true;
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
