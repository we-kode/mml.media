using Media.DBContext.Extensions;
using Media.DBContext.Models;
using Microsoft.EntityFrameworkCore;

namespace Media.DBContext
{
  public class ApplicationDBContext(DbContextOptions<ApplicationDBContext> options) : DbContext(options)
  {
    public DbSet<Setting> Settings { get; set; } = null!;
    public DbSet<Record> Records { get; set; } = null!;
    public DbSet<Livestream> Livestreams { get; set; } = null!;
    public DbSet<Notification> Notifications { get; set; } = null!;
    public DbSet<Artist> Artists { get; set; } = null!;
    public DbSet<Genre> Genres { get; set; } = null!;
    public DbSet<Album> Albums { get; set; } = null!;
    public DbSet<Cover> Covers { get; set; } = null!;
    public DbSet<Group> Groups { get; set; } = null!;
    public DbSet<Language> Languages { get; set; } = null!;
    public DbSet<SeedRecord> SeedRecords { get; set; } = null!;
    public DbSet<FederationPeer> FederationPeers { get; set; } = null!;
    public DbSet<FederationRule> FederationRules { get; set; } = null!;
    public DbSet<FederationRecordLink> FederationRecordLinks { get; set; } = null!;
    public DbSet<FederationAuditEntry> FederationAuditLog { get; set; } = null!;
    public DbSet<FederationJob> FederationJobs { get; set; } = null!;
    public DbSet<FederationInvitation> FederationInvitations { get; set; } = null!;
    public DbSet<FederationExclusion> FederationExclusions { get; set; } = null!;
    public DbSet<ShareRule> ShareRules { get; set; } = null!;
    public DbSet<ShareLink> ShareLinks { get; set; } = null!;
    public DbSet<ShareQuery> ShareQueries { get; set; } = null!;
    public DbSet<FavoriteList> FavoriteLists { get; set; } = null!;
    public DbSet<FavoriteEntry> FavoriteEntries { get; set; } = null!;
    public DbSet<FavoriteState> FavoriteStates { get; set; } = null!;
    public DbSet<ClientSetting> ClientSettings { get; set; } = null!;
    public DbSet<StatsRecordDaily> StatsRecordDaily { get; set; } = null!;
    public DbSet<StatsLivestreamDaily> StatsLivestreamDaily { get; set; } = null!;
    public DbSet<StatsLivestreamHourly> StatsLivestreamHourly { get; set; } = null!;
    public DbSet<StatsHourly> StatsHourly { get; set; } = null!;
    public DbSet<StatsDaily> StatsDaily { get; set; } = null!;
    public DbSet<StatsRecordYearly> StatsRecordYearly { get; set; } = null!;
    public DbSet<StatsLivestreamYearly> StatsLivestreamYearly { get; set; } = null!;
    public DbSet<StatsHeatmapYearly> StatsHeatmapYearly { get; set; } = null!;
    public DbSet<StatsMonthYearly> StatsMonthYearly { get; set; } = null!;
    public DbSet<RecordTranscript> RecordTranscripts { get; set; } = null!;
    public DbSet<RecordPeaks> RecordPeaks { get; set; } = null!;
    public DbSet<RecordBackup> RecordBackups { get; set; } = null!;
    public DbSet<AiJob> AiJobs { get; set; } = null!;
    public DbSet<AiPromptTemplate> AiPromptTemplates { get; set; } = null!;
    public DbSet<AiGenreSetting> AiGenreSettings { get; set; } = null!;

    /// <summary>
    /// Returns the MD5 hash of the value. It can only be used in queries.
    /// </summary>
    /// <param name="value">The value.</param>
    public static string Md5(string value) => throw new System.NotSupportedException();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
      modelBuilder.HasDefaultSchema("public");
      base.OnModelCreating(modelBuilder);
      modelBuilder.HasDbFunction(() => Md5(default!)).HasName("md5").IsBuiltIn();

      foreach (var entity in modelBuilder.Model.GetEntityTypes())
      {
        var currentTableName = modelBuilder.Entity(entity.Name).Metadata.GetTableName();
        if (currentTableName!.Contains('<'))
        {
          currentTableName = currentTableName.Split('<')[0];
        }
        modelBuilder.Entity(entity.Name).ToTable(currentTableName.ToUnderscoreCase());
      }

