using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>
/// Timeline bergaya editor video: penggaris, strip gambar, satu baris per kode.
/// Playhead bisa diseret, klip bisa digeser dan dipotong dari ujungnya (PRD TAG-06).
/// </summary>
public sealed class TimelineView : FrameworkElement
{
    public const double LabelWidth = 130;
    private const double Ruler = 24;
    private const double Strip = 44;
    private const double RowHeight = 28;
    private const double Grip = 9;
    private const double SnapPixels = 8;

    private static readonly Brush Panel = Solid(0x1C, 0x1F, 0x23);
    private static readonly Brush Lane = Solid(0x22, 0x26, 0x2B);
    private static readonly Brush Edge = Solid(0x3A, 0x40, 0x48);
    private static readonly Brush Muted = Solid(0x99, 0xA1, 0xAC);
    private static readonly Brush Accent = Solid(0xFF, 0xC5, 0x3D);
    private static readonly Brush Ink = Solid(0x14, 0x16, 0x19);

    private IReadOnlyList<MatchEvent> _events = [];
    private List<string> _rows = [];
    private Dictionary<string, Brush> _colors = [];
    private IReadOnlyList<Period> _periods = [];
    private IReadOnlyList<(long Ms, ImageSource Image)> _thumbnails = [];
    private long _durationMs = 1;
    private long _positionMs;
    private Guid? _selected;
    private double _offset;
    private double _viewport = double.PositiveInfinity;

    private bool _scrubbing;
    private MatchEvent? _drag;
    private ClipDragMode _mode;
    private (long Start, long End) _preview;
    private double _origin;
    private bool _moved;
    private long _anchorMs;

    public event Action<Guid>? Selected;
    public event Action<long>? SeekRequested;
    /// <summary>Menyeret mulai; pemutaran sebaiknya dijeda.</summary>
    public event Action? DragStarted;
    public event Action<Guid, long, long>? Adjusted;
    /// <summary>Faktor zoom dan posisi kursor (Ctrl+scroll).</summary>
    public event Action<double, double>? ZoomRequested;
    /// <summary>Klip yang diminta dihapus lewat klik kanan.</summary>
    public event Action<IReadOnlyCollection<Guid>>? DeleteRequested;
    /// <summary>Kode dari panel samping dijatuhkan pada waktu tertentu.</summary>
    public event Action<string, long>? CodeDropped;

    /// <summary>Format data seret-lepas untuk nama kode.</summary>
    public const string CodeFormat = "ReknoSport.Code";
    public const string PlayerFormat = "ReknoSport.Player";

    private Dictionary<Guid, int> _numbers = [];
    public IEnumerable<Player> Players
    {
        set { _numbers = value.ToDictionary(p => p.Id, p => p.Number); InvalidateVisual(); }
    }

    private (string Code, long Ms)? _ghost;
    private double? _hover;

    private VideoEdit _edit = new();
    private Span? _piece;
    private long? _freeze;

    /// <summary>Strip video diklik (bukan penggaris): dipakai untuk memilih bagian video.</summary>
    public event Action<long>? VideoClicked;
    public event Action<long>? FreezeClicked;
    public event Action<Guid>? CopyRequested;
    public event Action<long>? PasteRequested;
    public event Action<Guid>? NoteRequested;
    public event Action<long>? SplitRequested;
    public event Action<Guid, long>? SplitClipRequested;
    /// <summary>Catatan momen pada waktu itu; Id terisi bila mengubah yang sudah ada.</summary>
    public event Action<long, Guid?>? MomentNoteRequested;
    public event Action<Guid>? MomentNoteRemoved;
    /// <summary>Pemain dijatuhkan ke sebuah klip.</summary>
    public event Action<Guid, Guid>? PlayerDropped;
    public event Action<long, long>? FreezeRequested;
    public event Action<long>? RemovePieceRequested;
    public event Action<long>? RestorePieceRequested;

    public event Action<long>? ZoomClicked;
    public event Action<Guid>? VoiceClicked;

    public bool CanPaste { get; set; }

