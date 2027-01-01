using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Models.Ai;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Federation;
using Media.Application.Models.Library;
using Media.Application.Models.Messaging;
using Media.Application.Models.Recordings;
using Media.Application.Models.Sharing;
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

    public static Rule Map(this Contracts.Federation.RuleRequest request)
    {
      return new Rule
      {
        Direction = request.Direction,
        Peers = [.. request.Peers.Distinct().Select(id => new Peer { PeerId = id })],
        Artists = [.. request.Artists.Distinct().Select(id => new Artist { ArtistId = id })],
        Albums = [.. request.Albums.Distinct().Select(id => new Album { AlbumId = id })],
        Genres = [.. request.Genres.Distinct().Select(id => new Genre { GenreId = id })],
        Groups = [.. request.Groups.Distinct().Select(id => new Group(id, string.Empty, false))],
      };
    }

    public static Notification Map(this Contracts.Messaging.NotificationChangeRequest request)
    {
      return new Notification
      {
        NotificationId = request.NotificationId ?? Guid.NewGuid(),
        Title = request.Title,
        Message = request.Message,
        Severity = request.Severity,
        ValidFrom = request.ValidFrom,
        ValidTo = request.ValidTo,
        ClientIds = request.ClientIds,
        Groups = request.Groups,
      };
    }

    public static ShareSettings Map(this Contracts.Sharing.ShareSettingsRequest request)
    {
      return new ShareSettings
      {
        UserSettingsAllowed = request.UserSettingsAllowed,
        UserValidForHours = request.UserValidForHours,
        UserSingleUse = request.UserSingleUse,
        UserAllowListening = request.UserAllowListening,
        SearchLinkRetentionDays = request.SearchLinkRetentionDays,
      };
    }

    public static AiPromptTemplate Map(this Contracts.Ai.AiPromptTemplateRequest request)
    {
      return new AiPromptTemplate
      {
        TemplateId = request.TemplateId ?? Guid.Empty,
        Name = request.Name,
        Prompt = request.Prompt,
        Mode = request.Mode,
      };
    }

    public static AiGenreSetting Map(this Contracts.Ai.AiGenreSettingRequest request)
    {
      return new AiGenreSetting
      {
        GenreId = request.GenreId,
        Transcribe = request.Transcribe,
        TemplateId = request.TemplateId,
        CustomPrompt = request.CustomPrompt,
        CustomMode = request.CustomMode,
        TitleMode = request.TitleMode,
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
