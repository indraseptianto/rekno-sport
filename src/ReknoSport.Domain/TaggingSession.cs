namespace ReknoSport.Domain;

/// <summary>Editan video yang harus dipasang lagi setelah Urungkan atau Ulangi.</summary>
public sealed record EditChange(Guid VideoId, VideoEdit Edit);

/// <summary>
/// Aturan tagging (PRD COD-02, COD-03, COD-04, TAG-05). Tidak bergantung pada UI maupun video.
/// </summary>
public sealed class TaggingSession
{
    private const int HistoryLimit = 100;
    /// <summary>Perubahan beruntun dengan kunci sama (menyeret slider) dianggap satu langkah.</summary>
    private const long MergeMs = 1_500;

    // Tag dan editan video berbagi satu riwayat, sehingga Urungkan mengikuti urutan kerja.
    private abstract record Step;
    private sealed record EventStep(List<MatchEvent> Events) : Step;
    private sealed record EditStep(Guid VideoId, VideoEdit Before, VideoEdit After, string? Key, long At) : Step;

    private readonly List<(CodeButton Code, long StartMs, string Team, IReadOnlyList<Guid> Players)> _open = [];
    private readonly LinkedList<Step> _undo = new();
    private readonly Stack<Step> _redo = new();
    private List<MatchEvent> _events;

    public TaggingSession(IEnumerable<MatchEvent>? events = null) =>
        _events = events?.OrderBy(e => e.StartMs).ToList() ?? [];

    public IReadOnlyList<MatchEvent> Events => _events;
    public IReadOnlyList<string> Recording => _open.Select(o => o.Code.Name).ToList();

    /// <summary>Video yang sedang ditag. Hentikan rekaman sebelum menggantinya.</summary>
    public Guid VideoId { get; set; }

    /// <summary>Durasi video; dipakai untuk memotong klip di ujung video.</summary>
    public long DurationMs { get; set; } = long.MaxValue;

    /// <summary>
    /// Menekan tombol kode. Pemain yang dipilih lebih dulu ikut tertaut; hasilnya true bila mereka terpakai
    /// (tag dibuat atau rekaman dimulai), false bila penekanan ini hanya menghentikan rekaman.
    /// </summary>
    public bool Press(CodeButton code, long nowMs, string team = "", IReadOnlyList<Guid>? players = null)
    {
        IReadOnlyList<Guid> tagged = players is null ? [] : [.. players];
        if (code.Mode == CodeMode.Instant)
        {
            Commit([Create(code.Name, nowMs - code.LeadMs, nowMs + code.LagMs, team) with { PlayerIds = [.. tagged] }]);
            return true;
        }

        var index = _open.FindIndex(o => o.Code.Name == code.Name);
        if (index >= 0)
        {
            Close([_open[index]], nowMs);
            return false;
        }

        if (code.ExclusiveGroup is not null)
            Close(_open.Where(o => o.Code.ExclusiveGroup == code.ExclusiveGroup).ToList(), nowMs);

        _open.Add((code, Math.Max(0, nowMs - code.LeadMs), team, tagged));
        return true;
    }

    /// <summary>Klip yang diseret ke timeline: mulai tepat di titik jatuhnya.</summary>
    public Guid Insert(CodeButton code, long startMs, string team = "", IReadOnlyList<Guid>? players = null)
    {
        // Kode kontinu tidak punya panjang tetap; beri 10 detik, bisa dipotong dari ujungnya.
        var length = code.Mode == CodeMode.Instant ? code.LeadMs + code.LagMs : 10_000;
        if (length <= 0) length = 10_000;
        var start = Math.Max(0, Math.Min(startMs, DurationMs - length));
        Commit([Create(code.Name, start, start + length, team) with { PlayerIds = [.. players ?? []] }]);
        return LastCreatedId!.Value;
    }

    /// <summary>
    /// Menempel salinan event di waktu lain. Label, catatan, pemain, dan lokasi ikut; gambar hanya
    /// ikut bila waktunya sama persis, karena menempel pada frame tertentu.
    /// </summary>
    public Guid Paste(MatchEvent source, long startMs)
    {
        var length = source.EndMs - source.StartMs;
        var start = Math.Max(0, Math.Min(startMs, DurationMs - length));
        var same = source.VideoId == VideoId && start == source.StartMs;
        Commit([source with
        {
            Id = Guid.NewGuid(),
            VideoId = VideoId,
            StartMs = start,
            EndMs = Math.Min(DurationMs, start + length),
            Drawings = same ? [.. source.Drawings.Select(s => s with { Id = Guid.NewGuid() })] : []
        }]);
        return LastCreatedId!.Value;
    }