    public VideoEdit Edit
    {
        set { _edit = value; InvalidateVisual(); }
    }

    /// <summary>Bagian video dan frame beku yang sedang dipilih.</summary>
    public void SelectVideo(Span? piece, long? freeze)
    {
        (_piece, _freeze) = (piece, freeze);
        InvalidateVisual();
    }

    public TimelineView() => AllowDrop = true;

    private static Brush Solid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public IReadOnlyList<Period> Periods
    {
        set { _periods = value; InvalidateVisual(); }
    }

    public IReadOnlyList<(long Ms, ImageSource Image)> Thumbnails
    {
        set { _thumbnails = value; InvalidateVisual(); }
    }

    public void Show(IReadOnlyList<MatchEvent> events, IReadOnlyList<CodeButton> codes, long durationMs, Guid? selected)
    {
        _events = events;
        _rows = codes.Select(c => c.Name).Where(n => events.Any(e => e.Code == n))
            .Union(events.Select(e => e.Code)).ToList();
        _colors = codes.ToDictionary(c => c.Name, c => (Brush)new BrushConverter().ConvertFromString(c.Color)!);
        _durationMs = Math.Max(1, durationMs);
        _selected = selected;
        _drag = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void Select(Guid? id)
    {
        _selected = id;
        InvalidateVisual();
    }

    public long PositionMs
    {
        get => _positionMs;
        set
        {
            // Saat diseret, posisi mengikuti kursor, bukan pemutar.
            if (_scrubbing || _positionMs == value) return;
            _positionMs = value;
            InvalidateVisual();
        }
    }

    public bool IsDragging => _scrubbing || _drag is not null;

    /// <summary>Bagian yang sedang terlihat di ScrollViewer.</summary>
    public void SetViewport(double offset, double width)
    {
        (_offset, _viewport) = (offset, width);
        InvalidateVisual();
    }

    // Sumbu timeline memakai waktu sesudah bagian terhapus dibuang, seperti di editor video.
    public double XOf(long ms) => LabelWidth + _edit.ToTimeline(ms) * Scale;

    protected override Size MeasureOverride(Size availableSize) =>
        new(0, Ruler + Strip + Math.Max(1, _rows.Count) * RowHeight + 6);

    private long ShownMs => Math.Max(1, _edit.ToTimeline(_durationMs));
    private double Scale => Math.Max(1, ActualWidth - LabelWidth - 12) / ShownMs;
    private long ShownAt(double x) => (long)Math.Clamp((x - LabelWidth) / Scale, 0, ShownMs);
    private long Ms(double x) => Math.Min(_durationMs, _edit.FromTimeline(ShownAt(x)));

    private Rect Bounds(string code, long startMs, long endMs) =>
        new(XOf(startMs), Ruler + Strip + _rows.IndexOf(code) * RowHeight + 3,
            Math.Max(4, XOf(endMs) - XOf(startMs)), RowHeight - 6);

    protected override void OnRender(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string value, double size, Brush brush, string font = "Segoe UI") =>
            new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(font), size, brush, dpi);

