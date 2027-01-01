using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request to process records again.
/// </summary>
public class AiReprocessRequest
{
  /// <summary>The records.</summary>
  [Required]
  [MaxLength(5000)]
  public IList<Guid> RecordIds { get; set; } = [];

  /// <summary>Whether transcripts edited by an admin are replaced.</summary>
  public bool Force { get; set; }
}
