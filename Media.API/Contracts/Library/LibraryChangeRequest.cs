using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Library;

/// <summary>
/// Request to add or change a genre, artist or album of the library.
/// </summary>
public class LibraryChangeRequest
{
  /// <summary>
  /// The name.
  /// </summary>
  [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
  [MaxLength(1000)]
  public string Name { get; set; } = string.Empty;
}
