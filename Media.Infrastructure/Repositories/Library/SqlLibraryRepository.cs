using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Media.DBContext;
using Media.DBContext.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Album = Media.DBContext.Models.Album;
using Artist = Media.DBContext.Models.Artist;
using DBRecord = Media.DBContext.Models.Record;
using Genre = Media.DBContext.Models.Genre;
using UploadValidation = Media.Application.Models.Recordings.UploadValidation;

namespace Media.Infrastructure.Repositories.Library;

public class SqlLibraryRepository(Func<ApplicationDBContext> contextFactory) : ILibraryRepository
{
  // tables of the rules with their key, which reference genres, artists and albums
  private static readonly (string Prefix, string RuleKey)[] RuleTables = [("share_rules", "share_rule_id"), ("federation_rules", "federation_rule_rule_id"), ("covers", "cover_id")];

  public LibraryEntries List(LibraryType type, string? filter, bool unassigned, int skip, int take)
  {
    using var context = contextFactory();
    var query = Entries(context, type).Where(e => string.IsNullOrEmpty(filter) || EF.Functions.ILike(e.Name, $"%{filter}%"));
    if (unassigned)
    {
      query = query.Where(e => e.Records == 0 && e.ShareRules == 0 && e.SyncRules == 0 && e.Covers == 0 && !e.Ai && e.Bitrate == null && !e.UploadValidation);
    }

    return new LibraryEntries
    {
      TotalCount = query.Count(),
      Items = [.. query.OrderBy(e => e.Name).ThenBy(e => e.Id).Skip(skip).Take(take)],
    };
  }

  public IList<LibraryEntry> Get(LibraryType type, IEnumerable<Guid> ids)
  {
    using var context = contextFactory();
    var entryIds = ids.ToList();
    return [.. Entries(context, type).Where(e => entryIds.Contains(e.Id)).OrderBy(e => e.Name)];
  }

  public LibraryEntry? FindDuplicate(LibraryType type, Guid id, string name)
  {
    using var context = contextFactory();
    var key = name.Trim().ToLowerInvariant();
    return Entries(context, type).Where(e => e.Id != id && e.Name.Trim().ToLower() == key).OrderBy(e => e.Id).FirstOrDefault();
  }

  public bool Lock(LibraryType type, IReadOnlyCollection<Guid> ids)
  {
    using var context = contextFactory();
    var (table, key, _) = Names(type);
    var sql = $"SELECT {key} AS \"Value\" FROM public.{table} WHERE {key} = ANY({{0}}) ORDER BY {key} FOR UPDATE";
    return context.Database.SqlQueryRaw<Guid>(sql, ids.ToArray()).ToList().Count == ids.Count;
  }

