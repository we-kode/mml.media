using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Represents the favorite state of a client.
/// </summary>
[Table("favorite_states")]
public class FavoriteState
{
  /// <summary>
  /// Id of the client.
  /// </summary>
  [Key]
  public string ClientId { get; set; } = null!;

  /// <summary>
  /// Revision, which is increased whenever favorites are transferred to the client.
  /// </summary>
  public long TransferRevision { get; set; }
}
