using System.Text.Json;
using System.Text.Json.Serialization;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

public sealed record JsonVideo(Guid Id, string Name);
public sealed record JsonPlayer(Guid Id, int Number, string Name);

/// <summary>Isi file JSON: event apa adanya (termasuk label, catatan, lokasi, dan gambar).</summary>
public sealed record EventFile
{
    public string App { get; init; } = "Rekno Sport";
    public int Version { get; init; } = 1;
    public IReadOnlyList<MatchEvent> Events { get; init; } = [];
    public IReadOnlyList<JsonVideo> Videos { get; init; } = [];
    public IReadOnlyList<JsonPlayer> Players { get; init; } = [];
}

public static class EventJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Build(IEnumerable<MatchEvent> events, IEnumerable<Video> videos, IEnumerable<Player> players)
    {
        var list = events.ToList();
        var used = list.SelectMany(e => e.PlayerIds).ToHashSet();
        return JsonSerializer.Serialize(new EventFile
        {
            Events = list,
            Videos = [.. videos.Select(v => new JsonVideo(v.Id, Path.GetFileName(v.Path)))],
            Players = [.. players.Where(p => used.Contains(p.Id)).Select(p => new JsonPlayer(p.Id, p.Number, p.Name))]
        }, Options);
    }

    public static EventFile Parse(string text)
    {
        var file = JsonSerializer.Deserialize<EventFile>(text.TrimStart('\uFEFF'), Options)
            ?? throw new FormatException("File JSON kosong.");
        if (file.Events is null || file.Events.Any(e => e is null || string.IsNullOrWhiteSpace(e.Code)
                || e.StartMs < 0 || e.EndMs <= e.StartMs))
            throw new FormatException("Ada event tanpa kode atau dengan waktu yang tidak masuk akal.");
        return file;
    }

    /// <summary>
    /// Event siap ditambahkan: ID baru, dipasangkan ke video dengan nama file sama (selain itu ke
    /// <paramref name="current"/>), dan pemain dicocokkan lewat ID atau nomor dan nama.
    /// </summary>
    public static List<MatchEvent> Adopt(
        EventFile file, IReadOnlyList<Video> videos, Guid current, IReadOnlyList<Player> players)
    {
        var videoMap = (file.Videos ?? []).ToDictionary(v => v.Id, v =>
            videos.FirstOrDefault(x => x.Id == v.Id)?.Id
            ?? videos.FirstOrDefault(x => string.Equals(Path.GetFileName(x.Path), v.Name,
                StringComparison.OrdinalIgnoreCase))?.Id
            ?? current);
        var known = players.Select(p => p.Id).ToHashSet();
        var playerMap = (file.Players ?? []).ToDictionary(p => p.Id, p => known.Contains(p.Id)
            ? p.Id
            : players.FirstOrDefault(x => x.Number == p.Number && x.Name == p.Name)?.Id);
        return file.Events.Select(e => e with
        {
            Id = Guid.NewGuid(),
            VideoId = videoMap.GetValueOrDefault(e.VideoId, current),
            Team = e.Team ?? "",
            Note = e.Note ?? "",
            Labels = e.Labels ?? [],
            Drawings = [.. (e.Drawings ?? []).Select(s => s with { Id = Guid.NewGuid() })],
            PlayerIds = [.. (e.PlayerIds ?? [])
                .Select(id => known.Contains(id) ? id : playerMap.GetValueOrDefault(id))
                .OfType<Guid>().Distinct()]
        }).ToList();
    }
}