        dc.DrawRectangle(Panel, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var left = _offset;
        var right = Math.Min(ActualWidth, _offset + _viewport);

        for (var i = 0; i < _rows.Count; i++)
            dc.DrawRectangle(Lane, null,
                new Rect(LabelWidth, Ruler + Strip + i * RowHeight + 1, Math.Max(0, ActualWidth - LabelWidth), RowHeight - 2));

        DrawStrip(dc, left, right);

        // Jarak angka menyesuaikan zoom; garis kecil di antaranya.
        var steps = new long[] { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800 };
        var step = steps.FirstOrDefault(s => s * 1000 * Scale >= 70, 3600) * 1000;
        var minor = step / 5.0;
        for (var i = (long)(ShownAt(left) / minor); i * minor <= ShownAt(right); i++)
        {
            var x = LabelWidth + i * minor * Scale;
            var major = i % 5 == 0;
            dc.DrawRectangle(Edge, null, new Rect(x, Ruler - (major ? 9 : 4), 1, major ? 9 : 4));
            if (!major) continue;
            var seconds = i * step / 5 / 1000;
            dc.DrawText(Text($"{seconds / 60:00}:{seconds % 60:00}", 11, Muted, "Bahnschrift"), new Point(x + 4, 2));
        }
        foreach (var period in _periods.Where(p => p.KickoffVideoMs <= _durationMs))
            dc.DrawLine(new Pen(Muted, 1) { DashStyle = DashStyles.Dash },
                new Point(XOf(period.KickoffVideoMs), 0), new Point(XOf(period.KickoffVideoMs), ActualHeight));

        foreach (var e in _events)
        {
            var (start, end) = _drag?.Id == e.Id ? _preview : (e.StartMs, e.EndMs);
            var bounds = Bounds(e.Code, start, end);
            // Klip di bagian video yang sudah dihapus tidak digambar.
            if (_edit.IsGone(start, end) || bounds.Right < left || bounds.Left > right) continue;
            dc.DrawRoundedRectangle(_colors.GetValueOrDefault(e.Code, Brushes.Gray), null, bounds, 4, 4);
            if (bounds.Width > 70)
            {
                var who = string.Join(" ", e.PlayerIds.Where(_numbers.ContainsKey).Select(id => $"#{_numbers[id]}"));
                var label = Text($"{who} {e.Code} {(end - start) / 1000.0:0.0}s".TrimStart(), 11, Brushes.White);
                label.MaxTextWidth = bounds.Width - 2 * Grip;
                label.MaxLineCount = 1;
                label.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(label, new Point(bounds.Left + Grip + 1, bounds.Top + 3));
            }
            // Lipatan di pojok: klip punya catatan.
            if (e.Note.Length > 0)
            {
                var fold = new StreamGeometry();
                using (var path = fold.Open())
                {
                    path.BeginFigure(new Point(bounds.Right - 9, bounds.Top), true, true);
                    path.PolyLineTo([new(bounds.Right, bounds.Top), new(bounds.Right, bounds.Top + 9)], true, true);
                }
                dc.DrawGeometry(Brushes.White, new Pen(Ink, 0.75), fold);
            }
            // Penanda momen yang bergambar.
            foreach (var scene in e.Drawings.Where(s => s.TimeMs >= start && s.TimeMs <= end && _edit.RemovedAt(s.TimeMs) is null))
            {
                var x = XOf(scene.TimeMs);
                var y = bounds.Bottom - 1;
                var diamond = new StreamGeometry();
                using (var path = diamond.Open())
                {
                    path.BeginFigure(new Point(x, y - 5), true, true);
                    path.PolyLineTo([new(x + 5, y), new(x, y + 5), new(x - 5, y)], true, true);
                }
                dc.DrawGeometry(Brushes.White, new Pen(Ink, 1), diamond);
            }
            if (e.Id != _selected) continue;

            // Bingkai dan pegangan potong pada klip terpilih.
            dc.DrawRoundedRectangle(null, new Pen(Accent, 2), bounds, 4, 4);
            foreach (var x in new[] { bounds.Left - Grip + 2, bounds.Right - 2 })
            {
                var handle = new Rect(x, bounds.Top - 1, Grip, bounds.Height + 2);
                dc.DrawRoundedRectangle(Accent, null, handle, 3, 3);
                dc.DrawRectangle(Ink, null, new Rect(handle.Left + Grip / 2 - 0.75, handle.Top + 6, 1.5, handle.Height - 12));
            }
        }

        DrawEdit(dc, Text, left, right);

        if (_ghost is { } ghost)
        {
            var x = XOf(ghost.Ms);
            dc.DrawRectangle(Accent, null, new Rect(x - 1, 0, 2, ActualHeight));
            var label = Text($"{ghost.Code}  {ghost.Ms / 60000:00}:{ghost.Ms / 1000 % 60:00}", 12, Ink);
            var tag = new Rect(x + 4, Ruler + 8, label.Width + 16, 24);
            // Di ujung kanan, label pindah ke kiri garis.
            if (tag.Right > right) tag.X = x - tag.Width - 4;
            dc.DrawRoundedRectangle(Accent, null, tag, 4, 4);
            dc.DrawText(label, new Point(tag.X + 8, tag.Y + 3));
        }

        // Garis bantu mengikuti kursor, seperti di editor video.
        if (_hover is { } hover && !IsDragging && _ghost is null)
        {
            dc.DrawRectangle(Muted, null, new Rect(hover - 0.5, Ruler, 1, Math.Max(0, ActualHeight - Ruler)));
            var at = Text(Clock(ShownAt(hover)), 11, Muted, "Bahnschrift");
            dc.DrawRectangle(Ink, null, new Rect(hover + 3, Ruler + Strip - 4, at.Width + 6, at.Height));
            dc.DrawText(at, new Point(hover + 6, Ruler + Strip - 4));
        }

        var head = XOf(Math.Min(_positionMs, _durationMs));
        dc.DrawRectangle(Brushes.White, null, new Rect(head - 1, 8, 2, Math.Max(0, ActualHeight - 8)));
        var time = Text(Clock(_edit.ToTimeline(_positionMs)), 11, Ink, "Bahnschrift");
        // Di ujung kiri, label tidak boleh tertutup kolom nama jalur.
        var flag = new Rect(Math.Max(_offset + LabelWidth, head - time.Width / 2 - 5), 0, time.Width + 10, 17);
        dc.DrawRoundedRectangle(Accent, null, flag, 4, 4);
        dc.DrawText(time, new Point(flag.Left + 5, 2));

        dc.DrawRectangle(Panel, null, new Rect(_offset, 0, LabelWidth, ActualHeight));
        dc.DrawText(Text("Video", 12, Muted), new Point(_offset + 10, Ruler + Strip / 2 - 8));
        for (var i = 0; i < _rows.Count; i++)
        {
            var y = Ruler + Strip + i * RowHeight;
            dc.DrawRoundedRectangle(_colors.GetValueOrDefault(_rows[i], Brushes.Gray), null,
                new Rect(_offset + 10, y + 9, 4, RowHeight - 18), 2, 2);
            var name = Text(_rows[i], 12, Brushes.White);
            name.MaxTextWidth = LabelWidth - 26;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(name, new Point(_offset + 20, y + 6));
        }
    }

