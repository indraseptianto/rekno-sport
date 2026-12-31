using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ReknoSport.Domain;

namespace ReknoSport.Data;

/// <summary>
/// Satu database SQLite berisi tim, pemain, dan semua pertandingan.
/// Setiap operasi memakai koneksi sendiri dan langsung di-commit.
/// </summary>
public sealed class Library
{
    private const int SchemaVersion = 2;
    private readonly string _path;

    // Versi terakhir yang tersimpan, per pertandingan. Event bersifat immutable,
    // sehingga perbedaan referensi berarti event berubah.
    private readonly Dictionary<Guid, Dictionary<Guid, MatchEvent>> _saved = [];

    public Library(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var db = Open();
        var created = db.Database.EnsureCreated();
        if (created)
        {
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 2;");
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        }
        else
        {
            var version = db.Database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version")
                .AsEnumerable().Single();
            if (version == 1)
            {
                UpgradeFrom1(db);
                version = SchemaVersion;
            }
            if (version != SchemaVersion)
                throw new InvalidDataException($"Versi database {version} tidak didukung.");
        }
        // Tabel tambahan; versi aplikasi lama cukup mengabaikannya, jadi nomor skema tidak naik.
        db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"VideoEdits\" (\"VideoId\" TEXT NOT NULL CONSTRAINT \"PK_VideoEdits\" " +
            "PRIMARY KEY, \"Json\" TEXT NOT NULL);");
        db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"Stats\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Stats\" PRIMARY KEY, " +
            "\"MatchId\" TEXT NOT NULL, \"Panel\" TEXT NOT NULL, \"Json\" TEXT NOT NULL);");
    }

    private LibraryDb Open() => new(_path);

    /// <summary>Satu cadangan per hari; hanya <paramref name="keep"/> terbaru yang disimpan.</summary>
    public void Backup(string folder, DateOnly day, int keep = 7)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, $"library-{day:yyyy-MM-dd}.db");
        if (!File.Exists(target))
        {
            var temporary = target + ".tmp";
            using (var source = new SqliteConnection($"Data Source={_path};Pooling=False"))
            using (var copy = new SqliteConnection($"Data Source={temporary};Pooling=False"))
            {
                source.Open();
                copy.Open();
                source.BackupDatabase(copy);
            }
            File.Move(temporary, target);
        }
        foreach (var old in Directory.GetFiles(folder, "library-????-??-??.db").OrderDescending().Skip(keep))
            File.Delete(old);
    }

    private void UpgradeFrom1(LibraryDb db)
    {
        // Cadangan sebelum mengubah skema.
        db.Database.ExecuteSqlRaw("PRAGMA wal_checkpoint(FULL);");
        File.Copy(_path, _path + ".v1.bak", overwrite: true);
        using var transaction = db.Database.BeginTransaction();
        db.Database.ExecuteSqlRaw("ALTER TABLE \"Teams\" ADD COLUMN \"LogoPath\" TEXT NOT NULL DEFAULT '';");
        db.Database.ExecuteSqlRaw(
            "CREATE TABLE \"Playlists\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Playlists\" PRIMARY KEY, " +
            "\"MatchId\" TEXT NOT NULL, \"Json\" TEXT NOT NULL);");
        db.Database.ExecuteSqlRaw("PRAGMA user_version = 2;");
        transaction.Commit();
    }

    // ---- Tim dan pemain ----

    public List<Team> Teams()
    {
        using var db = Open();
        return [.. db.Teams.AsNoTracking().AsEnumerable().OrderBy(t => t.Name)];
    }

    public List<Player> Players(Guid? teamId = null)
    {
        using var db = Open();
        var query = db.Players.AsNoTracking();
        if (teamId is { } id) query = query.Where(p => p.TeamId == id);
        return [.. query.AsEnumerable().OrderBy(p => p.Number).ThenBy(p => p.Name)];
    }

    /// <summary>Mengembalikan tim dengan nama itu; dibuat bila belum ada.</summary>
    public Team GetOrAddTeam(string name)
    {
        name = name.Trim();
        var existing = Teams().FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        var team = new Team { Name = name };
        using var db = Open();
        db.Teams.Add(team);
        db.SaveChanges();
        return team;
    }

    public void SaveTeam(Team team) => Upsert(team, team.Id);

    public void SavePlayer(Player player) => Upsert(player, player.Id);

    /// <summary>Impor satu kali jalan; nomor yang sudah ada di tim diperbarui.</summary>
    public void ImportPlayers(Guid teamId, IEnumerable<Player> players)
    {
        var existing = Players(teamId).GroupBy(p => p.Number).ToDictionary(g => g.Key, g => g.First());
        using var db = Open();
        foreach (var player in players)
        {
            if (existing.TryGetValue(player.Number, out var old))
                db.Players.Update(player with { Id = old.Id, TeamId = teamId });
            else
            {
                var added = player with { TeamId = teamId };
                existing[added.Number] = added;
                db.Players.Add(added);
            }
        }
        db.SaveChanges();
    }

    // ---- Pertandingan ----

    public List<Match> Matches()
    {
        using var db = Open();
        return [.. db.Matches.AsNoTracking().AsEnumerable().OrderByDescending(m => m.Date)];
    }

    public void SaveMatch(Match match)
    {
        Upsert(match, match.Id);
        using var db = Open();
        if (db.Templates.Find(match.Id) is null)
        {
            // Template disalin ke pertandingan saat dibuat.
            db.Templates.Add(new MatchTemplate
            {
                MatchId = match.Id,
                Json = CodeTemplate.Serialize(FootballTemplate.Default)
            });
            db.SaveChanges();
        }
    }

    public IReadOnlyList<CodeButton> LoadTemplate(Guid matchId)
    {
        using var db = Open();
        var row = db.Templates.Find(matchId);
        return row is null ? FootballTemplate.Default : CodeTemplate.Parse(row.Json);
    }

    public void SaveTemplate(Guid matchId, IReadOnlyList<CodeButton> codes)
    {
        CodeTemplate.Validate(codes);
        using var db = Open();
        var row = db.Templates.Find(matchId);
        if (row is null) db.Templates.Add(row = new MatchTemplate { MatchId = matchId });
        row.Json = CodeTemplate.Serialize(codes);
        db.SaveChanges();
    }

    public List<Video> Videos(Guid matchId)
    {
        using var db = Open();
        return [.. db.Videos.AsNoTracking().Where(v => v.MatchId == matchId).AsEnumerable().OrderBy(v => v.Order)];
    }

    public void SaveVideo(Video video) => Upsert(video, video.Id);

    public List<Period> Periods(Guid matchId)
    {
        var ids = Videos(matchId).Select(v => v.Id).ToHashSet();
        using var db = Open();
        return [.. db.Periods.AsNoTracking().AsEnumerable().Where(p => ids.Contains(p.VideoId))];
    }

    /// <summary>Satu kickoff per nomor babak dalam satu pertandingan.</summary>
    public void SetPeriod(Guid matchId, Period period)
    {
        var old = Periods(matchId).Where(p => p.Number == period.Number).ToList();
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        db.Periods.RemoveRange(old);
        db.SaveChanges();
        db.ChangeTracker.Clear();
        db.Periods.Add(period);
        db.SaveChanges();
        transaction.Commit();
    }

    public List<LineupEntry> Lineup(Guid matchId)
    {
        using var db = Open();
        return [.. db.Lineup.AsNoTracking().Where(l => l.MatchId == matchId)];
    }

    public void SaveLineup(Guid matchId, IEnumerable<LineupEntry> entries)
    {
        using var db = Open();
        db.Lineup.RemoveRange(db.Lineup.Where(l => l.MatchId == matchId));
        db.SaveChanges();
        db.ChangeTracker.Clear();
        db.Lineup.AddRange(entries.Select(e => e with { MatchId = matchId }));
        db.SaveChanges();
    }

    public VideoEdit LoadVideoEdit(Guid videoId)
    {
        using var db = Open();
        var row = db.VideoEdits.Find(videoId);
        return row is null ? new VideoEdit() : JsonSerializer.Deserialize<VideoEdit>(row.Json)!;
    }

    public void SaveVideoEdit(Guid videoId, VideoEdit edit) => Upsert(
        new VideoEditRecord { VideoId = videoId, Json = JsonSerializer.Serialize(edit) }, videoId);

    // ---- Statistik impor ----

    /// <summary>Semua statistik impor milik pertandingan, per panel.</summary>
    public Dictionary<string, List<StatTable>> LoadStats(Guid matchId)
    {
        using var db = Open();
        return db.Stats.AsNoTracking().Where(s => s.MatchId == matchId).AsEnumerable()
            .ToDictionary(s => s.Panel, s => JsonSerializer.Deserialize<List<StatTable>>(s.Json)!);
    }

    public void SaveStats(Guid matchId, string panel, List<StatTable> tables)
    {
        var record = StatRecord.For(matchId, panel, tables);
        using var db = Open();
        var existing = db.Stats.Find(record.Id);
        if (existing is null) db.Stats.Add(record);
        else existing.Json = record.Json;
        db.SaveChanges();
    }

    public void DeleteStats(Guid matchId, string panel)
    {
        using var db = Open();
        var id = StatRecord.For(matchId, panel, []).Id;
        db.Stats.RemoveRange(db.Stats.Where(s => s.Id == id));
        db.SaveChanges();
    }

    // ---- Playlist ----

    public List<Playlist> Playlists(Guid matchId)
    {
        using var db = Open();
        return [.. db.Playlists.AsNoTracking().Where(p => p.MatchId == matchId).AsEnumerable()
            .Select(r => JsonSerializer.Deserialize<Playlist>(r.Json)!).OrderBy(p => p.Name)];
    }

    public void SavePlaylist(Playlist playlist) => Upsert(
        new PlaylistRecord { Id = playlist.Id, MatchId = playlist.MatchId, Json = JsonSerializer.Serialize(playlist) },
        playlist.Id);

    public void DeletePlaylist(Guid id)
    {
        using var db = Open();
        db.Playlists.Where(p => p.Id == id).ExecuteDelete();
    }

    // ---- Event ----

    public List<MatchEvent> LoadEvents(Guid matchId)
    {
        using var db = Open();
        var events = db.Events.AsNoTracking().Where(e => e.MatchId == matchId).OrderBy(e => e.StartMs)
            .AsEnumerable().Select(r => JsonSerializer.Deserialize<MatchEvent>(r.Json)!).ToList();
        _saved[matchId] = events.ToDictionary(e => e.Id);
        return events;
    }

    /// <summary>Hanya menulis event yang ditambah, diubah, atau dihapus.</summary>
    public void SaveEvents(Guid matchId, IReadOnlyList<MatchEvent> events)
    {
        if (!_saved.ContainsKey(matchId)) LoadEvents(matchId);
        var saved = _saved[matchId];
        var next = events.ToDictionary(e => e.Id);

        using var db = Open();
        foreach (var e in events)
        {
            var exists = saved.TryGetValue(e.Id, out var old);
            if (exists && ReferenceEquals(old, e)) continue;
            var row = new EventRecord
            {
                Id = e.Id,
                MatchId = matchId,
                VideoId = e.VideoId,
                StartMs = e.StartMs,
                Json = JsonSerializer.Serialize(e)
            };
            if (exists) db.Events.Update(row);
            else db.Events.Add(row);
        }
        foreach (var id in saved.Keys.Where(id => !next.ContainsKey(id)))
            db.Events.Remove(new EventRecord { Id = id });
        db.SaveChanges();
        _saved[matchId] = next;
    }

    /// <summary>Menambah banyak baris baru dalam satu transaksi.</summary>
    internal void AddAll(IEnumerable<object> rows)
    {
        using var db = Open();
        db.AddRange(rows);
        db.SaveChanges();
    }

    private void Upsert<T>(T entity, Guid id) where T : class
    {
        using var db = Open();
        var existing = db.Set<T>().Find(id);
        if (existing is null) db.Add(entity);
        else db.Entry(existing).CurrentValues.SetValues(entity);
        db.SaveChanges();
    }
}