      modelBuilder
       .Entity<Group>()
       .HasMany(g => g.Records)
       .WithMany(rec => rec.Groups)
       .UsingEntity(e => e.ToTable("groups_records"));

      modelBuilder
       .Entity<Group>()
       .HasMany(g => g.Livestreams)
       .WithMany(l => l.Groups)
       .UsingEntity(e => e.ToTable("groups_livestreams"));

      modelBuilder
       .Entity<Notification>()
       .HasMany(n => n.Groups)
       .WithMany()
       .UsingEntity(e => e.ToTable("groups_notifications"));

      modelBuilder
       .Entity<Notification>()
       .HasIndex(n => n.ValidTo);

      modelBuilder
       .Entity<ShareRule>()
       .HasMany(r => r.Groups)
       .WithMany()
       .UsingEntity(e => e.ToTable("share_rules_groups"));

      modelBuilder
       .Entity<ShareRule>()
       .HasMany(r => r.Genres)
       .WithMany()
       .UsingEntity(e => e.ToTable("share_rules_genres"));

      modelBuilder
       .Entity<ShareRule>()
       .HasMany(r => r.Albums)
       .WithMany()
       .UsingEntity(e => e.ToTable("share_rules_albums"));

      modelBuilder
       .Entity<ShareRule>()
       .HasMany(r => r.Artists)
       .WithMany()
       .UsingEntity(e => e.ToTable("share_rules_artists"));

      modelBuilder
       .Entity<Cover>()
       .HasIndex(c => c.FileName)
       .IsUnique();

      modelBuilder
       .Entity<Cover>()
       .HasMany(c => c.Genres)
       .WithMany()
       .UsingEntity("covers_genres", e => e.HasOne(typeof(Genre)).WithMany().HasForeignKey("genres_genre_id"), e => e.HasOne(typeof(Cover)).WithMany().HasForeignKey("cover_id"));

      modelBuilder
       .Entity<Cover>()
       .HasMany(c => c.Artists)
       .WithMany()
       .UsingEntity("covers_artists", e => e.HasOne(typeof(Artist)).WithMany().HasForeignKey("artists_artist_id"), e => e.HasOne(typeof(Cover)).WithMany().HasForeignKey("cover_id"));

      modelBuilder
       .Entity<Cover>()
       .HasMany(c => c.Albums)
       .WithMany()
       .UsingEntity("covers_albums", e => e.HasOne(typeof(Album)).WithMany().HasForeignKey("albums_album_id"), e => e.HasOne(typeof(Cover)).WithMany().HasForeignKey("cover_id"));

      modelBuilder
       .Entity<Record>()
       .HasIndex(r => r.Cover)
       .HasMethod("hash"); // covers of old versions exceed the size of other indexes until they are migrated to files

      modelBuilder
       .Entity<ShareLink>()
       .HasIndex(l => l.TokenHash)
       .IsUnique();

      modelBuilder
       .Entity<ShareLink>()
       .HasIndex(l => l.ExpiresAt);

      modelBuilder
       .Entity<ShareQuery>()
       .HasIndex(q => q.Token)
       .IsUnique();

      modelBuilder
       .Entity<ShareQuery>()
       .HasIndex(q => q.QueryHash)
       .IsUnique();

      modelBuilder
       .Entity<ShareQuery>()
       .HasIndex(q => q.LastUsedAt);

      modelBuilder
       .Entity<Setting>()
       .HasIndex(s => s.Key)
       .IsUnique();

      modelBuilder
       .Entity<FavoriteList>()
       .HasKey(l => new { l.ClientId, l.ListId });

      modelBuilder
       .Entity<FavoriteEntry>()
       .HasKey(e => new { e.ClientId, e.ListId, e.RecordId });

      modelBuilder
       .Entity<FavoriteEntry>()
       .HasOne(e => e.List)
       .WithMany(l => l.Entries)
       .HasForeignKey(e => new { e.ClientId, e.ListId })
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<SeedRecord>()
       .HasNoKey();

      modelBuilder
       .Entity<FederationPeer>()
       .HasIndex(p => p.Instance)
       .IsUnique();

      modelBuilder
       .Entity<FederationRule>()
       .HasMany(r => r.Groups)
       .WithMany()
       .UsingEntity(e => e.ToTable("federation_rules_groups"));

