using Media.Application.Constants.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Types.Library;
using Media.Application.Types.Recordings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Media.Application.Models.Recordings;

/// <summary>
/// Rules for the metadata and file names of uploads, which the admin app stores as json in a setting.
/// </summary>
public class UploadValidation
{
  /// <summary>Key of the setting.</summary>
  public const string SettingKey = "UploadValidation";

  private static readonly TimeSpan FileNameTimeout = TimeSpan.FromSeconds(1);

  private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
  {
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
  };

  /// <summary>Validation of the language.</summary>
  public ValidationState? ValidateLanguage { get; set; }

  /// <summary>Validation of the title.</summary>
  public ValidationState? ValidateTitle { get; set; }

  /// <summary>Validation of the track number.</summary>
  public ValidationState? ValidateTrackNumber { get; set; }

  /// <summary>Validation of the cover.</summary>
  public ValidationState? ValidateCover { get; set; }

  /// <summary>Validation of the artist.</summary>
  public ValidationState? ValidateArtist { get; set; }

  /// <summary>Validation of the album.</summary>
  public ValidationState? ValidateAlbum { get; set; }

  /// <summary>Validation of the genre.</summary>
  public ValidationState? ValidateGenre { get; set; }

  /// <summary>The accepted albums separated by commas. All are accepted, if it is empty.</summary>
  public string? Albums { get; set; }

  /// <summary>The accepted genres separated by commas. All are accepted, if it is empty.</summary>
  public string? Genres { get; set; }

  /// <summary>Regular expression for the file names or null.</summary>
  public string? FileNameTemplate { get; set; }

  /// <summary>Further values of the admin app, which are kept.</summary>
  [JsonExtensionData]
  public Dictionary<string, JsonElement>? Other { get; set; }

  /// <summary>
  /// Reads the setting. A missing or unreadable setting accepts everything.
  /// </summary>
  /// <param name="setting">The stored setting.</param>
  public static UploadValidation Parse(string? setting)
  {
    try
    {
      return string.IsNullOrWhiteSpace(setting) ? new() : JsonSerializer.Deserialize<UploadValidation>(setting, Options) ?? new();
    }
    catch (JsonException)
    {
      return new();
    }
  }

  /// <summary>
  /// Returns the json to be stored.
  /// </summary>
  public string ToSetting() => JsonSerializer.Serialize(this, Options);

  /// <summary>
  /// Returns the accepted names, empty if every name is accepted.
  /// </summary>
  /// <param name="type">Type of the names.</param>
  public IList<string> AcceptedNames(LibraryType type) => type switch
  {
    LibraryType.Genres => Split(Genres),
    LibraryType.Albums => Split(Albums),
    _ => [],
  };

  /// <summary>
  /// Replaces an accepted name.
  /// </summary>
  /// <param name="type">Type of the name.</param>
  /// <param name="name">The name to be replaced.</param>
  /// <param name="newName">The new name.</param>
  /// <returns>Whether the name was accepted and is replaced.</returns>
  public bool ReplaceAcceptedName(LibraryType type, string name, string newName)
  {
    var names = AcceptedNames(type);
    if (!Contains(names, name))
    {
      return false;
    }

    var replaced = string.Join(',', names
      .Select(value => string.Equals(value, name.Trim(), StringComparison.OrdinalIgnoreCase) ? newName : value)
      .Distinct(StringComparer.OrdinalIgnoreCase));
    if (type == LibraryType.Genres)
    {
      Genres = replaced;
    }
    else
    {
      Albums = replaced;
    }

    return true;
  }

  /// <summary>
  /// Validates metadata.
  /// </summary>
  /// <param name="tags">The metadata.</param>
  /// <returns>The error codes by the names of the invalid fields.</returns>
  public Dictionary<string, string> InvalidFields(RecordTags tags)
  {
    var unknownLanguage = ValidateLanguage == ValidationState.Validate && IsSet(tags.Language) && !tags.Language!.Trim().IsKnownLanguage();
    (string Field, string? Error)[] fields =
    [
      (RecordFields.Language, unknownLanguage ? RecordErrors.Language : Missing(ValidateLanguage, IsSet(tags.Language), RecordErrors.Language)),
      (RecordFields.Title, Missing(ValidateTitle, IsSet(tags.Title), RecordErrors.Title)),
      (RecordFields.Number, Missing(ValidateTrackNumber, tags.TrackNumber > 0, RecordErrors.Number)),
      (RecordFields.Cover, Missing(ValidateCover, tags.HasCover, RecordErrors.Cover)),
      (RecordFields.Artist, Missing(ValidateArtist, IsSet(tags.Artist), RecordErrors.Artist)),
      (RecordFields.Album, Missing(ValidateAlbum, IsSet(tags.Album), RecordErrors.Album) ?? NotAccepted(ValidateAlbum, LibraryType.Albums, tags.Album, RecordErrors.Albums)),
      (RecordFields.Genre, Missing(ValidateGenre, IsSet(tags.Genre), RecordErrors.Genre) ?? NotAccepted(ValidateGenre, LibraryType.Genres, tags.Genre, RecordErrors.Genres)),
    ];
    return fields.Where(f => f.Error != null).ToDictionary(f => f.Field, f => f.Error!);
  }

  /// <summary>
  /// Returns whether the format of file names is a valid regular expression or not set.
  /// </summary>
  public bool HasValidFileNameFormat()
  {
    try
    {
      _ = FileNameFormat();
      return true;
    }
    catch (ArgumentException)
    {
      return false;
    }
  }

  /// <summary>
  /// Returns whether the file name has the format, which must be valid. A name, whose check takes too long, is not accepted.
  /// </summary>
  /// <param name="fileName">The file name.</param>
  public bool AcceptsFileName(string fileName)
  {
    try
    {
      return FileNameFormat()?.IsMatch(fileName) ?? true;
    }
    catch (RegexMatchTimeoutException)
    {
      return false;
    }
  }

  private Regex? FileNameFormat() => string.IsNullOrEmpty(FileNameTemplate) ? null : new Regex(FileNameTemplate, RegexOptions.None, FileNameTimeout);

  private static string? Missing(ValidationState? state, bool isSet, string error) => state == ValidationState.Required && !isSet ? error : null;

  private string? NotAccepted(ValidationState? state, LibraryType type, string? name, string error) =>
    state is ValidationState.Validate or ValidationState.Required && IsSet(name) && AcceptedNames(type) is { Count: > 0 } names && !Contains(names, name!) ? error : null;

  private static bool IsSet(string? value) => !string.IsNullOrWhiteSpace(value);

  private static bool Contains(IList<string> names, string name) => names.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);

  private static string[] Split(string? names) => (names ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
