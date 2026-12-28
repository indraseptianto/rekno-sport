using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using ReknoSport.Domain;
using ReknoSport.Export;

namespace ReknoSport.App;

/// <summary>Betulkan pelacakan: seret bulatan ke pemain yang benar, sisanya dilacak ulang dari situ.</summary>
public partial class CorrectWindow : Window
{
    private readonly string _ffmpeg;
    private readonly string _video;
    private readonly string _frames = Ffmpeg.TempFolder();
    private readonly Stack<Scene> _history = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly TaskCompletionSource _ready = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(Follow.StepMs) };
    private Scene _scene;
    private bool _busy = true;

    public Scene? Result { get; private set; }

    /// <summary>Selesai saat frame sudah siap ditampilkan.</summary>
    public Task Ready => _ready.Task;

    public CorrectWindow(string ffmpeg, string video, Scene scene)
    {
        (_ffmpeg, _video, _scene) = (ffmpeg, video, scene);
        InitializeComponent();
        StatusText.Text = "Menyiapkan frame…";
        StepSlider.IsEnabled = PlayButton.IsEnabled = false;
        View.Corrected += async (track, at) => await CorrectAsync(track, at);
        _timer.Tick += (_, _) =>
        {
            if (StepSlider.Value >= StepSlider.Maximum) Stop();
            else StepSlider.Value++;
        };
        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _cancel.Cancel();
            Ffmpeg.TryDelete(_frames);
        };
    }

    private async Task LoadAsync()
    {
        try
        {
            Directory.CreateDirectory(_frames);
            var count = (int)(_scene.FollowMs / Follow.StepMs) + 1;
            await Ffmpeg.Exporter(_ffmpeg).GrabFramesAsync(_video, _scene.TimeMs, count, _frames, _cancel.Token);
            // Video bisa habis lebih dulu.
            StepSlider.Maximum = Math.Max(0, Directory.GetFiles(_frames, "v*.png").Length - 1);
            StepSlider.IsEnabled = PlayButton.IsEnabled = true;
            _busy = false;
            ShowStep(0);
            Hint();
            _ready.TrySetResult();
        }
        catch (OperationCanceledException) { _ready.TrySetCanceled(); }
        catch (Exception ex)
        {
            App.Log(ex);
            StatusText.Text = $"Frame tidak bisa disiapkan: {ex.Message}";
            _ready.TrySetException(ex);
        }
    }

    private void Hint() => StatusText.Text =
        "Geser slider sampai ada bulatan yang lepas, lalu seret ke kaki pemain yang benar. Sesudahnya dilacak ulang.";

    public void ShowStep(int step)
    {
        StepSlider.Value = step;
        var file = Path.Combine(_frames, $"v{step:00000}.png");
        if (!File.Exists(file)) return;
        View.Show(DrawingRenderer.Load(file), _scene, step);
        TimeText.Text = $"+{step * Follow.StepMs / 1000.0:0.0} dtk";
    }

    private void OnStepChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_busy) ShowStep((int)e.NewValue);
    }

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (_timer.IsEnabled)
        {
            Stop();
            return;
        }
        if (StepSlider.Value >= StepSlider.Maximum) StepSlider.Value = 0;
        PlayButton.Content = "Jeda";
        _timer.Start();
    }

    private void Stop()
    {
        _timer.Stop();
        PlayButton.Content = "Putar";
    }

    private async Task CorrectAsync(int track, FramePoint at)
    {
        var step = (int)StepSlider.Value;
        if (_busy || step == 0)
        {
            StatusText.Text = "Posisi awal diubah lewat tombol Ubah pada gambarnya.";
            ShowStep(step);
            return;
        }
        Stop();
        Busy(true);
        try
        {
            var progress = new Progress<double>(p => StatusText.Text = $"Melacak ulang… {p:P0}");
            var fixedTrack = await new PlayerTracker(_ffmpeg).RetrackAsync(
                _video, _scene, track, step, at, progress, _cancel.Token);
            _history.Push(_scene);
            _scene = _scene with { Tracks = _scene.Tracks.Select((t, i) => i == track ? fixedTrack : t).ToList() };
            Hint();
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            App.Log(ex);
            StatusText.Text = $"Gagal melacak ulang: {ex.Message}";
        }
        Busy(false);
        ShowStep(step);
    }

    private void Busy(bool busy)
    {
        _busy = busy;
        StepSlider.IsEnabled = PlayButton.IsEnabled = View.IsEnabled = !busy;
        UndoButton.IsEnabled = SaveButton.IsEnabled = !busy && _history.Count > 0;
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        if (_busy || !_history.TryPop(out var before)) return;
        _scene = before;
        Busy(false);
        ShowStep((int)StepSlider.Value);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Result = _scene;
        DialogResult = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _cancel.Cancel();
        base.OnClosing(e);
    }
}