    /// <summary>
    /// Memotong klip menjadi dua di waktu tertentu (satu langkah Urungkan). False bila titiknya
    /// terlalu dekat ujung klip.
    /// </summary>
    public bool Split(Guid id, long atMs)
    {
        const long minimum = 200;
        var e = _events.FirstOrDefault(x => x.Id == id);
        if (e is null || atMs - e.StartMs < minimum || e.EndMs - atMs < minimum) return false;
        var first = e with { EndMs = atMs, Drawings = [.. e.Drawings.Where(s => s.TimeMs < atMs)] };
        var second = e with
        {
            Id = Guid.NewGuid(), StartMs = atMs, Drawings = [.. e.Drawings.Where(s => s.TimeMs >= atMs)]
        };
        Apply(_events.Select(x => x.Id == id ? first : x).Append(second).OrderBy(x => x.StartMs).ToList());
        return true;
    }

    /// <summary>Menambah event hasil impor; satu langkah Urungkan.</summary>
    public void Add(IReadOnlyList<MatchEvent> events)
    {
        if (events.Count > 0) Commit([.. events]);
    }

    public void StopAll(long nowMs) => Close(_open.ToList(), nowMs);

    /// <summary>Membatalkan rekaman kontinu yang paling baru dimulai.</summary>
    public void CancelLastRecording()
    {
        if (_open.Count > 0) _open.RemoveAt(_open.Count - 1);
    }

    /// <summary>Event yang terakhir dibuat (bukan yang paling akhir di timeline).</summary>
    public Guid? LastCreatedId { get; private set; }

    public void ChangeCode(Guid id, string code) => Update(id, e => e with { Code = code });

    public void SetNote(Guid id, string note) => Update(id, e => e with { Note = note.Trim() });

    public void SetTeam(Guid id, string team) => Update(id, e => e with { Team = team });

    public void ToggleFavorite(Guid id) => Update(id, e => e with { IsFavorite = !e.IsFavorite });

    /// <summary>Menekan nilai yang sama sekali lagi menghapusnya.</summary>
    public void ToggleRating(Guid id, Rating rating) =>
        Update(id, e => e with { Rating = e.Rating == rating ? Rating.None : rating });

    public void AdjustTimes(Guid id, long startDeltaMs, long endDeltaMs) => Update(id, e =>
    {
        var start = Math.Max(0, e.StartMs + startDeltaMs);
        var end = Math.Min(DurationMs, e.EndMs + endDeltaMs);
        return start < end ? e with { StartMs = start, EndMs = end } : e;
    });

    public void TogglePlayer(Guid id, Guid playerId) => Update(id, e => e with
    {
        PlayerIds = e.PlayerIds.Contains(playerId)
            ? [.. e.PlayerIds.Where(p => p != playerId)]
            : [.. e.PlayerIds, playerId]
    });

    /// <summary>Titik pertama lokasi, titik kedua tujuan umpan; titik ketiga memulai ulang.</summary>
    public void AddPoint(Guid id, PitchPoint point) => Update(id, e =>
    {
        var p = new PitchPoint(Math.Clamp(point.X, 0, 1), Math.Clamp(point.Y, 0, 1));
        return e.Location is null || e.EndLocation is not null
            ? e with { Location = p, EndLocation = null }
            : e with { EndLocation = p };
    });

    /// <summary>Titik di bidang gawang; null menghapusnya.</summary>
    public void SetGoalPoint(Guid id, PitchPoint? point) =>
        Update(id, e => e with { GoalPoint = point is null ? null : GoalMouth.Clamp(point) });

    /// <summary>Tambah gambar, atau ganti yang ID-nya sama. Gambar tanpa bentuk dihapus.</summary>
    public void SetScene(Guid id, Scene scene) => Update(id, e => e with
    {
        Drawings = [.. e.Drawings.Where(s => s.Id != scene.Id)
            .Concat(scene.Shapes.Count > 0 ? [scene] : [])
            .OrderBy(s => s.TimeMs)]
    });

    public void RemoveScene(Guid id, Guid sceneId) =>
        Update(id, e => e.Drawings.Any(s => s.Id == sceneId)
            ? e with { Drawings = [.. e.Drawings.Where(s => s.Id != sceneId)] }
            : e);

    public void ClearPoints(Guid id) => Update(id, e => e with { Location = null, EndLocation = null });

