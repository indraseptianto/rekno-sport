using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class DrawWindow : Window
{
    private static readonly (ShapeKind Kind, string Name, string Hint)[] Tools =
    [
        (ShapeKind.Arrow, "Panah", "Seret dari asal ke tujuan."),
        (ShapeKind.Line, "Garis", "Seret untuk menarik garis."),
        (ShapeKind.Free, "Bebas", "Seret untuk mencoret."),
        (ShapeKind.Circle, "Lingkaran", "Seret dari sudut ke sudut."),
        (ShapeKind.Highlight, "Cincin pemain", "Klik di kaki pemain, seret untuk memperbesar."),
        (ShapeKind.Spotlight, "Spotlight", "Seret kotak di sekitar pemain; sisanya digelapkan."),
        (ShapeKind.Area, "Area", "Klik tiap sudut, klik kanan untuk selesai."),
        (ShapeKind.Formation, "Formasi", "Klik di kaki tiap pemain, klik kanan untuk selesai. Garis menghubungkan mereka."),
        (ShapeKind.Lens, "Lensa", "Klik yang mau diperbesar, seret untuk ukuran."),
        (ShapeKind.Tag, "Label nama", "Tulis nama di Isi teks, lalu klik di atas kepala pemain."),
        (ShapeKind.Text, "Teks", "Tulis isi teks, lalu klik di gambar.")
    ];

    private static readonly string[] Colors = ["#FFFFFF", "#FFC53D", "#EF4444", "#3B82F6", "#22C55E"];

    private readonly Scene _scene;

    /// <summary>Terisi bila disimpan. Tanpa bentuk berarti gambar dihapus.</summary>
    public Scene? Result { get; private set; }

    public DrawWindow(BitmapSource frame, Scene scene)
    {
        _scene = scene;
        InitializeComponent();
        Canvas.Frame = frame;
        Canvas.Load(scene.Shapes);

        var select = new RadioButton
        {
            Content = "Pilih & seret", Style = (Style)FindResource("Segment"), GroupName = "tool",
            MinWidth = 100, Margin = new Thickness(0, 0, 10, 4)
        };
        select.Checked += (_, _) =>
        {
            Canvas.Finish();
            Canvas.Selecting = true;
            HintText.Text = "Seret cincin atau garis untuk memindah. Delete menghapus.";
        };
        ToolPanel.Children.Add(select);

        foreach (var (kind, name, hint) in Tools)
        {
            var button = new RadioButton
            {
                Content = name, Style = (Style)FindResource("Segment"), GroupName = "tool",
                MinWidth = 86, Margin = new Thickness(0, 0, 4, 4)
            };
            button.Checked += (_, _) =>
            {
                Canvas.Finish();
                Canvas.Selecting = false;
                Canvas.Deselect();
                Canvas.Tool = kind;
                HintText.Text = hint;
            };
            ToolPanel.Children.Add(button);
        }
        // Gambar yang sudah ada langsung bisa diseret; yang baru mulai dari formasi.
        var start = scene.Shapes.Count > 0 ? 0 : 1 + Array.FindIndex(Tools, t => t.Kind == ShapeKind.Formation);
        ((RadioButton)ToolPanel.Children[start]).IsChecked = true;

        foreach (var color in Colors)
        {
            var button = new Button
            {
                Width = 28, Height = 28, Margin = new Thickness(0, 0, 6, 0), Tag = color,
                Content = new System.Windows.Shapes.Ellipse
                {
                    Width = 16, Height = 16, Fill = (Brush)new BrushConverter().ConvertFromString(color)!
                },
                Padding = new Thickness(0)
            };
            button.Click += (_, _) => PickColor(color);
            ColorPanel.Children.Add(button);
        }
        PickColor(Colors[0]);

        SizeBox.ItemsSource = new[] { "Tipis", "Sedang", "Tebal" };
        SizeBox.SelectedIndex = 1;
        var seconds = new[] { 1, 2, 3, 5, 8, 10 };
        FreezeBox.ItemsSource = seconds;
        FreezeBox.SelectedItem = seconds.OrderBy(s => Math.Abs(s * 1000 - scene.FreezeMs)).First();

        int[] follow = [0, 3, 5, 8, 12];
        FollowBox.ItemsSource = follow.Select(s => s == 0 ? "Tidak" : $"{s} dtk").ToList();
        // Gambar baru langsung mengikuti 5 detik; yang lama memakai pilihannya.
        FollowBox.SelectedIndex = scene.Shapes.Count == 0
            ? 2
            : Array.IndexOf(follow, follow.OrderBy(s => Math.Abs(s * 1000 - scene.FollowMs)).First());
        TrailBox.IsChecked = scene.Trail;
    }

    private void PickColor(string color)
    {
        Canvas.Color = color;
        foreach (Button button in ColorPanel.Children)
        {
            var on = (string)button.Tag == color;
            button.BorderBrush = on ? Brushes.White : Brushes.Transparent;
            button.BorderThickness = new Thickness(on ? 2 : 1);
        }
    }

    private void OnSizeChanged(object sender, SelectionChangedEventArgs e) => Canvas.Thickness = SizeBox.SelectedIndex + 1;

    private void OnLabelChanged(object sender, TextChangedEventArgs e) => Canvas.Label = LabelBox.Text;

    private void OnUndo(object sender, RoutedEventArgs e) => Canvas.Undo();

    private void OnClear(object sender, RoutedEventArgs e) => Canvas.Clear();

    private void OnPng(object sender, RoutedEventArgs e)
    {
        Canvas.Finish();
        var dialog = new SaveFileDialog { Filter = "PNG|*.png", FileName = "gambar.png" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            DrawingRenderer.SavePng(DrawingRenderer.Compose(Canvas.Frame!, Canvas.Shapes), dialog.FileName);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"PNG gagal disimpan: {ex.Message}");
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Canvas.Finish();
        int[] follow = [0, 3, 5, 8, 12];
        Result = _scene with
        {
            Shapes = [.. Canvas.Shapes], FreezeMs = (int)FreezeBox.SelectedItem * 1000L,
            FollowMs = follow[Math.Max(0, FollowBox.SelectedIndex)] * 1000L, Trail = TrailBox.IsChecked == true,
            Tracks = []
        };
        DialogResult = true;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Canvas.Undo();
        else if (e.Key == Key.Enter && !LabelBox.IsKeyboardFocused) Canvas.Finish();
        else if (e.Key == Key.Delete && !LabelBox.IsKeyboardFocused) Canvas.DeleteSelected();
        else return;
        e.Handled = true;
    }
}
