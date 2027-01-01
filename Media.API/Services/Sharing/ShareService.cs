using Media.API.Contracts.Sharing;
using Media.API.Extensions;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Repositories.Sharing;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Sharing;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Services.Sharing;

/// <summary>
/// Creates links to records: admins may share all records, clients those allowed by the rules of their groups.
/// </summary>
public class ShareService(
  IRecordRepository recordRepository,
  IShareRuleRepository ruleRepository,
  IShareLinkRepository linkRepository,
  ISettingRepository settingRepository,
  IOptions<ShareOptions> options)
{
  // upper bound of requested records and records of folders, that are checked at once.
  private const int MaxRequested = 20000;

  /// <summary>
  /// Returns how many of the requested records and folder records the requester is allowed to share.
  /// </summary>
  /// <param name="request">Records and folders to be checked.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <returns>The numbers or null, if the request is invalid.</returns>
  public ShareCheckResponse? Check(ShareRequest request, ClientScope scope)
  {
    if (Requested(request) is not { } requested)
    {
      return null;
    }

    var shareable = Shareable(requested, scope);
    var explicitIds = request.Records.ToHashSet();
    return new ShareCheckResponse(
      shareable.Count,
      requested.Count,
      options.Value.MaxRecordsPerLink,
      [.. shareable.Where(explicitIds.Contains)]);
  }

  /// <summary>
  /// Creates a link to the requested records. Records the requester must not share are skipped.
  /// </summary>
  /// <param name="request">Records and folders to be shared and the options of the link.</param>
  /// <param name="scope">The scope of the requester.</param>
  /// <param name="subject">Id of the requester.</param>
  /// <returns>The link, or whether the requester must not share any of the records. Without both the request is invalid.</returns>
  public async Task<(ShareResponse? Link, bool Forbidden)> Create(ShareRequest request, ClientScope scope, string subject)
  {
    if (Requested(request) is not { } requested)
    {
      return (null, false);
    }

    var shareable = Shareable(requested, scope);
    if (shareable.Count == 0)
    {
      return (null, !scope.IsAdmin);
    }

    if (shareable.Count > options.Value.MaxRecordsPerLink)
    {
      return (null, false);
    }

    var settings = settingRepository.LoadShareSettings();
    var userDecides = scope.IsAdmin || settings.UserSettingsAllowed;
    var hours = userDecides ? request.ValidForHours ?? settings.UserValidForHours : settings.UserValidForHours;
    var singleUse = userDecides ? request.SingleUse ?? settings.UserSingleUse : settings.UserSingleUse;
    var allowListening = userDecides ? request.AllowListening ?? false : settings.UserAllowListening;
    if (hours < 1 || hours > ShareSettings.MaxValidForHours)
    {
      return (null, false);
    }

    var token = ShareTokens.Create();
    await linkRepository.Create(ShareTokens.Hash(token), DateTime.UtcNow.AddHours(hours), singleUse, allowListening, subject, scope.IsAdmin, shareable).ConfigureAwait(false);
    return (new ShareResponse(token, shareable.Count, requested.Count - shareable.Count), false);
  }

  // returns the distinct ids of the requested records and the records of the requested folders or null, if the request is invalid.
  private List<Guid>? Requested(ShareRequest request)
  {
    var requested = new List<Guid>(request.Records);
    try
    {
      foreach (var folder in request.Folders)
      {
        requested.AddRange(recordRepository.GetRecords(folder.Map()));
      }
    }
    catch (ArgumentOutOfRangeException)
    {
      return null;
    }

    requested = [.. requested.Distinct()];
    return requested.Count == 0 || requested.Count > MaxRequested ? null : requested;
  }

  private IList<Guid> Shareable(IEnumerable<Guid> ids, ClientScope scope) =>
    scope.IsAdmin ? recordRepository.GetExistingIds(ids) : ruleRepository.FilterShareable(ids, scope.Groups);
}
