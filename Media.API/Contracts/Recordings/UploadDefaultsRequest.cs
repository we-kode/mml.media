namespace Media.API.Contracts.Recordings;

/// <summary>
/// The tags of a file, which is not uploaded yet.
/// </summary>
public class UploadDefaultsRequest
{
  /// <summary>
  /// Genre of the file or null.
  /// </summary>
  public string? Genre { get; set; }

  /// <summary>
  /// Artist of the file or null.
  /// </summary>
  public string? Artist { get; set; }

  /// <summary>
  /// Album of the file or null.
  /// </summary>
  public string? Album { get; set; }
}