  public async Task Create(LibraryType type, string name)
  {
    using var context = contextFactory();
    context.Add<object>(type switch
    {
      LibraryType.Genres => new Genre { Name = name },
      LibraryType.Artists => new Artist { Name = name, CreatedAt = DateTime.UtcNow },
      _ => new Album { AlbumName = name },
    });
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task Rename(LibraryType type, Guid id, string name)
  {
    using var context = contextFactory();
    var oldName = await Entries(context, type).Where(e => e.Id == id).Select(e => e.Name).FirstAsync().ConfigureAwait(false);
    await (type switch
    {
      LibraryType.Genres => context.Genres.Where(g => g.GenreId == id).ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, name)),
      LibraryType.Artists => context.Artists.Where(a => a.ArtistId == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Name, name)),
      _ => context.Albums.Where(a => a.AlbumId == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.AlbumName, name)),
    }).ConfigureAwait(false);
    await RenameInValidation(context, type, oldName, name).ConfigureAwait(false);
  }

  public async Task Merge(LibraryType type, Guid id, Guid targetId)
  {
    using var context = contextFactory();
    var names = await Entries(context, type).Where(e => e.Id == id || e.Id == targetId).ToDictionaryAsync(e => e.Id, e => e.Name).ConfigureAwait(false);
    var records = Records(context, type, id);
    await (type switch
    {
      LibraryType.Genres => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.GenreId, targetId)),
      LibraryType.Artists => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.ArtistId, targetId)),
      _ => records.ExecuteUpdateAsync(s => s.SetProperty(r => r.AlbumId, targetId)),
    }).ConfigureAwait(false);

    var (table, _, reference) = Names(type);
    foreach (var (prefix, ruleKey) in RuleTables)
    {
      var sql = $"INSERT INTO public.{prefix}_{table} ({ruleKey}, {reference}) SELECT {ruleKey}, {{1}} FROM public.{prefix}_{table} WHERE {reference} = {{0}} ON CONFLICT DO NOTHING";
      await context.Database.ExecuteSqlRawAsync(sql, id, targetId).ConfigureAwait(false);
    }

    if (type == LibraryType.Genres)
    {
      await MergeGenreSettings(context, id, targetId).ConfigureAwait(false);
    }

    var (oldId, newId) = (id.ToString(), targetId.ToString());
    await context.ShareQueries
      .Where(q => q.Query.Contains(oldId))
      .ExecuteUpdateAsync(s => s.SetProperty(q => q.Query, q => q.Query.Replace(oldId, newId))).ConfigureAwait(false);
    await RenameInValidation(context, type, names[id], names[targetId]).ConfigureAwait(false);
    await Delete(context, type, [id]).ConfigureAwait(false);
  }

  public async Task Delete(LibraryType type, IReadOnlyCollection<Guid> ids)
  {
    using var context = contextFactory();
    await Delete(context, type, ids).ConfigureAwait(false);
  }

  public IList<Guid> OwnRecordIds(LibraryType type, Guid id)
  {
    using var context = contextFactory();
    return [.. Records(context, type, id).Where(r => r.OwnerInstance == Env.INSTANCE).Select(r => r.RecordId)];
  }

  private static Task Delete(ApplicationDBContext context, LibraryType type, IReadOnlyCollection<Guid> ids) => type switch
  {
    LibraryType.Genres => context.Genres.Where(g => ids.Contains(g.GenreId)).ExecuteDeleteAsync(),
    LibraryType.Artists => context.Artists.Where(a => ids.Contains(a.ArtistId)).ExecuteDeleteAsync(),
    _ => context.Albums.Where(a => ids.Contains(a.AlbumId)).ExecuteDeleteAsync(),
  };

  // the settings of the remaining genre win, missing ones are taken over
  private static async Task MergeGenreSettings(ApplicationDBContext context, Guid id, Guid targetId)
  {
    var bitrate = await context.Genres.Where(g => g.GenreId == id).Select(g => g.Bitrate).FirstOrDefaultAsync().ConfigureAwait(false);
    await context.Genres
      .Where(g => g.GenreId == targetId && g.Bitrate == null)
      .ExecuteUpdateAsync(s => s.SetProperty(g => g.Bitrate, bitrate)).ConfigureAwait(false);

    await context.AiGenreSettings
      .Where(s => s.GenreId == targetId && !s.Transcribe && s.TemplateId == null && s.CustomPrompt == null)
      .ExecuteDeleteAsync().ConfigureAwait(false);
    if (!await context.AiGenreSettings.AnyAsync(s => s.GenreId == targetId).ConfigureAwait(false))
    {
      await context.AiGenreSettings.Where(s => s.GenreId == id).ExecuteUpdateAsync(s => s.SetProperty(g => g.GenreId, targetId)).ConfigureAwait(false);
    }
  }

  private static async Task RenameInValidation(ApplicationDBContext context, LibraryType type, string oldName, string name)
  {
    var setting = await context.Settings.FirstOrDefaultAsync(s => s.Key == UploadValidation.SettingKey).ConfigureAwait(false);
    var rules = UploadValidation.Parse(setting?.Value);
    if (setting != null && rules.ReplaceAcceptedName(type, oldName, name))
    {
      setting.Value = rules.ToSetting();
      await context.SaveChangesAsync().ConfigureAwait(false);
    }
  }

  private static IQueryable<DBRecord> Records(ApplicationDBContext context, LibraryType type, Guid id) => type switch
  {
    LibraryType.Genres => context.Records.Where(r => r.GenreId == id),
    LibraryType.Artists => context.Records.Where(r => r.ArtistId == id),
    _ => context.Records.Where(r => r.AlbumId == id),
  };

  private static (string Table, string Key, string Reference) Names(LibraryType type) => type switch
  {
    LibraryType.Genres => ("genres", "genre_id", "genres_genre_id"),
    LibraryType.Artists => ("artists", "artist_id", "artists_artist_id"),
    _ => ("albums", "album_id", "albums_album_id"),
  };

  private static IQueryable<LibraryEntry> Entries(ApplicationDBContext context, LibraryType type)
  {
    var accepted = UploadValidation.Parse(context.Settings.Where(s => s.Key == UploadValidation.SettingKey).Select(s => s.Value).FirstOrDefault())
      .AcceptedNames(type)
      .Select(name => name.ToLowerInvariant())
      .ToList();
    return type switch
    {
      LibraryType.Genres => context.Genres.Select(g => new LibraryEntry
      {
        Id = g.GenreId,
        Name = g.Name,
        Records = g.Records.Count,
        ShareRules = context.ShareRules.Count(r => r.Genres.Any(x => x.GenreId == g.GenreId)),
        SyncRules = context.FederationRules.Count(r => r.Genres.Any(x => x.GenreId == g.GenreId)),
        Covers = context.Covers.Count(c => c.Genres.Any(x => x.GenreId == g.GenreId)),
        Ai = context.AiGenreSettings.Any(s => s.GenreId == g.GenreId && (s.Transcribe || s.TemplateId != null || s.CustomPrompt != null)),
        Bitrate = g.Bitrate,
        UploadValidation = accepted.Contains(g.Name.Trim().ToLower()),
      }),
      LibraryType.Artists => context.Artists.Select(a => new LibraryEntry
      {
        Id = a.ArtistId,
        Name = a.Name,
        Records = a.Records.Count,
        ShareRules = context.ShareRules.Count(r => r.Artists.Any(x => x.ArtistId == a.ArtistId)),
        SyncRules = context.FederationRules.Count(r => r.Artists.Any(x => x.ArtistId == a.ArtistId)),
        Covers = context.Covers.Count(c => c.Artists.Any(x => x.ArtistId == a.ArtistId)),
        Ai = false,
        Bitrate = null,
        UploadValidation = false,
      }),
      _ => context.Albums.Select(a => new LibraryEntry
      {
        Id = a.AlbumId,
        Name = a.AlbumName,
        Records = a.Records.Count,
        ShareRules = context.ShareRules.Count(r => r.Albums.Any(x => x.AlbumId == a.AlbumId)),
        SyncRules = context.FederationRules.Count(r => r.Albums.Any(x => x.AlbumId == a.AlbumId)),
        Covers = context.Covers.Count(c => c.Albums.Any(x => x.AlbumId == a.AlbumId)),
        Ai = false,
        Bitrate = null,
        UploadValidation = accepted.Contains(a.AlbumName.Trim().ToLower()),
      }),
    };
  }
}
