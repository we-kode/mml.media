using Media.Application.Models.ClientAccess;
using Media.Application.Models.Messaging;
using Media.Application.Types.Messaging;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Media.API.Contracts.Messaging;

/// <summary>
/// Creates or changes a notification.
/// </summary>
public class NotificationChangeRequest
{
  /// <summary>
  /// Id of the notification to change or null to create a new one.
  /// </summary>
  public Guid? NotificationId { get; set; }

  /// <summary>
  /// Title of the notification.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  [StringLength(200)]
  public string Title { get; set; } = string.Empty;

  /// <summary>
  /// Plain text message of the notification.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  public string Message { get; set; } = string.Empty;

  /// <summary>
  /// Severity of the notification.
  /// </summary>
  [EnumDataType(typeof(NotificationSeverity))]
  public NotificationSeverity Severity { get; set; } = NotificationSeverity.Info;

  /// <summary>
  /// Start of the validity or null, if the notification is valid immediately.
  /// </summary>
  public DateTime? ValidFrom { get; set; }

  /// <summary>
  /// End of the validity or null, if the notification is valid until it is deleted.
  /// </summary>
  public DateTime? ValidTo { get; set; }

  /// <summary>
  /// Ids of the clients the notification is shown to.
  /// </summary>
  public ICollection<string> ClientIds { get; set; } = [];

  /// <summary>
  /// Groups whose clients the notification is shown to. Without groups and clients it is shown to all clients.
  /// </summary>
  public ICollection<Group> Groups { get; set; } = [];

  /// <summary>
  /// Whether the end of the validity is after its start.
  /// </summary>
  public bool IsValid() => !ValidFrom.HasValue || !ValidTo.HasValue || ValidFrom < ValidTo;

  /// <summary>
  /// Whether the request changes the groups or clients, which receive the notification.
  /// </summary>
  /// <param name="existing">The stored notification or null for a new one.</param>
  public bool ChangesTargets(Notification? existing) =>
    !(existing?.Groups.Select(g => g.Id) ?? []).ToHashSet().SetEquals(Groups.Select(g => g.Id))
    || !(existing?.ClientIds ?? []).ToHashSet().SetEquals(ClientIds);

  /// <summary>
  /// Whether the request changes the text, severity or validity of the notification.
  /// </summary>
  /// <param name="existing">The stored notification or null for a new one.</param>
  public bool ChangesContent(Notification? existing) =>
    existing == null || existing.Title != Title || existing.Message != Message || existing.Severity != Severity
    || existing.ValidFrom != ValidFrom || existing.ValidTo != ValidTo;
}
