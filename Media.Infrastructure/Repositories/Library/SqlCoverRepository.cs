using Media.Application.Constants;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DBCover = Media.DBContext.Models.Cover;

namespace Media.Infrastructure.Repositories.Library;

public class SqlCoverRepository(Func<ApplicationDBContext> contextFactory) : ICoverRepository
{
  public Covers List(string? filter, bool unassigned, LibraryReference? reference, int skip, int take)
  {
    using var context = contextFactory();
    IQueryable<DBCover> query = context.Covers;
    if (!string.IsNullOrEmpty(filter))
    {
      // the files are searched once and not for every cover
      var files = context.Records
        .Where(r => EF.Functions.ILike(r.Artist!.Name, $"%{filter}%") || EF.Functions.ILike(r.Album!.AlbumName, $"%{filter}%"))
        .Select(r => r.Cover);
      query = query.Where(c => EF.Functions.ILike(c.Name!, $"%{filter}%") || files.Contains(c.FileName));
    }

    if (unassigned)
    {
      query = query.Where(c => !context.Records.Any(r => r.Cover == c.FileName) && !c.Genres.Any() && !c.Artists.Any() && !c.Albums.Any());
    }

    if (reference != null)
    {
      query = query.Where(c => (reference.Genre == null || c.Genres.Any(g => g.GenreId == reference.Genre))
        && (reference.Artist == null || c.Artists.Any(a => a.ArtistId == reference.Artist))
        && (reference.Album == null || c.Albums.Any(a => a.AlbumId == reference.Album)));
    }

    return new Covers
    {
      TotalCount = query.Count(),
      Items = Load(context, query.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.CoverId).Skip(skip).Take(take)),
    };
  }

  public IList<Cover> Get(IEnumerable<Guid> ids)
  {
    using var context = contextFactory();
    var coverIds = ids.ToList();
    return Load(context, context.Covers.Where(c => coverIds.Contains(c.CoverId)).OrderBy(c => c.CoverId));
  }

  public Cover? Find(string fileName)
  {
    using var context = contextFactory();
    return Load(context, context.Covers.Where(c => c.FileName == fileName).OrderBy(c => c.CoverId)).FirstOrDefault();
  }

  public async Task Ensure(string fileName)
  {
    using var context = contextFactory();
    // the update waits for a transaction, which deletes the cover meanwhile
    await context.Database.ExecuteSqlAsync(
      $"INSERT INTO public.covers (cover_id, file_name, created_at) VALUES ({Guid.NewGuid()}, {fileName}, {DateTime.UtcNow}) ON CONFLICT (file_name) DO UPDATE SET file_name = EXCLUDED.file_name").ConfigureAwait(false);
  }

  public async Task Import()
  {
    using var context = contextFactory();
    var known = context.Covers.Select(c => c.FileName);
    var missing = await context.Records
      .Where(r => r.Cover != null && !known.Contains(r.Cover))
      .GroupBy(r => r.Cover!)
      .Select(g => new { FileName = g.Key, Date = g.Min(r => r.Date) })
      .ToListAsync().ConfigureAwait(false);
    foreach (var cover in missing.Where(c => c.FileName.IsCoverFileName()))
    {
      await context.Database.ExecuteSqlAsync(
        $"INSERT INTO public.covers (cover_id, file_name, created_at) VALUES ({Guid.NewGuid()}, {cover.FileName}, {cover.Date}) ON CONFLICT DO NOTHING").ConfigureAwait(false);
    }
  }

  public bool Lock(IReadOnlyCollection<Guid> ids)
  {
    using var context = contextFactory();
    return context.Database
      .SqlQuery<Guid>($"SELECT cover_id AS \"Value\" FROM public.covers WHERE cover_id = ANY({ids.ToArray()}) ORDER BY cover_id FOR UPDATE")
      .ToList().Count == ids.Count;
  }

  public async Task Update(Guid id, CoverChange change)
  {
    using var context = contextFactory();
    var cover = await context.Covers
      .Include(c => c.Genres)
      .Include(c => c.Artists)
      .Include(c => c.Albums)
      .AsSplitQuery()
      .FirstAsync(c => c.CoverId == id).ConfigureAwait(false);
    cover.Name = string.IsNullOrWhiteSpace(change.Name) ? null : change.Name.Trim();
    cover.Genres = [.. context.Genres.Where(g => change.Genres.Contains(g.GenreId))];
    cover.Artists = [.. context.Artists.Where(a => change.Artists.Contains(a.ArtistId))];
    cover.Albums = [.. context.Albums.Where(a => change.Albums.Contains(a.AlbumId))];
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task ReplaceFile(Guid id, string fileName)
  {
    using var context = contextFactory();
    var cover = await context.Covers.FirstAsync(c => c.CoverId == id).ConfigureAwait(false);
    await ReplaceInRecords(context, cover.FileName, fileName).ConfigureAwait(false);
    cover.FileName = fileName;
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task Merge(Guid id, Guid targetId)
  {
    using var context = contextFactory();
    var covers = await context.Covers
      .Include(c => c.Genres)
      .Include(c => c.Artists)
      .Include(c => c.Albums)
      .AsSplitQuery()
      .Where(c => c.CoverId == id || c.CoverId == targetId)
      .ToDictionaryAsync(c => c.CoverId).ConfigureAwait(false);
    var (cover, target) = (covers[id], covers[targetId]);
    await ReplaceInRecords(context, cover.FileName, target.FileName).ConfigureAwait(false);
    target.Name ??= cover.Name;
    if (target.Genres.Count + target.Artists.Count + target.Albums.Count == 0)
    {
      target.Genres = [.. cover.Genres];
      target.Artists = [.. cover.Artists];
      target.Albums = [.. cover.Albums];
    }

    context.Covers.Remove(cover);
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task Delete(IReadOnlyCollection<Guid> ids)
  {
    using var context = contextFactory();
    await context.Covers.Where(c => ids.Contains(c.CoverId)).ExecuteDeleteAsync().ConfigureAwait(false);
  }

  public IList<Guid> OwnRecordIds(string fileName)
  {
    using var context = contextFactory();
    return [.. context.Records.Where(r => r.Cover == fileName && r.OwnerInstance == Env.INSTANCE).Select(r => r.RecordId)];
  }

  public string? Match(string? genre, string? artist, string? album)
  {
    using var context = contextFactory();
    var (genreKey, artistKey, albumKey) = (genre?.Trim().ToLowerInvariant(), artist?.Trim().ToLowerInvariant(), album?.Trim().ToLowerInvariant());
    return context.Covers
      .Where(c => c.Genres.Any() || c.Artists.Any() || c.Albums.Any())
      .Where(c => !c.Genres.Any() || c.Genres.Any(g => g.Name.Trim().ToLower() == genreKey))
      .Where(c => !c.Artists.Any() || c.Artists.Any(a => a.Name.Trim().ToLower() == artistKey))
      .Where(c => !c.Albums.Any() || c.Albums.Any(a => a.AlbumName.Trim().ToLower() == albumKey))
      .OrderBy(c => c.CreatedAt)
      .Select(c => new { c.FileName, Genres = c.Genres.Count, Artists = c.Artists.Count, Albums = c.Albums.Count })
      .AsEnumerable()
      .OrderBy(_ => 0)
      .ThenBySpecificity(c => (c.Albums, c.Artists, c.Genres))
      .FirstOrDefault()?.FileName;
  }

  public ISet<string> UsedFiles()
  {
    using var context = contextFactory();
    return context.Covers.Select(c => c.FileName)
      .Union(context.Records.Where(r => r.Cover != null).Select(r => r.Cover!))
      .ToHashSet();
  }

  private static Task<int> ReplaceInRecords(ApplicationDBContext context, string fileName, string newFileName) =>
    context.Records.Where(r => r.Cover == fileName).ExecuteUpdateAsync(s => s.SetProperty(r => r.Cover, newFileName));

  private static List<Cover> Load(ApplicationDBContext context, IQueryable<DBCover> covers) => [.. covers
    .Select(c => new Cover
    {
      CoverId = c.CoverId,
      FileName = c.FileName,
      Name = c.Name,
      Description = context.Records.Where(r => r.Cover == c.FileName).Select(r => r.Album == null ? r.Title : r.Album.AlbumName).Min(),
      Records = context.Records.Count(r => r.Cover == c.FileName),
      Genres = c.Genres.OrderBy(g => g.Name).Select(g => new Genre { GenreId = g.GenreId, Name = g.Name }).ToList(),
      Artists = c.Artists.OrderBy(a => a.Name).Select(a => new Artist { ArtistId = a.ArtistId, Name = a.Name }).ToList(),
      Albums = c.Albums.OrderBy(a => a.AlbumName).Select(a => new Album { AlbumId = a.AlbumId, AlbumName = a.AlbumName }).ToList(),
    })
    .AsSplitQuery()];
}
