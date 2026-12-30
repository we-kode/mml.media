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

public class SqlAlbumRepository(Func<ApplicationDBContext> contextFactory) : IAlbumRepository
{
  public Albums List(string? filter, bool filterByGroups, IEnumerable<Guid> clientGroups, int skip = Application.Constants.List.Skip, int take = Application.Constants.List.Take)
  {
    using var context = contextFactory();
    var query = context.Albums
     .Where(al => string.IsNullOrEmpty(filter) || EF.Functions.ILike(al.AlbumName, $"%{filter}%"));

    if (filterByGroups)
    {
      query = query.Where(album => album.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))));
    }

    var count = query.Count();
    var albums = query
      .OrderBy(album => album.AlbumName)
      .Skip(skip)
      .Take(take)
      .Select(album => new Album
      {
        AlbumId = album.AlbumId,
        AlbumName = album.AlbumName
      })
      .ToList();

    return new Albums
    {
      TotalCount = count,
      Items = albums
    };
  }

  public async Task<Album?> TryGetOrCreate(string? albumName)
  {
    using var context = contextFactory();
    if (string.IsNullOrWhiteSpace(albumName))
    {
      return null;
    }

    albumName = albumName.Trim();
    var key = albumName.ToLowerInvariant();
    var album = context.Albums
      .Where(x => x.AlbumName.Trim().ToLower() == key)
      .OrderByDescending(x => x.AlbumName == albumName)
      .FirstOrDefault();
    album ??= new DBContext.Models.Album
    {
      AlbumName = albumName
    };

    if (album.AlbumId == Guid.Empty)
    {
      context.Albums.Add(album);
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    return album != null ? new Album { AlbumId = album.AlbumId, AlbumName = album.AlbumName } : null;
  }
}
