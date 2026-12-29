using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

public partial class PlaylistWindow : Window
{
    private sealed record Row(PlaylistItem Item, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly Library _library;
    private readonly Match _match;
    private readonly List<PlaylistItem> _filtered;
    private readonly PlaylistItem? _selected;
    private Playlist? _current;
    private Point _dragOrigin;
    private int _dragIndex = -1;

    public PlaylistWindow(Library library, Match match, List<MatchEvent> filtered, MatchEvent? selected)
    {
        _library = library;
        _match = match;
        List<Player> players = [.. library.Players(match.OurTeamId), .. library.Players(match.OpponentTeamId)];
        var periods = library.Periods(match.Id);
        _filtered = filtered.Select(e => PlaylistItem.From(e, players, periods)).ToList();
        _selected = selected is null ? null : PlaylistItem.From(selected, players, periods);
        InitializeComponent();
        AddFilteredButton.Content = $"Tambah hasil filter ({_filtered.Count})";
        AddSelectedButton.IsEnabled = _selected is not null;
        Reload(null);
    }

    internal void RunSmoke() => OnAddFiltered(this, new RoutedEventArgs());

    private void Reload(Guid? select)
    {
        var lists = _library.Playlists(_match.Id);
        PlaylistList.ItemsSource = lists;
        PlaylistList.SelectedItem = lists.FirstOrDefault(p => p.Id == select) ?? lists.FirstOrDefault();
        if (PlaylistList.SelectedItem is null) ShowItems(null, -1);
    }

    private void ShowItems(Playlist? playlist, int select)
    {
        _current = playlist;
        ItemList.ItemsSource = playlist?.Items.Select((i, n) => new Row(i,
            $"{n + 1}. {(i.Minute is { } m ? m + "' " : "")}{i.Title}  {i.Players}  " +
            $"({(i.EndMs - i.StartMs) / 1000} s)  {i.Note}")).ToList();
        ItemList.SelectedIndex = select;
    }

    private void Save(Playlist playlist, int select)
    {
        _library.SavePlaylist(playlist);
        var index = PlaylistList.SelectedIndex;
        var lists = (List<Playlist>)PlaylistList.ItemsSource;
        if (index >= 0) lists[index] = playlist;
        ShowItems(playlist, select);
    }

    private void OnPlaylistSelected(object sender, SelectionChangedEventArgs e)
    {
        if (PlaylistList.SelectedItem is Playlist playlist) ShowItems(playlist, -1);
    }

    private void OnNew(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var playlist = new Playlist
        {
            MatchId = _match.Id,
            Name = name.Length > 0 ? name : $"Playlist {PlaylistList.Items.Count + 1}"
        };
        _library.SavePlaylist(playlist);
        NameBox.Text = "";
        Reload(playlist.Id);
    }

    private void OnDeletePlaylist(object sender, RoutedEventArgs e)
    {
        if (_current is null || !Ui.Confirm(this, $"Hapus playlist \"{_current.Name}\"?")) return;
        _library.DeletePlaylist(_current.Id);
        Reload(null);
    }

    private void Add(IEnumerable<PlaylistItem> items)
    {
        if (_current is null) OnNew(this, new RoutedEventArgs());
        // Tiap tambahan mendapat ID sendiri.
        Save(_current! with { Items = [.. _current!.Items, .. items.Select(i => i with { Id = Guid.NewGuid() })] }, -1);
    }

    private void OnAddFiltered(object sender, RoutedEventArgs e) => Add(_filtered);

    private void OnAddSelected(object sender, RoutedEventArgs e)
    {
        if (_selected is not null) Add([_selected]);
    }

    private void Move(int from, int to)
    {
        if (_current is null || from < 0 || to < 0 || to >= _current.Items.Count) return;
        Save(_current.Move(from, to), to);
    }

    private void OnUp(object sender, RoutedEventArgs e) => Move(ItemList.SelectedIndex, ItemList.SelectedIndex - 1);

    private void OnDown(object sender, RoutedEventArgs e) => Move(ItemList.SelectedIndex, ItemList.SelectedIndex + 1);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_current is null || ItemList.SelectedItem is not Row row) return;
        Save(_current with { Items = _current.Items.Where(i => i.Id != row.Item.Id).ToList() }, -1);
    }

    private void OnItemSelected(object sender, SelectionChangedEventArgs e)
    {
        var item = (ItemList.SelectedItem as Row)?.Item;
        TitleBox.Text = item?.Title ?? "";
        NoteBox.Text = item?.Note ?? "";
    }

    private void OnSaveText(object sender, RoutedEventArgs e)
    {
        if (_current is null || ItemList.SelectedItem is not Row row) return;
        var index = ItemList.SelectedIndex;
        Save(_current with
        {
            Items = _current.Items.Select(i => i.Id == row.Item.Id
                ? i with { Title = TitleBox.Text.Trim(), Note = NoteBox.Text.Trim() } : i).ToList()
        }, index);
    }

    private int IndexAt(object source)
    {
        var container = ItemsControl.ContainerFromElement(ItemList, (DependencyObject)source);
        return container is null ? -1 : ItemList.ItemContainerGenerator.IndexFromContainer(container);
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        _dragOrigin = e.GetPosition(ItemList);
        _dragIndex = IndexAt(e.OriginalSource);
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragIndex < 0) return;
        if (Math.Abs(e.GetPosition(ItemList).Y - _dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragDrop.DoDragDrop(ItemList, _dragIndex.ToString(), DragDropEffects.Move);
        _dragIndex = -1;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (!int.TryParse(e.Data.GetData(DataFormats.StringFormat) as string, out var from)) return;
        var to = IndexAt(e.OriginalSource);
        Move(from, to < 0 ? (_current?.Items.Count ?? 0) - 1 : to);
    }

    private List<ExportClip> Clips()
    {
        var paths = _library.Videos(_match.Id).ToDictionary(v => v.Id, v => v.Path);
        return _current?.Items.Where(i => paths.ContainsKey(i.VideoId))
            .Select(i => new ExportClip(i, paths[i.VideoId])).ToList() ?? [];
    }

    private void OnPresent(object sender, RoutedEventArgs e)
    {
        var clips = Clips();
        if (clips.Count > 0) new PlayerWindow(clips) { Owner = this }.ShowDialog();
    }

    private void OnReel(object sender, RoutedEventArgs e)
    {
        if (_current is { Items.Count: > 0 }) new ReelWindow(_library, _match, _current) { Owner = this }.ShowDialog();
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var clips = Clips();
        if (clips.Count > 0) new ExportWindow(clips, _current!.Name) { Owner = this }.ShowDialog();
    }
}
