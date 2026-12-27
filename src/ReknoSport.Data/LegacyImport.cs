using System.Text.Json;
using ReknoSport.Domain;

namespace ReknoSport.Data;

/// <summary>Membaca file <c>.rekno.json</c> dari versi awal agar tag lama tidak hilang.</summary>
public static class LegacyImport
{
    private sealed record ProjectData(List<MatchEvent>? Events, List<Period>? Periods);

    public static (List<MatchEvent> Events, List<Period> Periods) Read(string path, Guid videoId)
    {
        var data = JsonSerializer.Deserialize<ProjectData>(File.ReadAllText(path))
                   ?? throw new InvalidDataException("File proyek lama kosong.");
        return (
            (data.Events ?? []).Select(e => e with { Id = Guid.NewGuid(), VideoId = videoId }).ToList(),
            (data.Periods ?? []).Select(p => p with { VideoId = videoId }).ToList());
    }
}
