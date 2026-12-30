
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Media.Infrastructure.Repositories.Library;

public class SqlGenreRepository(Func<ApplicationDBContext> contextFactory) : IGenreRepository
{
  public int? Bitrate(string genreName)
  {
    using var context = contextFactory();
    var key = genreName?.Trim().ToLowerInvariant();
    return context.Genres
      .Where(genre => genre.Name.Trim().ToLower() == key)
      .OrderByDescending(genre => genre.Name == genreName)
      .FirstOrDefault()?.Bitrate;
  }

  public GenreBitrates Bitrates()
  {
    using var context = contextFactory();
    var genres = context.Genres
      .Where(genre => genre.Bitrate.HasValue)
      .OrderBy(genre => genre.Name)
      .Select(genre => new GenreBitrate
      {
        GenreId = genre.GenreId,
        Name = genre.Name,
        Bitrate = genre.Bitrate
      });

    return new GenreBitrates
    {
      TotalCount = genres.Count(),
      Items = [.. genres]
    };
  }

  public void DeleteBitrate(Guid genreId)
  {
    using var context = contextFactory();
    var genre = context.Genres.FirstOrDefault(g => g.GenreId == genreId);
    if (genre == null)
    {
      return;
    }

    genre.Bitrate = null;
    context.SaveChanges();
  }

  public async Task UpdateBitrate(string checksum, int bitrate)
  {
    using var context = contextFactory();
    var record = context.Records.FirstOrDefault(r => r.Checksum == checksum);
    if (record == null)
    {
      return;
    }

    record.Bitrate = bitrate;
    await context.SaveChangesAsync();
  }

  public async Task UpdateBitrates(List<GenreBitrate> bitrates)
  {
    using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    var changes = new Dictionary<Guid, int?>();
    foreach (var bitrate in bitrates.Where(b => b.Bitrate.HasValue))
    {
      if (await TryGetOrCreate(bitrate.Name).ConfigureAwait(false) is { } genre)
      {
        changes[genre.GenreId] = bitrate.Bitrate;

        // the bitrate moves, if another genre is chosen
        changes.TryAdd(bitrate.GenreId, null);
      }
    }

    using var context = contextFactory();
    foreach (var genre in context.Genres.Where(g => changes.Keys.Contains(g.GenreId)).ToList())
    {
      genre.Bitrate = changes[genre.GenreId];
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    scope.Complete();
  }

  public bool Exists(Guid genreId)
  {
    using var context = contextFactory();
    return context.Genres.Any(genre => genre.GenreId == genreId);
  }

  public Genres List(string? filter, bool filterByGroups, IEnumerable<Guid> clientGroups, int skip = 0, int take = 100)
  {
    using var context = contextFactory();
    var query = context.Genres
     .Where(g => string.IsNullOrEmpty(filter) || EF.Functions.ILike(g.Name, $"%{filter}%"));

    if (filterByGroups)
    {
      query = query.Where(genre => genre.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))));
    }

    var count = query.Count();
    var genres = query
      .OrderBy(g => g.Name)
      .Skip(skip)
      .Take(take)
      .Select(g => new Genre
      {
        Name = g.Name,
        GenreId = g.GenreId
      })
      .ToList();

    return new Genres
    {
      TotalCount = count,
      Items = genres
    };
  }

  public Genres ListCommon(IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();
    var query = context.Genres
      .Where(genre => genre.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .OrderByDescending(genre => genre.Records.LongCount());

    var count = query.Count();
    var genres = query
      .Skip(0)
      .Take(15)
      .Select(g => new Genre
      {
        GenreId = g.GenreId,
        Name = g.Name
      })
      .ToList();

    return new Genres
    {
      TotalCount = count,
      Items = genres
    };
  }

  public async Task<Genre?> TryGetOrCreate(string? genreName)
  {
    using var context = contextFactory();
    if (string.IsNullOrWhiteSpace(genreName))
    {
      return null;
    }

    genreName = genreName.Trim();
    var key = genreName.ToLowerInvariant();
    var genre = context.Genres
      .Where(x => x.Name.Trim().ToLower() == key)
      .OrderByDescending(x => x.Name == genreName)
      .FirstOrDefault();
    genre ??= new DBContext.Models.Genre
    {
      Name = genreName
    };

    if (genre.GenreId == Guid.Empty)
    {
      context.Genres.Add(genre);
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    return genre != null ? new Genre
    {
      GenreId = genre.GenreId,
      Name = genre.Name,
    } : null;
  }
}
