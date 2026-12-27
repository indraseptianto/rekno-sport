namespace ReknoSport.Domain;

/// <summary>
/// Aturan tagging (PRD COD-02, COD-03, COD-04, TAG-05). Tidak bergantung pada UI maupun video.
/// </summary>
public sealed class TaggingSession
{
    private const int HistoryLimit = 100;

    private readonly List<(CodeButton Code, long StartMs, string Team)> _open = [];
    private readonly LinkedList<List<MatchEvent>> _undo = new();
    private readonly Stack<List<MatchEvent>> _redo = new();
    private List<MatchEvent> _events;

    public TaggingSession(IEnumerable<MatchEvent>? events = null) =>
        _events = events?.OrderBy(e => e.StartMs).ToList() ?? [];

    public IReadOnlyList<MatchEvent> Events => _events;
    public IReadOnlyList<string> Recording => _open.Select(o => o.Code.Name).ToList();

    /// <summary>Durasi video; dipakai untuk memotong klip di ujung video.</summary>
    public long DurationMs { get; set; } = long.MaxValue;

    public void Press(CodeButton code, long nowMs, string team = "")
    {
        if (code.Mode == CodeMode.Instant)
        {
            Commit([Create(code.Name, nowMs - code.LeadMs, nowMs + code.LagMs, team)]);
            return;
        }

        var index = _open.FindIndex(o => o.Code.Name == code.Name);
        if (index >= 0)
        {
            Close([_open[index]], nowMs);
            return;
        }

        if (code.ExclusiveGroup is not null)
            Close(_open.Where(o => o.Code.ExclusiveGroup == code.ExclusiveGroup).ToList(), nowMs);

        _open.Add((code, Math.Max(0, nowMs - code.LeadMs), team));
    }

    public void StopAll(long nowMs) => Close(_open.ToList(), nowMs);

    /// <summary>Membatalkan rekaman kontinu yang paling baru dimulai.</summary>
    public void CancelLastRecording()
    {
        if (_open.Count > 0) _open.RemoveAt(_open.Count - 1);
    }

    public void Delete(Guid id)
    {
        if (_events.All(e => e.Id != id)) return;
        Apply(_events.Where(e => e.Id != id).ToList());
    }

    /// <summary>Menambah label, atau mengganti label lain dalam grup yang sama.</summary>
    public void SetLabel(Guid id, EventLabel label)
    {
        if (_events.All(e => e.Id != id)) return;
        Apply(_events.Select(e => e.Id != id ? e : e with
        {
            Labels = [.. e.Labels.Where(l => l.Group != label.Group), label]
        }).ToList());
    }

    public bool Undo()
    {
        if (_undo.Last is null) return false;
        _redo.Push(_events);
        _events = _undo.Last.Value;
        _undo.RemoveLast();
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out var next)) return false;
        _undo.AddLast(_events);
        _events = next;
        return true;
    }

    private void Close(List<(CodeButton Code, long StartMs, string Team)> items, long nowMs)
    {
        var created = new List<MatchEvent>();
        foreach (var item in items)
        {
            _open.Remove(item);
            var end = Math.Min(DurationMs, nowMs + item.Code.LagMs);
            // Video dimundurkan sebelum titik mulai: rekaman dibuang.
            if (end > item.StartMs)
                created.Add(Create(item.Code.Name, item.StartMs, end, item.Team));
        }
        if (created.Count > 0) Commit(created);
    }

    private MatchEvent Create(string code, long startMs, long endMs, string team) => new()
    {
        Id = Guid.NewGuid(),
        Code = code,
        StartMs = Math.Max(0, startMs),
        EndMs = Math.Min(DurationMs, endMs),
        Team = team
    };

    private void Commit(List<MatchEvent> created) =>
        Apply(_events.Concat(created).OrderBy(e => e.StartMs).ToList());

    private void Apply(List<MatchEvent> next)
    {
        _undo.AddLast(_events);
        if (_undo.Count > HistoryLimit) _undo.RemoveFirst();
        _redo.Clear();
        _events = next;
    }
}