      modelBuilder
       .Entity<FederationRule>()
       .HasMany(r => r.Peers)
       .WithMany(p => p.Rules)
       .UsingEntity(e => e.ToTable("federation_rules_peers"));

      modelBuilder
       .Entity<FederationRule>()
       .HasMany(r => r.Artists)
       .WithMany()
       .UsingEntity(e => e.ToTable("federation_rules_artists"));

      modelBuilder
       .Entity<FederationRule>()
       .HasMany(r => r.Albums)
       .WithMany()
       .UsingEntity(e => e.ToTable("federation_rules_albums"));

      modelBuilder
       .Entity<FederationRule>()
       .HasMany(r => r.Genres)
       .WithMany()
       .UsingEntity(e => e.ToTable("federation_rules_genres"));

      modelBuilder
       .Entity<FederationRecordLink>()
       .HasIndex(l => new { l.PeerId, l.LocalRecordId })
       .IsUnique();

      modelBuilder
       .Entity<FederationRecordLink>()
       .HasIndex(l => new { l.PeerId, l.TransactionId })
       .IsUnique();

      modelBuilder
       .Entity<FederationRecordLink>()
       .HasOne(l => l.LocalRecord)
       .WithMany()
       .HasForeignKey(l => l.LocalRecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<FederationAuditEntry>()
       .HasIndex(a => a.Timestamp);

      modelBuilder
       .Entity<FederationJob>()
       .HasIndex(j => j.NextAttemptAt);

      modelBuilder
       .Entity<FederationExclusion>()
       .HasKey(e => new { e.PeerId, e.RecordId });

      modelBuilder
       .Entity<FederationExclusion>()
       .HasOne(e => e.Record)
       .WithMany()
       .HasForeignKey(e => e.RecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<FederationInvitation>()
       .HasIndex(i => i.CodeHash)
       .IsUnique();

      modelBuilder.Entity<StatsRecordDaily>().HasKey(s => new { s.Day, s.RecordId });
      modelBuilder.Entity<StatsLivestreamDaily>().HasKey(s => new { s.Day, s.LivestreamId });
      modelBuilder.Entity<StatsHourly>().HasKey(s => s.HourUtc);
      modelBuilder.Entity<StatsLivestreamHourly>().HasKey(s => new { s.HourUtc, s.LivestreamId });
      modelBuilder.Entity<StatsDaily>().HasKey(s => s.Day);
      modelBuilder.Entity<StatsRecordYearly>().HasKey(s => new { s.Year, s.RecordId });
      modelBuilder.Entity<StatsLivestreamYearly>().HasKey(s => new { s.Year, s.LivestreamId });
      modelBuilder.Entity<StatsHeatmapYearly>().HasKey(s => new { s.Year, s.Weekday, s.Hour });
      modelBuilder.Entity<StatsMonthYearly>().HasKey(s => new { s.Year, s.Month, s.Weekday });

      modelBuilder
       .Entity<RecordTranscript>()
       .HasOne(t => t.Record)
       .WithOne(r => r.Transcript)
       .HasForeignKey<RecordTranscript>(t => t.RecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<RecordPeaks>()
       .HasOne(p => p.Record)
       .WithOne()
       .HasForeignKey<RecordPeaks>(p => p.RecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<RecordBackup>()
       .HasOne(b => b.Record)
       .WithOne(r => r.Backup)
       .HasForeignKey<RecordBackup>(b => b.RecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<RecordBackup>()
       .HasIndex(b => b.Path)
       .IsUnique();

      modelBuilder
       .Entity<RecordTranscript>()
       .HasGeneratedTsVectorColumn(t => t.SearchVector, "simple", t => new { t.RawText, t.PreparedText })
       .HasIndex(t => t.SearchVector)
       .HasMethod("GIN");

      modelBuilder
       .Entity<AiJob>()
       .HasOne(j => j.Record)
       .WithOne()
       .HasForeignKey<AiJob>(j => j.RecordId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<AiJob>()
       .HasIndex(j => j.NextAttemptAt);

      modelBuilder
       .Entity<AiGenreSetting>()
       .HasOne(s => s.Genre)
       .WithMany()
       .HasForeignKey(s => s.GenreId)
       .OnDelete(DeleteBehavior.Cascade);

      modelBuilder
       .Entity<AiGenreSetting>()
       .HasIndex(s => s.GenreId)
       .IsUnique()
       .AreNullsDistinct(false);
    }
  }
}
