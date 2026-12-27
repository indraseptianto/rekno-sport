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
    private IReadOnlyList<CodeButton> _codes = FootballTemplate.Default;
    private bool _playing;
    private bool _refreshing;

    private const string All = "Semua";

    public MainWindow()
    {
        InitializeComponent();
        SpeedBox.ItemsSource = new[] { 0.25, 0.5, 1.0, 1.5, 2.0, 4.0 };
        SpeedBox.SelectedItem = 1.0;
        SetChoices(FilterTeam, "Kita", "Lawan");
        SetChoices(FilterOutcome, "Berhasil", "Gagal");
        SetChoices(FilterHalf, "1", "2");
        BuildCodePanel();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => TimeText.Text = Format(NowMs);
        timer.Start();
    }

    private long NowMs => (long)Video.Position.TotalMilliseconds;
    private string Team => (string)((ComboBoxItem)TeamBox.SelectedItem).Content;

    private static string Format(long ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}";

    private static void SetChoices(ComboBox box, params string[] values)
    {
        box.ItemsSource = new[] { All }.Concat(values).ToList();
        box.SelectedIndex = 0;
    }

    private static string? Choice(ComboBox box) => box.SelectedItem is string s && s != All ? s : null;

    private void BuildCodePanel()
    {
        var names = _codes.Select(c => c.Name).ToArray();
        CodeBox.ItemsSource = names;
        // Event lama bisa memakai kode yang sudah tidak ada di template.
        SetChoices(FilterCode, names.Union(_session.Events.Select(e => e.Code)).ToArray());
        CodePanel.Children.Clear();
        foreach (var group in _codes.GroupBy(c => c.Group))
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
        var filter = new EventFilter(
            Code: Choice(FilterCode),
            Team: Choice(FilterTeam),
            Label: Choice(FilterOutcome),
            Half: int.TryParse(Choice(FilterHalf), out var half) ? half : null,
            FavoriteOnly: FilterFavorite.IsChecked == true);
        var items = filter.Apply(_session.Events, periods).Select(e =>
        {
            var minute = MatchClock.Minute(periods, e.StartMs);
            var labels = string.Join(", ", e.Labels.Select(l => l.Text));
            var marks = (e.IsFavorite ? " \u2605" : "") + (e.Rating == Rating.None ? "" : $" {e.Rating}");
            return new EventItem(e.Id, e.StartMs,
                $"{(minute is null ? "--" : minute + "'"),-5} {Format(e.StartMs)}-{Format(e.EndMs)}  {e.Code}  [{e.Team}]  {labels}{marks}  {e.Note}");
        }).ToList();
        _refreshing = true;
        EventList.ItemsSource = items;
        EventList.SelectedItem = items.FirstOrDefault(i => i.Id == selected);
        _refreshing = false;
        if ((EventList.SelectedItem as EventItem)?.Id != selected) NoteBox.Text = "";
        var recording = _session.Recording.Count == 0 ? "" : "Merekam: " + string.Join(", ", _session.Recording);
        StatusText.Text = $"{items.Count}/{_session.Events.Count} event  {recording}";
    }

    /// <summary>Event terpilih, atau yang terakhir dibuat bila tidak ada pilihan.</summary>
    private Guid? TargetId =>
        (EventList.SelectedItem as EventItem)?.Id ?? _session.LastCreatedId;

    private void Change(Action<Guid> action)
    {
        if (_store is null || TargetId is not { } id) return;
        action(id);
        Persist();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        var id = (EventList.SelectedItem as EventItem)?.Id;
        NoteBox.Text = _session.Events.FirstOrDefault(x => x.Id == id)?.Note ?? "";
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (_store is not null) Refresh();
    }

    private void OnSpeedChanged(object sender, SelectionChangedEventArgs e)
    {
        // Video bisa masih null saat InitializeComponent.
        if (Video is not null && SpeedBox.SelectedItem is double speed) Video.SpeedRatio = speed;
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
        if (_store is null) return;
        if (_session.ShiftAll(long.Parse((string)((Button)sender).Tag))) Persist();
        else StatusText.Text = "Tidak bisa digeser: ada event di batas video.";
    }

    private void OnChangeCode(object sender, RoutedEventArgs e)
    {
        if (CodeBox.SelectedItem is string code) Change(id => _session.ChangeCode(id, code));
    }

    private void OnImportTemplate(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var dialog = new OpenFileDialog { Filter = "Template|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var codes = CodeTemplate.Parse(File.ReadAllText(dialog.FileName));
            _store.SaveTemplate(codes);
            _codes = codes;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Template ditolak: {ex.Message}", Title);
            return;
        }
        _session.StopAll(NowMs);
        BuildCodePanel();
        Persist();
    }

    private void OnExportTemplate(object sender, RoutedEventArgs e) =>
        Export("Template|*.json", path => File.WriteAllText(path, CodeTemplate.Serialize(_codes)));

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video|*.mp4;*.mov;*.mkv;*.avi" };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var store = new ProjectStore(dialog.FileName + ".rekno.json");
            CodeTemplate.Validate(store.LoadTemplate());
            _store = store;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"File proyek tidak bisa dibaca: {ex.Message}", Title);
            return;
        }
        _session = new TaggingSession(_store.LoadEvents());
        _codes = _store.LoadTemplate();
        NoteBox.Text = "";
        BuildCodePanel();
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
        if (SpeedBox.SelectedItem is double speed) Video.SpeedRatio = speed;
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

    private void OnLabel(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        Change(id => _session.SetLabel(id, new EventLabel(parts[0], parts[1])));
    }

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteTarget();

    private void DeleteTarget() => Change(_session.Delete);

    private void OnEventDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (EventList.SelectedItem is EventItem item)
            Video.Position = TimeSpan.FromMilliseconds(item.StartMs);
    }

    private void OnExportXml(object sender, RoutedEventArgs e) =>
        Export("XML|*.xml", path => SportscodeXml.Export(_session.Events, _codes).Save(path));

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
        if (NoteBox.IsKeyboardFocused)
        {
            // Saat mengetik, hotkey nonaktif.
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            if (e.Key == Key.Enter) Change(id => _session.SetNote(id, NoteBox.Text));
            Focus();
            e.Handled = true;
            return;
        }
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
        NoteBox.Text = "";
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
        return _codes.FirstOrDefault(c => c.Hotkey == character);
    }
}
