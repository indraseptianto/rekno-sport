using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Mengubah angka di Matrix dan Ringkasan. Hasilnya disimpan terpisah; tag tidak berubah.</summary>
public partial class StatsWindow
{
    private readonly Dictionary<string, List<StatTable>> _editing = [];
    private readonly Dictionary<string, (Button Edit, Button Save, Button Cancel, Button Row)> _editBars = [];

    internal PassMapPanel Passes { get; private set; } = null!;

    private void BuildEditBar(WrapPanel bar, string panel)
    {
        var others = bar.Children.OfType<UIElement>().ToList();
        Button Make(string text, Action action, bool primary = false)
        {
            var button = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0) };
            if (primary) button.Style = (Style)FindResource("Primary");
            button.Click += (_, _) => action();
            bar.Children.Insert(bar.Children.Count - others.Count, button);
            return button;
        }

        var edit = Make("Edit", () => StartEdit(panel), primary: true);
        var save = Make("Simpan", () => SaveEdit(panel), primary: true);
        var cancel = Make("Batal", () => EndEdit(panel));
        var row = Make("+ Baris", () => AddRow(panel));
        _editBars[panel] = (edit, save, cancel, row);
        ShowEditState(panel);
    }

    private void ShowEditState(string panel)
    {
        var editing = _editing.ContainsKey(panel);
        var (edit, save, cancel, row) = _editBars[panel];
        edit.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        save.Visibility = cancel.Visibility = row.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        var bar = panel == StatPanels.Matrix ? MatrixBar : SummaryBar;
        foreach (var child in bar.Children.OfType<FrameworkElement>())
            if (child != edit && child != save && child != cancel && child != row) child.IsEnabled = !editing;
    }

    internal void StartEdit(string panel)
    {
        var shown = Showing(panel) ? _imported[panel]
            : panel == StatPanels.Matrix ? [StatPanels.FromMatrix(CurrentMatrix())]
            : SummaryTables();
        // Salinan, supaya Batal mengembalikan isi semula.
        _editing[panel] = [.. shown.Select(t => new StatTable(t.Name, [.. t.Headers],
            [.. t.Rows.Select(r => new List<string>(r))]))];
        ShowEditState(panel);
        ShowEditors(panel);
    }

    private IEnumerable<(DataGrid Grid, string Table)> Editors(string panel) => panel == StatPanels.Matrix
        ? [(MatrixEditor, StatPanels.Matrix)]
        : [(CodeGrid, "Kode"), (PlayerGrid, "Pemain")];

    private void ShowEditors(string panel)
    {
        if (panel == StatPanels.Matrix)
        {
            MatrixEditor.Visibility = Visibility.Visible;
            MatrixScroll.Visibility = Visibility.Collapsed;
            ColumnsBox.IsEnabled = false;
        }
        foreach (var (grid, name) in Editors(panel))
        {
            FillTable(grid, _editing[panel].FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            grid.IsReadOnly = false;
            foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
                column.EditingElementStyle = (Style)FindResource("EditBox");
        }
    }

    private void CommitGrids(string panel)
    {
        foreach (var (grid, _) in Editors(panel))
        {
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);
        }
    }

    private void AddRow(string panel)
    {
        CommitGrids(panel);
        var grid = panel != StatPanels.Matrix && PlayerGrid.IsKeyboardFocusWithin ? PlayerGrid
            : Editors(panel).First().Grid;
        if (grid.ItemsSource is not List<List<string>> rows || grid.Columns.Count == 0) return;
        var row = Enumerable.Repeat("", grid.Columns.Count).ToList();
        rows.Add(row);
        grid.Items.Refresh();
        grid.ScrollIntoView(row);
    }

    internal void SaveEdit(string panel)
    {
        CommitGrids(panel);
        List<StatTable> tables;
        try
        {
            tables = StatPanels.Check(panel, _editing[panel]);
        }
        catch (FormatException ex)
        {
            Ui.Error(this, ex.Message);
            return;
        }
        _library.SaveStats(_match.Id, panel, tables);
        _imported[panel] = tables;
        EndEdit(panel);
        ShowImported(panel, true);
        InfoText.Text = "Perubahan disimpan. Tag tidak berubah.";
    }

    private void EndEdit(string panel)
    {
        foreach (var (grid, _) in Editors(panel))
        {
            grid.CancelEdit();
            grid.IsReadOnly = true;
        }
        _editing.Remove(panel);
        if (panel == StatPanels.Matrix)
        {
            MatrixEditor.Visibility = Visibility.Collapsed;
            MatrixScroll.Visibility = Visibility.Visible;
        }
        ShowEditState(panel);
        if (panel == StatPanels.Matrix) BuildMatrix();
        else ShowSummary();
    }
}
