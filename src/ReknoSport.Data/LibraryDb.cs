using Microsoft.EntityFrameworkCore;
using ReknoSport.Domain;

namespace ReknoSport.Data;

internal sealed class EventRecord
{
    public Guid Id { get; set; }
    public Guid MatchId { get; set; }
    public Guid VideoId { get; set; }
    public long StartMs { get; set; }
    public string Json { get; set; } = "";
}

internal sealed class LibraryDb(string path) : DbContext
{
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MatchTemplate> Templates => Set<MatchTemplate>();
    public DbSet<Video> Videos => Set<Video>();
    public DbSet<Period> Periods => Set<Period>();
    public DbSet<LineupEntry> Lineup => Set<LineupEntry>();
    public DbSet<EventRecord> Events => Set<EventRecord>();
    public DbSet<PlaylistRecord> Playlists => Set<PlaylistRecord>();

    public DbSet<VideoEditRecord> VideoEdits => Set<VideoEditRecord>();
    public DbSet<StatRecord> Stats => Set<StatRecord>();

    protected override void OnConfiguring(DbContextOptionsBuilder options) =>
        options.UseSqlite($"Data Source={path};Pooling=False");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Team>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Player>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Player>().HasIndex(x => x.TeamId);
        model.Entity<Match>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<MatchTemplate>().HasKey(x => x.MatchId);
        model.Entity<MatchTemplate>().Property(x => x.MatchId).ValueGeneratedNever();
        model.Entity<Video>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Video>().HasIndex(x => x.MatchId);
        model.Entity<Period>().HasKey(x => new { x.VideoId, x.Number });
        model.Entity<Period>().Property(x => x.Number).ValueGeneratedNever();
        model.Entity<LineupEntry>().HasKey(x => new { x.MatchId, x.PlayerId });
        model.Entity<EventRecord>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<EventRecord>().HasIndex(x => x.MatchId);
        model.Entity<PlaylistRecord>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<VideoEditRecord>().HasKey(x => x.VideoId);
        model.Entity<VideoEditRecord>().Property(x => x.VideoId).ValueGeneratedNever();
        model.Entity<StatRecord>().Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class MatchTemplate
{
    public Guid MatchId { get; set; }
    public string Json { get; set; } = "";
}

internal sealed class VideoEditRecord
{
    public Guid VideoId { get; set; }
    public string Json { get; set; } = "";
}

/// <summary>Statistik impor satu panel; Id = pertandingan dan nama panel.</summary>
internal sealed class StatRecord
{
    public string Id { get; set; } = "";
    public Guid MatchId { get; set; }
    public string Panel { get; set; } = "";
    public string Json { get; set; } = "";

    public static StatRecord For(Guid matchId, string panel, List<StatTable> tables) => new()
    {
        Id = $"{matchId:N}:{panel}", MatchId = matchId, Panel = panel,
        Json = System.Text.Json.JsonSerializer.Serialize(tables)
    };
}

internal sealed class PlaylistRecord
{
    public Guid Id { get; set; }
    public Guid MatchId { get; set; }
    public string Json { get; set; } = "";
}
