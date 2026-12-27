using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Interop;

namespace ReknoSport.App;

public partial class MainWindow : Window
{
    private sealed record EventItem(Guid Id, long StartMs, string Text)
    {
        public override string ToString() => Text;
    }

    private TaggingSession _session = new();
    private ProjectStore? _store;
    private bool _playing;

    public MainWindow()
    {
        InitializeComponent();
        BuildCodePanel();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => TimeText.Text = Format(NowMs);
        timer.Start();
    }

    private long NowMs => (long)Video.Position.TotalMilliseconds;
    private string Team => (string)((ComboBoxItem)TeamBox.SelectedItem).Content;

    private static string Format(long ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}";

    private void BuildCodePanel()
    {
        foreach (var group in FootballTemplate.Default.GroupBy(c => c.Group))
        {
            CodePanel.Children.Add(new TextBlock { Text = group.Key, Margin = new Thickness(2, 8, 2, 2) });
            var wrap = new WrapPanel();
            foreach (var code in group)
            {
                var button = new Button
                {
                    Content = $"{code.Name} ({code.Hotkey})",
                    Foreground = Brushes.White,
                    Background = (Brush)new BrushConverter().ConvertFromString(code.Color)!
                };
                button.Click += (_, _) => Press(code);
                wrap.Children.Add(button);
            }
            CodePanel.Children.Add(wrap);
        }
    }

    private void Press(CodeButton code)
    {
        if (_store is null) return;
        _session.Press(code, NowMs, Team);
        Persist();
    }

    private void Persist()
    {
        try
        {
            _store?.SaveEvents(_session.Events);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Gagal menyimpan: {ex.Message}", Title);
        }
        Refresh();
    }

    private void Refresh()
    {
        var selected = (EventList.SelectedItem as EventItem)?.Id;
        var periods = _store?.LoadPeriods() ?? [];
        var items = _session.Events.Select(e =>
        {
            var minute = MatchClock.Minute(periods, e.StartMs);
            var labels = string.Join(", ", e.Labels.Select(l => l.Text));
            return new EventItem(e.Id, e.StartMs,
                $"{(minute is null ? "--" : minute + "'"),-5} {Format(e.StartMs)}-{Format(e.EndMs)}  {e.Code}  [{e.Team}]  {labels}");
        }).ToList();
        EventList.ItemsSource = items;
        EventList.SelectedItem = items.FirstOrDefault(i => i.Id == selected);
        StatusText.Text = _session.Recording.Count == 0 ? "" : "Merekam: " + string.Join(", ", _session.Recording);
    }

    /// <summary>Event terpilih, atau yang terakhir dibuat di timeline bila tidak ada pilihan.</summary>
    private Guid? TargetId =>
        (EventList.SelectedItem as EventItem)?.Id ?? _session.Events.LastOrDefault()?.Id;

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video|*.mp4;*.mov;*.mkv;*.avi" };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            _store = new ProjectStore(dialog.FileName + ".rekno.json");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"File proyek tidak bisa dibaca: {ex.Message}", Title);
            return;
        }
        _session = new TaggingSession(_store.LoadEvents());
        Video.Source = new Uri(dialog.FileName);
        Video.Play();
        Video.Pause();
        _playing = false;
        Refresh();
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        if (Video.NaturalDuration.HasTimeSpan)
            _session.DurationMs = (long)Video.NaturalDuration.TimeSpan.TotalMilliseconds;
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e) =>
        MessageBox.Show(this, $"Video tidak bisa diputar: {e.ErrorException.Message}", Title);

    private void OnPlayPause(object sender, RoutedEventArgs e) => TogglePlay();

    private void TogglePlay()
    {
        if (_playing) Video.Pause(); else Video.Play();
        _playing = !_playing;
    }

    private void Seek(long deltaMs) =>
        Video.Position = TimeSpan.FromMilliseconds(Math.Max(0, NowMs + deltaMs));

    private void OnKickoff(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var number = int.Parse((string)((Button)sender).Tag);
        try
        {
            _store.SetPeriod(new Period(number, NowMs, (number - 1) * 45 * 60_000L));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Gagal menyimpan: {ex.Message}", Title);
        }
        Refresh();
    }

    private void OnOutcome(object sender, RoutedEventArgs e)
    {
        if (TargetId is not { } id) return;
        _session.SetLabel(id, new EventLabel("Hasil", (string)((Button)sender).Tag));
        Persist();
    }

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteTarget();

    private void DeleteTarget()
    {
        if (TargetId is not { } id) return;
        _session.Delete(id);
        Persist();
    }

    private void OnEventDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (EventList.SelectedItem is EventItem item)
            Video.Position = TimeSpan.FromMilliseconds(item.StartMs);
    }

    private void OnExportXml(object sender, RoutedEventArgs e) =>
        Export("XML|*.xml", path => SportscodeXml.Export(_session.Events, FootballTemplate.Default).Save(path));

    private void OnExportCsv(object sender, RoutedEventArgs e) =>
        Export("CSV|*.csv", path => File.WriteAllText(path,
            CsvExport.Build(_session.Events, _store!.LoadPeriods()), new UTF8Encoding(true)));

    private void Export(string filter, Action<string> write)
    {
        if (_store is null) return;
        var dialog = new SaveFileDialog { Filter = filter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            write(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Ekspor gagal: {ex.Message}", Title);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_store is null) return;
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        e.Handled = true;

        if (ctrl && e.Key == Key.Z) { if (_session.Undo()) Persist(); }
        else if (ctrl && e.Key == Key.Y) { if (_session.Redo()) Persist(); }
        else if (Keyboard.Modifiers != ModifierKeys.None) e.Handled = false;
        else if (e.Key == Key.Space) TogglePlay();
        else if (e.Key == Key.Left) Seek(-5000);
        else if (e.Key == Key.Right) Seek(5000);
        else if (e.Key == Key.Down) Seek(-1000);
        else if (e.Key == Key.Up) Seek(1000);
        // MediaElement tidak punya frame step; 40 ms = perkiraan 1 frame pada 25 fps.
        else if (e.Key == Key.OemComma) Seek(-40);
        else if (e.Key == Key.OemPeriod) Seek(40);
        else if (e.Key == Key.Enter) { _session.StopAll(NowMs); Persist(); }
        else if (e.Key == Key.Escape) { _session.CancelLastRecording(); Refresh(); }
        else if (e.Key == Key.Back) DeleteLast();
        else if (!e.IsRepeat && FindCode(e.Key) is { } code) Press(code);
        else e.Handled = false;
    }

    private void DeleteLast()
    {
        EventList.SelectedItem = null;
        DeleteTarget();
    }

    private static CodeButton? FindCode(Key key)
    {
        var character = key switch
        {
            >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
            >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
            _ => '\0'
        };
        return FootballTemplate.Default.FirstOrDefault(c => c.Hotkey == character);
    }
}
