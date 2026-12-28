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
    private const string White = "#FFFFFF", Yellow = "#FFC53D", Red = "#EF4444", Blue = "#3B82F6",
        Green = "#22C55E", Black = "#111111";

    private static readonly (string Group, (ShapeKind Kind, string Name, string Color, string Hint)[] Tools)[] Groups =
    [
        ("Pemain",
        [
            (ShapeKind.Disc, "Cakram", White, "Klik di kaki pemain, seret untuk memperbesar."),
            (ShapeKind.Highlight, "Cincin", White, "Klik di kaki pemain, seret untuk memperbesar."),
            (ShapeKind.Beam, "Sorot cahaya", Red, "Klik di kaki pemain, seret untuk melebarkan."),
            (ShapeKind.Spotlight, "Spotlight", White, "Seret kotak di sekitar pemain; sisanya digelapkan."),
            (ShapeKind.Glow, "Sorot kaki", Green, "Klik di kaki pemain (mis. lawan), seret untuk melebarkan."),
            (ShapeKind.Lens, "Lensa", White, "Klik yang mau diperbesar, seret untuk ukuran.")
        ]),
        ("Antar pemain",
        [
            (ShapeKind.Formation, "Formasi", Blue, "Klik di kaki tiap pemain, klik kanan untuk selesai. Warna hitam untuk garis gelap."),
            (ShapeKind.ZoneSolid, "Zona warna", Yellow, "Klik di kaki pemain di tiap sudut, klik kanan untuk selesai."),
            (ShapeKind.ZoneStripes, "Zona arsir", White, "Klik di kaki pemain di tiap sudut, klik kanan untuk selesai."),
            (ShapeKind.Unit, "Zona pemain", Red, "Klik di kaki 3 pemain atau lebih, klik kanan untuk selesai.")
        ]),
        ("Gerak",
        [
            (ShapeKind.BlockArrow, "Panah tebal", Red, "Seret dari asal ke tujuan."),
            (ShapeKind.Run, "Lari", Yellow, "Seret arah lari pemain (putus-putus)."),
            (ShapeKind.Arrow, "Panah", White, "Seret dari asal ke tujuan."),
            (ShapeKind.Line, "Garis", White, "Seret untuk menarik garis.")
        ]),
        ("Tulisan",
        [
            (ShapeKind.GroundText, "Teks lapangan", White, "Tulis di Isi teks, lalu seret garis alas tulisan di rumput."),
            (ShapeKind.Caption, "Keterangan", White, "Tulis di Isi teks, lalu klik di bagian bawah gambar."),
            (ShapeKind.Tag, "Label nama", White, "Tulis nama di Isi teks, lalu klik di atas kepala pemain."),
            (ShapeKind.Text, "Teks", White, "Tulis isi teks, lalu klik di gambar.")
        ]),
        ("Bebas",
        [
            (ShapeKind.Free, "Coret", Yellow, "Seret untuk mencoret."),
            (ShapeKind.Circle, "Lingkaran", Yellow, "Seret dari sudut ke sudut."),
            (ShapeKind.Area, "Area", Yellow, "Klik tiap sudut, klik kanan untuk selesai.")
        ])
    ];

    private static readonly string[] Colors = [White, Yellow, Red, Blue, Green, Black];
    private static readonly int[] FollowSeconds = [0, 3, 5, 8, 12];

    private readonly Scene _scene;

    /// <summary>Terisi bila disimpan. Tanpa bentuk berarti gambar dihapus.</summary>
    public Scene? Result { get; private set; }

    public DrawWindow(BitmapSource frame, Scene scene)
    {
        _scene = scene;
        InitializeComponent();
        Canvas.Frame = frame;
        Canvas.Load(scene.Shapes);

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

        var select = Tool("Pilih & seret");
        select.Width = 228;
        select.Checked += (_, _) =>
        {
            Canvas.Finish();
            Canvas.Selecting = true;
            HintText.Text = "Seret cincin atau garis untuk memindah. Delete menghapus.";
        };
        ToolPanel.Children.Add(select);

        var buttons = new Dictionary<ShapeKind, RadioButton>();
        foreach (var (group, tools) in Groups)
        {
            ToolPanel.Children.Add(new TextBlock
            {
                Text = group, Style = (Style)FindResource("MutedText"), Margin = new Thickness(2, 10, 0, 4)
            });
            var panel = new WrapPanel();
            foreach (var (kind, name, color, hint) in tools)
            {
                var button = Tool(name);
                button.Checked += (_, _) =>
                {
                    Canvas.Finish();
                    Canvas.Selecting = false;
                    Canvas.Deselect();
                    Canvas.Tool = kind;
                    PickColor(color);
                    HintText.Text = hint;
                };
                buttons[kind] = button;
                panel.Children.Add(button);
            }
            ToolPanel.Children.Add(panel);
        }
        AddPitchTools(buttons, scene.Pitch);
        PickColor(White);
        // Gambar yang sudah ada langsung bisa diseret; yang baru mulai dari cakram pemain.
        if (scene.Shapes.Count > 0) select.IsChecked = true;
        else buttons[ShapeKind.Disc].IsChecked = true;

        SizeBox.ItemsSource = new[] { "Tipis", "Sedang", "Tebal" };
        SizeBox.SelectedIndex = 1;
        var seconds = new[] { 1, 2, 3, 5, 8, 10 };
        FreezeBox.ItemsSource = seconds;
        FreezeBox.SelectedItem = seconds.OrderBy(s => Math.Abs(s * 1000 - scene.FreezeMs)).First();

        // Gambar baru langsung dianimasikan, di belakang pemain, dan mengikuti 5 detik.
        var fresh = scene.Shapes.Count == 0;
        FollowBox.ItemsSource = FollowSeconds.Select(s => s == 0 ? "Tidak" : $"{s} dtk").ToList();
        FollowBox.SelectedIndex = fresh
            ? 2
            : Array.IndexOf(FollowSeconds, FollowSeconds.OrderBy(s => Math.Abs(s * 1000 - scene.FollowMs)).First());
        TrailBox.IsChecked = scene.Trail;
        SpeedBox.IsChecked = scene.ShowSpeed;
        BehindBox.IsChecked = fresh || scene.BehindPlayers;
        AnimateBox.IsChecked = fresh || scene.Animate;
    }

    private void AddPitchTools(Dictionary<ShapeKind, RadioButton> buttons, PitchCalibration? current)
    {
        Canvas.Pitch = current;
        Canvas.Message += message => HintText.Text = message;
        SpeedBox.IsEnabled = current is not null;

        ToolPanel.Children.Add(new TextBlock
        {
            Text = "Lapangan", Style = (Style)FindResource("MutedText"), Margin = new Thickness(2, 10, 0, 4)
        });
        var reference = new ComboBox
        {
            Width = 228, Margin = new Thickness(0, 0, 0, 4),
            ItemsSource = PitchCalibration.References.Select(r => r.Name).ToList()
        };
        var found = PitchCalibration.References.ToList().FindIndex(r => r.Width == current?.Width);
        reference.SelectedIndex = Math.Max(0, found);
        void UseReference()
        {
            var chosen = PitchCalibration.References[Math.Max(0, reference.SelectedIndex)];
            Canvas.Reference = (chosen.Width, chosen.Depth);
        }
        UseReference();
        reference.SelectionChanged += (_, _) =>
        {
            UseReference();
            if (Canvas.Calibrating) Canvas.StartCalibration();
        };
        ToolPanel.Children.Add(reference);

        var panel = new WrapPanel();
        var calibrate = Tool("Kalibrasi");
        calibrate.Checked += (_, _) =>
        {
            Canvas.Selecting = false;
            Canvas.Deselect();
            Canvas.StartCalibration();
        };
        calibrate.Unchecked += (_, _) =>
        {
            Canvas.StopCalibration();
            SpeedBox.IsEnabled = Canvas.Pitch is not null;
        };
        panel.Children.Add(calibrate);

        var clear = new Button { Content = "Hapus kalibrasi", Width = 112, Margin = new Thickness(0, 0, 4, 4) };
        clear.Click += (_, _) =>
        {
            Canvas.Pitch = null;
            SpeedBox.IsEnabled = false;
            SpeedBox.IsChecked = false;
            if (Canvas.Calibrating) Canvas.StartCalibration();
            else Canvas.InvalidateVisual();
        };
        panel.Children.Add(clear);

        foreach (var (kind, name, color, hint) in new[]
        {
            (ShapeKind.Offside, "Garis offside", Yellow, "Klik di kaki pemain belakang (perlu kalibrasi)."),
            (ShapeKind.Distance, "Jarak", White, "Seret dari satu pemain ke pemain lain (perlu kalibrasi).")
        })
        {
            var button = Tool(name);
            button.Checked += (_, _) =>
            {
                Canvas.Finish();
                Canvas.Selecting = false;
                Canvas.Deselect();
                Canvas.Tool = kind;
                PickColor(color);
                HintText.Text = Canvas.Pitch is null ? "Kalibrasi lapangan dulu." : hint;
            };
            buttons[kind] = button;
            panel.Children.Add(button);
        }
        ToolPanel.Children.Add(panel);
    }

    private RadioButton Tool(string name) => new()
    {
        Content = name, Style = (Style)FindResource("Segment"), GroupName = "tool",
        Width = 112, Margin = new Thickness(0, 0, 4, 4)
    };

    private void OnBehindChanged(object sender, RoutedEventArgs e)
    {
        Canvas.BehindPlayers = BehindBox.IsChecked == true;
        Canvas.InvalidateVisual();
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
            DrawingRenderer.SavePng(DrawingRenderer.Compose(
                Canvas.Frame!, Canvas.Shapes, Canvas.BehindPlayers, 1, Canvas.Pitch), dialog.FileName);
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"PNG gagal disimpan: {ex.Message}");
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Canvas.Finish();
        Result = _scene with
        {
            Shapes = [.. Canvas.Shapes], FreezeMs = (int)FreezeBox.SelectedItem * 1000L,
            FollowMs = FollowSeconds[Math.Max(0, FollowBox.SelectedIndex)] * 1000L, Trail = TrailBox.IsChecked == true,
            BehindPlayers = Canvas.BehindPlayers, Animate = AnimateBox.IsChecked == true,
            Pitch = Canvas.Pitch, ShowSpeed = Canvas.Pitch is not null && SpeedBox.IsChecked == true,
            Tracks = [], Camera = []
        };
        // Bentuk dan lamanya tidak berubah: hasil pelacakan (termasuk koreksi manual) tetap dipakai.
        if (Result.FollowMs == _scene.FollowMs && Result.Shapes.SequenceEqual(_scene.Shapes))
            Result = Result with { Tracks = _scene.Tracks, Camera = _scene.Camera };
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
