using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request to create a cover.
/// </summary>
public class AiCoverRequest
{
  /// <summary>
  /// What the cover should look like or stand for.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  [MaxLength(1000)]
  public string Description { get; set; } = string.Empty;
}
