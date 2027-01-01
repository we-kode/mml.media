using System;
using System.Collections.Generic;

namespace Media.Application.Models.Sharing;

/// <summary>
/// A link which allows anonymous download of records.
/// </summary>
public class ShareLink
{
  /// <summary>
  /// Id of the link.
  /// </summary>
  public Guid Id { get; set; }

  /// <summary>
  /// True, if the link can be used only once.
  /// </summary>
  public bool SingleUse { get; set; }

  /// <summary>
  /// Date when the link expires.
  /// </summary>
  public DateTime ExpiresAt { get; set; }

  /// <summary>
  /// Subject of the admin or client, who created the link.
  /// </summary>
  public string CreatedBy { get; set; } = string.Empty;

  /// <summary>
  /// True, if an admin created the link. Links of admins are never revoked.
  /// </summary>
  public bool CreatedByAdmin { get; set; }

  /// <summary>
  /// True, if the records can be listened to on the share page.
  /// </summary>
  public bool AllowListening { get; set; }

  /// <summary>
  /// Hash of the secret, which allows the browser that used up a single use link to keep listening to its records, or null if not granted.
  /// </summary>
  public string? ListenGrantHash { get; set; }

  /// <summary>
  /// Ids of the records of the link.
  /// </summary>
  public IList<Guid> RecordIds { get; set; } = [];
}