    /// <summary>
    /// Geser massal (PRD TAG-07). Ditolak seluruhnya bila ada event yang keluar dari batas video.
    /// </summary>
    public bool ShiftAll(long deltaMs)
    {
        // Hanya event milik video yang sedang dibuka.
        var target = _events.Where(e => e.VideoId == VideoId).ToList();
        if (target.Count == 0 || deltaMs == 0) return false;
        if (target.Any(e => e.StartMs + deltaMs < 0 || e.EndMs + deltaMs > DurationMs)) return false;
        Apply(_events
            .Select(e => e.VideoId != VideoId ? e : e with { StartMs = e.StartMs + deltaMs, EndMs = e.EndMs + deltaMs })
            .OrderBy(e => e.StartMs).ToList());
        return true;
    }

    public void Delete(Guid id)
    {
        if (_events.All(e => e.Id != id)) return;
        Apply(_events.Where(e => e.Id != id).ToList());
    }

    /// <summary>Hapus banyak event sekaligus; satu langkah Urungkan.</summary>
    public void Delete(IReadOnlyCollection<Guid> ids)
    {
        if (!_events.Any(e => ids.Contains(e.Id))) return;
        Apply(_events.Where(e => !ids.Contains(e.Id)).ToList());
    }

    /// <summary>Menambah label, atau mengganti label lain dalam grup yang sama.</summary>
    public void SetLabel(Guid id, EventLabel label) => Update(id, e =>
        e.Labels.Contains(label)
            ? e
            : e with { Labels = [.. e.Labels.Where(l => l.Group != label.Group), label] });

    private void Update(Guid id, Func<MatchEvent, MatchEvent> change)
    {
        var index = _events.FindIndex(e => e.Id == id);
        if (index < 0) return;
        var changed = change(_events[index]);
        if (changed == _events[index]) return;
        var next = _events.ToList();
        next[index] = changed;
        Apply(next.OrderBy(e => e.StartMs).ToList());
    }

    /// <summary>Terisi bila Urungkan atau Ulangi terakhir mengenai editan video, bukan tag.</summary>
    public EditChange? EditChange { get; private set; }

    public void RecordEdit(Guid videoId, VideoEdit before, VideoEdit after, string? mergeKey = null)
    {
        var now = Environment.TickCount64;
        if (mergeKey is not null && _redo.Count == 0 && _undo.Last?.Value is EditStep last &&
            last.Key == mergeKey && last.VideoId == videoId && now - last.At < MergeMs)
        {
            _undo.Last.Value = last with { After = after, At = now };
            return;
        }
        Push(new EditStep(videoId, before, after, mergeKey, now));
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Last?.Value is not { } step) return false;
        _undo.RemoveLast();
        EditChange = null;
        if (step is EditStep edit)
        {
            _redo.Push(edit with { Key = null });
            EditChange = new(edit.VideoId, edit.Before);
        }
        else
        {
            _redo.Push(new EventStep(_events));
            _events = ((EventStep)step).Events;
        }
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out var step)) return false;
        EditChange = null;
        if (step is EditStep edit)
        {
            Push(edit);
            EditChange = new(edit.VideoId, edit.After);
        }
        else
        {
            Push(new EventStep(_events));
            _events = ((EventStep)step).Events;
        }
        return true;
    }

    private void Push(Step step)
    {
        _undo.AddLast(step);
        if (_undo.Count > HistoryLimit) _undo.RemoveFirst();
    }

    private void Close(List<(CodeButton Code, long StartMs, string Team, IReadOnlyList<Guid> Players)> items, long nowMs)
    {
        var created = new List<MatchEvent>();
        foreach (var item in items)
        {
            _open.Remove(item);
            var end = Math.Min(DurationMs, nowMs + item.Code.LagMs);
            // Video dimundurkan sebelum titik mulai: rekaman dibuang.
            if (end > item.StartMs)
                created.Add(Create(item.Code.Name, item.StartMs, end, item.Team) with { PlayerIds = [.. item.Players] });
        }
        if (created.Count > 0) Commit(created);
    }

    private MatchEvent Create(string code, long startMs, long endMs, string team) => new()
    {
        Id = Guid.NewGuid(),
        Code = code,
        StartMs = Math.Max(0, startMs),
        EndMs = Math.Min(DurationMs, endMs),
        Team = team,
        VideoId = VideoId
    };

    private void Commit(List<MatchEvent> created)
    {
        LastCreatedId = created[^1].Id;
        Apply(_events.Concat(created).OrderBy(e => e.StartMs).ToList());
    }

    private void Apply(List<MatchEvent> next)
    {
        Push(new EventStep(_events));
        _redo.Clear();
        _events = next;
    }
}
