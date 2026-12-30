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

    var (count, artists) = query.OrderBy(artist => artist.Name).Page(skip, take, artist => new Artist { ArtistId = artist.ArtistId, Name = artist.Name });
    return new Artists { TotalCount = count, Items = artists };
  }

  public Artists ListNewest(IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();

    var query = context.Artists
      .Where(artist => artist.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .OrderByDescending(ar => ar.CreatedAt);

    var (count, artists) = query.Page(0, 15, artist => new Artist { ArtistId = artist.ArtistId, Name = artist.Name });
    return new Artists { TotalCount = count, Items = artists };
  }

  public Artists ListCommon(IEnumerable<Guid> clientGroups)
  {
    using var context = contextFactory();

    var query = context.Artists
      .Where(artist => artist.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .OrderByDescending(artist => artist.Records.LongCount());

    var (count, artists) = query.Page(0, 15, artist => new Artist { ArtistId = artist.ArtistId, Name = artist.Name });
    return new Artists { TotalCount = count, Items = artists };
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
    if (artist == null)
    {
      artist = new DBContext.Models.Artist { Name = artistName };
      context.Artists.Add(artist);
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    return new Artist { ArtistId = artist.ArtistId, Name = artist.Name };
  }
}
