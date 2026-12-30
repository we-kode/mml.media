using Media.Application.Models.Library;
using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Media.Application.Models.Recordings;

/// <summary>
/// Metadata entered for an uploaded file, which replace the tags of the file.
/// </summary>
public class UploadTags
{
  /// <summary>
  /// Title or null, if it is created by the AI or taken from the file name.
  /// </summary>
  public string? Title { get; set; }

  /// <summary>
  /// Artist or null.
  /// </summary>
  public string? Artist { get; set; }

  /// <summary>
  /// Album or null.
  /// </summary>
  public string? Album { get; set; }

  /// <summary>
  /// Genre or null.
  /// </summary>
  public string? Genre { get; set; }

  /// <summary>
  /// Names or codes of the languages or null.
  /// </summary>
  public string? Language { get; set; }

  /// <summary>
  /// Track number or 0.
  /// </summary>
  public int TrackNumber { get; set; }

  /// <summary>
  /// Day of the record.
  /// </summary>
  public DateOnly Date { get; set; }

  /// <summary>
  /// Id of a cover of the cover library or null.
  /// </summary>
  public Guid? CoverId { get; set; }

  /// <summary>
  /// A new cover, which is preferred to <see cref="CoverId"/>, or null.
  /// </summary>
  [JsonIgnore]
  public byte[]? Cover { get; set; }

  /// <summary>
  /// Reads the metadata.
  /// </summary>
  /// <param name="json">The metadata as json.</param>
  /// <returns>The metadata or null, if they are not valid.</returns>
  public static UploadTags? Parse(string json)
  {
    try
    {
      return JsonSerializer.Deserialize<UploadTags>(json, JsonSerializerOptions.Web) is { TrackNumber: >= 0 } tags && tags.Date != default ? tags : null;
    }
    catch (JsonException)
    {
      return null;
    }
  }

  /// <summary>
  /// Returns the metadata to be validated.
  /// </summary>
  public RecordTags ToRecordTags() => new(Title, Artist, Album, Genre, Language, TrackNumber, Cover != null || CoverId != null);
}
