using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Federation;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.API.Extensions
{
  public static class ContractMappingExtension
  {
    public static TagFilter Map(this Contracts.Recordings.TagFilter tagFilter)
    {
      return new TagFilter
      {
        Artists = tagFilter.Artists,
        ArtistNames = tagFilter.ArtistNames,
        Genres = tagFilter.Genres,
        GenreNames = tagFilter.GenreNames,
        Albums = tagFilter.Albums,
        AlbumNames = tagFilter.AlbumNames,
        Languages = tagFilter.Languages,
        Groups = tagFilter.Groups,
        StartDate = tagFilter.StartDate,
        EndDate = tagFilter.EndDate,
        Unassigned = tagFilter.Unassigned,
        Instances = tagFilter.Instances,
        SyncStates = tagFilter.SyncStates,
        BackupStates = tagFilter.BackupStates,
        Covers = tagFilter.Covers,
        ExcludedGroups = tagFilter.ExcludedGroups,
        Inverted = tagFilter.Inverted,
        Sort = tagFilter.Sort,
      };
    }

    public static RecordFolder Map(this Contracts.Recordings.RecordFolder recordFolder)
    {
      return new RecordFolder
      {
        Year = recordFolder.Year,
        Month = recordFolder.Month,
        Day = recordFolder.Day
      };
    }

    public static RecordChange Map(this Contracts.Recordings.RecordChangeRequest request, Record existing)
    {
      var record = new Record(request.RecordId, request.Title, string.Empty)
      {
        Album = request.Album,
        Artist = request.Artist,
        Genre = request.Genre,
        Language = request.Language,
        TrackNumber = request.TrackNumber ?? existing.TrackNumber,
        Locked = request.Locked,
        Groups = request.Groups
      };
      return new RecordChange(existing, record, request.Cover ?? [], request.CoverId, request.RemoveCover);
    }

    public static AuditQuery Map(this Contracts.Federation.AuditFilter filter)
    {
      return new AuditQuery
      {
        Filter = filter.Filter,
        Statuses = filter.Status ?? [],
        Actions = filter.Action ?? [],
        Direction = filter.Direction,
        Instances = filter.Instance ?? [],
        From = filter.From?.UtcDateTime,
        To = filter.To?.UtcDateTime,
        Message = filter.Message,
        Sort = ParseSort(filter.Sort),
        Inverted = filter.Inverted ?? [],
      };
    }

    private static List<AuditSort> ParseSort(IList<string>? columns)
    {
      var sort = new List<AuditSort>();
      foreach (var column in columns ?? [])
      {
        var descending = column.StartsWith('-');
        var name = descending ? column[1..] : column;
        if (Enum.TryParse<AuditSortField>(name, true, out var field)
          && Enum.IsDefined(field)
          && !int.TryParse(name, out _)
          && sort.All(s => s.Field != field))
        {
          sort.Add(new AuditSort(field, descending));
        }
      }
      return sort;
    }
  }
}
