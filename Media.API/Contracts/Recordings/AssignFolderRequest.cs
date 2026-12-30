using System;
using System.Collections.Generic;

namespace Media.API.Contracts.Recordings
{
  /// <summary>
  /// Request for assignment to groups
  /// </summary>
  public class AssignFolderRequest
  {
    /// <summary>
    /// Items to be assigned.
    /// </summary>
    public List<RecordFolder> Items { get; set; } = [];

    /// <summary>
    /// List of groups to which the items should be assigned.
    /// </summary>
    public List<Guid> Groups { get; set; } = [];

    /// <summary>
    /// List of init groups.
    /// </summary>
    public List<Guid> InitGroups { get; set; } = [];
  }
}
