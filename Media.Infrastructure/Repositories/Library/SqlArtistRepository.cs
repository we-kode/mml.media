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

namespace Media.Infrastructure.Repositories.Library;

public class SqlArtistRepository(Func<ApplicationDBContext> contextFactory) : IArtistRepository
{
  public Artists List(string? filter, bool filterByGroups, IEnumerable<Guid> clientGroups, int skip = Application.Constants.List.Skip, int take = Application.Constants.List.Take)
  {
    using var context = contextFactory();
    var query = context.Artists
      .Where(ar => string.IsNullOrEmpty(filter) || EF.Functions.ILike(ar.Name, $"%{filter}%"));

    if (filterByGroups)
    {
      query = query.Where(artist => artist.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))));
    }

    var count = query.Count();
    var artists = query
      .OrderBy(artist => artist.Name)
      .Skip(skip)
      .Take(take)
      .Select(artist => new Artist
      {
        ArtistId = artist.ArtistId,
        Name = artist.Name
      })
      .ToList();

    return new Artists
    {
      TotalCount = count,
      Items = artists
    };
  }

  public Artists ListNewest(IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();

    var query = context.Artists
      .Where(artist => artist.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .OrderByDescending(ar => ar.CreatedAt);

    var count = query.Count();
    var artists = query
      .Skip(0)
      .Take(15)
      .Select(artist => new Artist
      {
        ArtistId = artist.ArtistId,
        Name = artist.Name
      })
      .ToList();

    return new Artists
    {
      TotalCount = count,
      Items = artists
    };
  }

  public Artists ListCommon(IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();

    var query = context.Artists
      .Where(artist => artist.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .OrderByDescending(artist => artist.Records.LongCount());

    var count = query.Count();
    var artists = query
      .Skip(0)
      .Take(15)
      .Select(artist => new Artist { ArtistId = artist.ArtistId, Name = artist.Name })
      .ToList();

    return new Artists
    {
      TotalCount = count,
      Items = artists
    };
  }

  public async Task<Artist?> TryGetOrCreate(string? artistName)
  {
    using var context = contextFactory();
    if (string.IsNullOrWhiteSpace(artistName))
    {
      return null;
    }

    artistName = artistName.Trim();
    var key = artistName.ToLowerInvariant();
    var artist = context.Artists
      .Where(x => x.Name.Trim().ToLower() == key)
      .OrderByDescending(x => x.Name == artistName)
      .FirstOrDefault();
    artist ??= new DBContext.Models.Artist
    {
      Name = artistName
    };

    if (artist.ArtistId == Guid.Empty)
    {
      context.Artists.Add(artist);
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    return artist != null ? new Artist
    {
      ArtistId = artist.ArtistId,
      Name = artist.Name
    } : null;
  }
}
