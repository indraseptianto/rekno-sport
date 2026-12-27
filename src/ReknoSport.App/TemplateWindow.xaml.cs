using System.Windows;
using System.Windows.Controls;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class TemplateWindow : Window
{
    public sealed class Row
    {
        public string Name { get; set; } = "";
        public string Group { get; set; } = "Lainnya";
        public string Hotkey { get; set; } = "";
        public CodeMode Mode { get; set; }
        public int Lead { get; set; } = 5;
        public int Lag { get; set; } = 5;
        public string Color { get; set; } = "#16A34A";
        public string Exclusive { get; set; } = "";
        public bool Visible { get; set; } = true;
    }

    private readonly List<Row> _rows;

    public IReadOnlyList<CodeButton>? Result { get; private set; }

    public TemplateWindow(IReadOnlyList<CodeButton> codes)
    {
        InitializeComponent();
        ModeColumn.ItemsSource = Enum.GetValues<CodeMode>();
        _rows = codes.Select(c => new Row
        {
            Name = c.Name, Group = c.Group, Hotkey = c.Hotkey.ToString(), Mode = c.Mode,
            Lead = (int)(c.LeadMs / 1000), Lag = (int)(c.LagMs / 1000), Color = c.Color,
            Exclusive = c.ExclusiveGroup ?? "", Visible = c.Visible
        }).ToList();
        Grid.ItemsSource = _rows;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!Grid.CommitEdit(DataGridEditingUnit.Row, true))
        {
            Ui.Error(this, "Lead dan lag harus berupa angka.");
            return;
        }
        try
        {
            var codes = _rows.Select(r => new CodeButton(
                (r.Name ?? "").Trim(), (r.Group ?? "").Trim(),
                r.Hotkey?.Trim() is { Length: 1 } key ? char.ToUpperInvariant(key[0]) : '\0',
                r.Mode, r.Lead * 1000L, r.Lag * 1000L, (r.Color ?? "").Trim(),
                string.IsNullOrWhiteSpace(r.Exclusive) ? null : r.Exclusive.Trim(), r.Visible)).ToList();
            if (codes.Count == 0) throw new FormatException("Template tidak boleh kosong.");
            CodeTemplate.Validate(codes);
            Result = codes;
        }
        catch (FormatException ex)
        {
            Ui.Error(this, ex.Message);
            return;
        }
        DialogResult = true;
    }
}