    private static string Clock(long ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms / 100 % 10}";

    private bool NearPlayhead(Point point) => Math.Abs(point.X - XOf(Math.Min(_positionMs, _durationMs))) <= 5;

    // Pegangan potong klip terpilih lebih penting daripada garis yang menumpuk di atasnya.
    private bool GrabsPlayhead(Point point) =>
        NearPlayhead(point) && !(point.Y >= Ruler + Strip && HitClip(point) is { } hit &&
                                 hit.Event.Id == _selected && hit.Mode != ClipDragMode.Move);

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = null;
        InvalidateVisual();
    }

    private void DrawStrip(DrawingContext dc, double left, double right)
    {
        var strip = new Rect(LabelWidth, Ruler + 2, Math.Max(0, XOf(_durationMs) - LabelWidth), Strip - 6);
        dc.DrawRoundedRectangle(Lane, null, strip, 4, 4);
        if (_thumbnails.Count == 0) return;
        var width = strip.Height * 16 / 9;
        dc.PushClip(new RectangleGeometry(strip));
        var first = Math.Max(0, (int)((left - strip.Left) / width));
        for (var x = strip.Left + first * width; x < Math.Min(strip.Right, right); x += width)
        {
            var ms = Ms(x + width / 2);
            var nearest = _thumbnails.MinBy(t => Math.Abs(t.Ms - ms));
            dc.DrawImage(nearest.Image, new Rect(x, strip.Top, width - 1, strip.Height));
        }
        dc.Pop();
    }

    private static readonly Brush Cut = new SolidColorBrush(Color.FromArgb(0xC8, 0x14, 0x16, 0x19));
    private static readonly Brush Danger = Solid(0xE5, 0x48, 0x4D);
    private static readonly Brush Frozen = Solid(0x4C, 0xC3, 0xFF);

    private void DrawEdit(
        DrawingContext dc, Func<string, double, Brush, string, FormattedText> text, double left, double right)
    {
        var (top, height) = (Ruler + 2.0, Strip - 6);
        // Bagian terhapus tidak memakan tempat; garis merah menandai sambungannya.
        foreach (var removed in _edit.Removed)
            dc.DrawRectangle(Danger, null, new Rect(XOf(removed.StartMs) - 1, top - 2, 2, height + 4));
        foreach (var speed in _edit.Speeds)
        {
            if (_edit.IsGone(speed.StartMs, speed.EndMs)) continue;
            var area = new Rect(XOf(speed.StartMs), top, Math.Max(1, XOf(speed.EndMs) - XOf(speed.StartMs)), 4);
            dc.DrawRectangle(Slow, null, area);
            dc.DrawRectangle(Slow, null, new Rect(area.Left + 2, top + 4, 34, 15));
            dc.DrawText(text($"{speed.Factor:0.##}x", 10, Ink, "Segoe UI"), new Point(area.Left + 5, top + 4));
        }
        foreach (var key in _edit.Zooms.Where(k => _edit.RemovedAt(k.AtMs) is null))
        {
            var x = XOf(key.AtMs);
            var y = top + height / 2 + 1;
            var diamond = new StreamGeometry();
            using (var path = diamond.Open())
            {
                path.BeginFigure(new Point(x, y - 6), true, true);
                path.PolyLineTo([new(x + 6, y), new(x, y + 6), new(x - 6, y)], true, true);
            }
            dc.DrawGeometry(key.Scale > 1 ? Accent : Brushes.White, new Pen(Ink, 1), diamond);
        }
        foreach (var voice in _edit.Voiceovers.Where(v => _edit.RemovedAt(v.AtMs) is null))
        {
            var badge = VoiceBadge(voice);
            dc.DrawRoundedRectangle(Voice, null, badge, 3, 3);
            dc.DrawText(text($"Suara {voice.LengthMs / 1000}s", 10, Ink, "Segoe UI"), new Point(badge.Left + 4, badge.Top));
        }
        // Sambungan bekas potongan terhapus tetap bergaris merah.
        foreach (var split in _edit.Splits.Where(c => _edit.RemovedAt(c) is null && _edit.Removed.All(r => r.EndMs != c)))
            dc.DrawRectangle(Brushes.White, new Pen(Ink, 1), new Rect(XOf(split) - 1.5, top - 1, 3, height + 2));
        if (_piece is { } piece && !_edit.IsGone(piece.StartMs, piece.EndMs))
            dc.DrawRoundedRectangle(null, new Pen(Accent, 2),
                new Rect(XOf(piece.StartMs), top, Math.Max(2, XOf(piece.EndMs) - XOf(piece.StartMs)), height), 3, 3);
        // Bendera kecil untuk catatan momen.
        foreach (var note in _edit.Notes.Where(n => _edit.RemovedAt(n.AtMs) is null))
        {
            var x = XOf(note.AtMs);
            dc.DrawRectangle(Brushes.White, null, new Rect(x - 1, top, 2, 16));
            dc.DrawRectangle(Accent, new Pen(Ink, 0.75), new Rect(x + 1, top, 11, 9));
        }
        foreach (var freeze in _edit.Freezes.Where(f => _edit.RemovedAt(f.AtMs) is null))
        {
            var x = XOf(freeze.AtMs);
            if (x < left - 60 || x > right + 60) continue;
            var badge = FreezeBadge(freeze);
            dc.DrawRectangle(Frozen, null, new Rect(x - 1, top, 2, height));
            dc.DrawRoundedRectangle(Frozen, freeze.AtMs == _freeze ? new Pen(Brushes.White, 2) : null, badge, 4, 4);
            dc.DrawText(text($"Beku {freeze.DurationMs / 1000}s", 11, Ink, "Segoe UI"),
                new Point(badge.Left + 5, badge.Top + 2));
        }
    }

    private static readonly Brush Slow = Solid(0xC9, 0x9B, 0xFF);
    private static readonly Brush Voice = Solid(0x6E, 0xE7, 0xA8);

    private Rect VoiceBadge(Voiceover voice) => new(XOf(voice.AtMs), Ruler + Strip - 18, 58, 14);

    private Rect FreezeBadge(Freeze freeze) => new(XOf(freeze.AtMs), Ruler + Strip / 2 - 6, 54, 19);

    private Freeze? HitFreeze(Point point) => _edit.Freezes.LastOrDefault(f =>
        _edit.RemovedAt(f.AtMs) is null && FreezeBadge(f).Contains(point));

    private MomentNote? HitNote(Point point) => _edit.Notes.LastOrDefault(n =>
        _edit.RemovedAt(n.AtMs) is null && point.Y >= Ruler + 2 && point.Y <= Ruler + 18 &&
        point.X >= XOf(n.AtMs) - 3 && point.X <= XOf(n.AtMs) + 13);

    // Klip teratas yang kena; klip terpilih menang dan pegangannya ikut dihitung.
    private (MatchEvent Event, ClipDragMode Mode)? HitClip(Point point)
    {
        foreach (var e in _events.Reverse().OrderByDescending(x => x.Id == _selected))
        {
            if (_edit.IsGone(e.StartMs, e.EndMs)) continue;
            var bounds = Bounds(e.Code, e.StartMs, e.EndMs);
            var reach = e.Id == _selected ? Grip : 2;
            if (point.Y < bounds.Top - 2 || point.Y > bounds.Bottom + 2
                || point.X < bounds.Left - reach || point.X > bounds.Right + reach) continue;
            // Klip sempit: tengahnya tetap bisa digeser.
            var inside = Math.Min(Grip, bounds.Width / 3);
            var mode = point.X <= bounds.Left + (bounds.Width < 3 * Grip && e.Id == _selected ? 0 : inside) ? ClipDragMode.Start
                : point.X >= bounds.Right - (bounds.Width < 3 * Grip && e.Id == _selected ? 0 : inside) ? ClipDragMode.End
                : ClipDragMode.Move;
            return (e, mode);
        }
        return null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var point = e.GetPosition(this);
        if (point.X < _offset + LabelWidth) return;
        if (HitFreeze(point) is { } freeze)
        {
            SeekRequested?.Invoke(freeze.AtMs);
            FreezeClicked?.Invoke(freeze.AtMs);
            return;
        }
        if (HitNote(point) is { } flag)
        {
            SeekRequested?.Invoke(flag.AtMs);
            return;
        }
        if (_edit.Voiceovers.LastOrDefault(v => _edit.RemovedAt(v.AtMs) is null && VoiceBadge(v).Contains(point)) is { } voice)
        {
            SeekRequested?.Invoke(voice.AtMs);
            VoiceClicked?.Invoke(voice.Id);
            return;
        }
        if (Math.Abs(point.Y - (Ruler + 2 + (Strip - 6) / 2 + 1)) <= 8 &&
            _edit.Zooms.FirstOrDefault(k => _edit.RemovedAt(k.AtMs) is null && Math.Abs(point.X - XOf(k.AtMs)) <= 7) is { } key)
        {
            SeekRequested?.Invoke(key.AtMs);
            ZoomClicked?.Invoke(key.AtMs);
            return;
        }
        var hit = point.Y >= Ruler + Strip && !GrabsPlayhead(point) ? HitClip(point) : null;
        if (hit is null)
        {
            if (point.Y >= Ruler && point.Y < Ruler + Strip) VideoClicked?.Invoke(Ms(point.X));
            DragStarted?.Invoke();
            _scrubbing = true;
            CaptureMouse();
            Scrub(point.X);
            return;
        }

        var (clip, mode) = hit.Value;
        _selected = clip.Id;
        Selected?.Invoke(clip.Id);
        if (e.ClickCount == 2)
        {
            SeekRequested?.Invoke(clip.StartMs);
            return;
        }
        // Daftar bisa disusun ulang saat memilih; ambil data terbaru.
        _drag = _events.FirstOrDefault(x => x.Id == clip.Id) ?? clip;
        (_mode, _preview, _origin, _moved) = (mode, (_drag.StartMs, _drag.EndMs), point.X, false);
        // Posisi saat klik; playhead ikut berpindah selama menyeret.
        _anchorMs = _positionMs;
        CaptureMouse();
        InvalidateVisual();
    }

    private void Scrub(double x)
    {
        _positionMs = Ms(x);
        SeekRequested?.Invoke(_positionMs);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        double? hover = point.X > _offset + LabelWidth && point.X <= XOf(_durationMs) ? point.X : null;
        if (hover != _hover)
        {
            _hover = hover;
            InvalidateVisual();
        }
        if (_scrubbing) Scrub(point.X);
        else if (_drag is { } clip)
        {
            if (!_moved && Math.Abs(point.X - _origin) < 3) return;
            if (!_moved) DragStarted?.Invoke();
            _moved = true;
            var snaps = _events.Where(x => x.Id != clip.Id).SelectMany(x => new[] { x.StartMs, x.EndMs })
                .Append(_anchorMs).ToList();
            // Jarak seret diukur di timeline, lalu diubah ke waktu video asli.
            var edge = _mode == ClipDragMode.End ? clip.EndMs : clip.StartMs;
            var moved = _edit.FromTimeline(Math.Max(0, _edit.ToTimeline(edge) + (long)((point.X - _origin) / Scale)));
            _preview = ClipDrag.Apply(clip.StartMs, clip.EndMs, _mode, moved - edge,
                _durationMs, snaps, (long)(SnapPixels / Scale));
            // Pratinjau frame di ujung yang sedang diubah.
            SeekRequested?.Invoke(_mode == ClipDragMode.End ? _preview.End : _preview.Start);
            InvalidateVisual();
        }
        else
        {
            // Catatan klip muncul saat kursor di atasnya.
            var note = point.Y >= Ruler + Strip ? HitClip(point)?.Event.Note : HitNote(point)?.Text;
            var tip = string.IsNullOrEmpty(note) ? null : note;
            if (!Equals(ToolTip, tip)) ToolTip = tip;
            var mode = point.Y >= Ruler + Strip && point.X > _offset + LabelWidth ? HitClip(point)?.Mode : null;
            if (point.X > _offset + LabelWidth && GrabsPlayhead(point))
            {
                Cursor = Cursors.SizeWE;
                return;
            }
            Cursor = mode switch
            {
                ClipDragMode.Move => Cursors.Hand,
                null => Cursors.Arrow,
                _ => Cursors.SizeWE
            };
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    // Satu jalur penyelesaian, juga saat capture diambil (Alt+Tab, dialog).
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _scrubbing = false;
        if (_drag is not { } clip) return;
        _drag = null;
        var (start, end) = _preview;
        if (_moved && (start, end) != (clip.StartMs, clip.EndMs))
            Adjusted?.Invoke(clip.Id, start - clip.StartMs, end - clip.EndMs);
        else InvalidateVisual();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (IsDragging) return;
        e.Handled = true;
        var menu = BuildMenu(e.GetPosition(this));
        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    internal ContextMenu BuildMenu(Point point)
    {
        var menu = new ContextMenu { PlacementTarget = this };
        MenuItem Add(ItemsControl parent, string header, Action action, string gesture = "")
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture };
            item.Click += (_, _) => action();
            parent.Items.Add(item);
            return item;
        }

        var onLabel = point.X < _offset + LabelWidth;
        var clip = !onLabel && point.Y >= Ruler + Strip ? HitClip(point)?.Event : null;
        var row = (int)Math.Floor((point.Y - Ruler - Strip) / RowHeight);
        var code = clip?.Code ?? (row >= 0 && row < _rows.Count ? _rows[row] : null);
        var ms = Ms(Math.Max(point.X, _offset + LabelWidth));

        if (clip is not null)
        {
            _selected = clip.Id;
            Selected?.Invoke(clip.Id);
            InvalidateVisual();
            Add(menu, "Salin", () => CopyRequested?.Invoke(clip.Id), "Ctrl+C");
            if (ms > clip.StartMs && ms < clip.EndMs)
                Add(menu, "Potong klip di sini", () => SplitClipRequested?.Invoke(clip.Id, ms));
        }
        if (!onLabel)
            Add(menu, "Tempel di sini", () => PasteRequested?.Invoke(ms), "Ctrl+V").IsEnabled = CanPaste;
        if (clip is not null)
        {
            Add(menu, clip.Note.Length > 0 ? "Ubah catatan…" : "Tambah catatan…", () => NoteRequested?.Invoke(clip.Id));
            menu.Items.Add(new Separator());
            Add(menu, "Hapus klip ini", () => DeleteRequested?.Invoke([clip.Id]), "Delete");
        }
        if (code is not null)
        {
            var ids = _events.Where(x => x.Code == code).Select(x => x.Id).ToList();
            Add(menu, $"Hapus semua klip {code} ({ids.Count})", () => DeleteRequested?.Invoke(ids));
        }
        if (onLabel || clip is not null) return menu;

        // Area kosong atau strip video: perintah potong dan beku.
        menu.Items.Add(new Separator());
        Add(menu, "Potong video di sini", () => SplitRequested?.Invoke(ms), "Ctrl+B");
        var hold = new MenuItem { Header = "Bekukan di sini" };
        menu.Items.Add(hold);
        foreach (var seconds in new[] { 2, 3, 5, 10, 15, 30 })
            Add(hold, $"{seconds} detik", () => FreezeRequested?.Invoke(ms, seconds * 1000L));
        // Klik dekat garis merah: kembalikan potongan yang dihapus di situ.
        if (_edit.Removed.FirstOrDefault(r => Math.Abs(point.X - XOf(r.StartMs)) <= 8) is { } seam)
            Add(menu, "Kembalikan bagian yang dihapus", () => RestorePieceRequested?.Invoke(seam.StartMs));
        if (_edit.Splits.Count > 0)
            Add(menu, "Hapus bagian video ini", () => RemovePieceRequested?.Invoke(ms), "Delete");
        menu.Items.Add(new Separator());
        if (HitNote(point) is { } flag)
        {
            Add(menu, "Ubah catatan momen…", () => MomentNoteRequested?.Invoke(flag.AtMs, flag.Id));
            Add(menu, "Hapus catatan momen", () => MomentNoteRemoved?.Invoke(flag.Id));
        }
        else Add(menu, "Tambah catatan momen…", () => MomentNoteRequested?.Invoke(ms, null));
        return menu;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(PlayerFormat) is Guid)
        {
            e.Effects = HitClip(e.GetPosition(this)) is null ? DragDropEffects.None : DragDropEffects.Link;
            return;
        }
        if (e.Data.GetData(CodeFormat) is not string code)
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = DragDropEffects.Copy;
        _ghost = (code, DropTime(e.GetPosition(this).X));
        InvalidateVisual();
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        _ghost = null;
        InvalidateVisual();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        e.Handled = true;
        _ghost = null;
        InvalidateVisual();
        if (e.Data.GetData(PlayerFormat) is Guid player && HitClip(e.GetPosition(this)) is { } hit)
            PlayerDropped?.Invoke(hit.Event.Id, player);
        if (e.Data.GetData(CodeFormat) is string code) CodeDropped?.Invoke(code, DropTime(e.GetPosition(this).X));
    }

    // Menempel ke playhead bila dekat.
    private long DropTime(double x) =>
        Math.Abs(x - XOf(_positionMs)) <= SnapPixels ? _positionMs : Ms(Math.Max(x, _offset + LabelWidth));

    internal void PreviewDrop(string code, long ms)
    {
        _ghost = (code, ms);
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        ZoomRequested?.Invoke(e.Delta > 0 ? 1.25 : 0.8, e.GetPosition(this).X);
        e.Handled = true;
    }
}
