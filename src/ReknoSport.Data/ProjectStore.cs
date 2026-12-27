using System.Text.Json;
using ReknoSport.Domain;

namespace ReknoSport.Data;

/// <summary>
/// Satu file JSON per video, ditulis ulang setiap perubahan lewat file sementara
/// agar file lama tidak rusak bila aplikasi mati di tengah penulisan.
/// Sementara, sebelum pindah ke SQLite.
/// </summary>
public sealed class ProjectStore
{
    private sealed record ProjectData(int Version, List<MatchEvent> Events, List<Period> Periods);

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;
    private ProjectData _data;

    public ProjectStore(string path)
    {
        _path = path;
        _data = File.Exists(path)
            ? JsonSerializer.Deserialize<ProjectData>(File.ReadAllText(path), Options)
              ?? throw new InvalidDataException("File proyek kosong.")
            : new ProjectData(1, [], []);
    }

    public List<MatchEvent> LoadEvents() => [.. _data.Events];

    public List<Period> LoadPeriods() => [.. _data.Periods];

    public void SaveEvents(IReadOnlyList<MatchEvent> events) => Write(_data with { Events = [.. events] });

    public void SetPeriod(Period period) => Write(_data with
    {
        Periods = [.. _data.Periods.Where(p => p.Number != period.Number).Append(period).OrderBy(p => p.Number)]
    });

    private void Write(ProjectData next)
    {
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(next, Options));
        File.Move(temp, _path, overwrite: true);
        _data = next;
    }
}
