using System.IO;
using System.Windows;
using Match = ReknoSport.Domain.Match;
using System.Windows.Controls;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Interop;

namespace ReknoSport.App;

public partial class TeamsWindow : Window
{
    private readonly Library _library;

    public TeamsWindow(Library library)
    {
        _library = library;
        InitializeComponent();
        TeamList.ItemsSource = library.Teams();
        TeamList.SelectedIndex = 0;
    }

    private Team? SelectedTeam => TeamList.SelectedItem as Team;

    private void RefreshPlayers() =>
        PlayerGrid.ItemsSource = SelectedTeam is { } team ? _library.Players(team.Id) : null;

    private void OnTeamSelected(object sender, SelectionChangedEventArgs e) => RefreshPlayers();

    private void OnPlayerSelected(object sender, SelectionChangedEventArgs e)
    {
        var player = PlayerGrid.SelectedItem as Player;
        NumberBox.Text = player?.Number.ToString() ?? "";
        NameBox.Text = player?.Name ?? "";
        PositionBox.Text = player?.Position ?? "";
    }

    private void OnAddTeam(object sender, RoutedEventArgs e)
    {
        if (TeamNameBox.Text.Trim().Length == 0) return;
        var team = _library.GetOrAddTeam(TeamNameBox.Text);
        TeamNameBox.Text = "";
        var teams = _library.Teams();
        TeamList.ItemsSource = teams;
        TeamList.SelectedItem = teams.First(t => t.Id == team.Id);
    }

    private void OnLogo(object sender, RoutedEventArgs e)
    {
        if (SelectedTeam is not { } team) return;
        var dialog = new OpenFileDialog { Filter = "Gambar|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != true) return;
        _library.SaveTeam(team with { LogoPath = dialog.FileName });
        var teams = _library.Teams();
        TeamList.ItemsSource = teams;
        TeamList.SelectedItem = teams.First(t => t.Id == team.Id);
    }

    private void OnSavePlayer(object sender, RoutedEventArgs e)
    {
        if (SelectedTeam is not { } team) return;
        if (!int.TryParse(NumberBox.Text, out var number) || NameBox.Text.Trim().Length == 0)
        {
            Ui.Error(this, "Isi nomor dan nama pemain.");
            return;
        }
        var selected = PlayerGrid.SelectedItem as Player;
        _library.SavePlayer(new Player
        {
            Id = selected?.Id ?? Guid.NewGuid(),
            TeamId = team.Id,
            Number = number,
            Name = NameBox.Text.Trim(),
            Position = PositionBox.Text.Trim()
        });
        RefreshPlayers();
        OnPlayerSelected(this, null!);
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (SelectedTeam is not { } team) return;
        var dialog = new OpenFileDialog { Filter = "CSV|*.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _library.ImportPlayers(team.Id, PlayerCsv.Parse(File.ReadAllText(dialog.FileName), team.Id));
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Impor gagal: {ex.Message}");
        }
        RefreshPlayers();
    }
}
