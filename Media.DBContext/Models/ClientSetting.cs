using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Media.DBContext.Models;

/// <summary>
/// Represents the personal settings a client backed up on the server.
/// </summary>
[Table("client_settings")]
public class ClientSetting
{
  /// <summary>
  /// Id of the client.
  /// </summary>
  [Key]
  public string ClientId { get; set; } = null!;

  /// <summary>
  /// Settings as json object.
  /// </summary>
  [Column(TypeName = "jsonb")]
  public string Payload { get; set; } = null!;

  /// <summary>
  /// Revision, which is increased whenever settings are transferred to the client.
  /// </summary>
  public long TransferRevision { get; set; }
}
