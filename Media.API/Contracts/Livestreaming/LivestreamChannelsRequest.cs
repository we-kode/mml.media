using System;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Livestreaming;

/// <summary>
/// Request to load the channels of a channel server.
/// </summary>
public class LivestreamChannelsRequest
{
  /// <summary>
  /// Base address of the channel server.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  public string Url { get; set; } = string.Empty;

  /// <summary>
  /// Api key of the instance. Empty uses the stored api key of <see cref="RecordId"/>, if it belongs to the same instance.
  /// </summary>
  public string? ApiKey { get; set; }

  /// <summary>
  /// Livestream, whose stored api key is used without <see cref="ApiKey"/>.
  /// </summary>
  public Guid? RecordId { get; set; }
}
