using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Media.Infrastructure.Services;

public class RecordValidator(
  ISettingRepository settingRepository,
  ICoverRepository coverRepository,
  IAiSuggester suggester,
  IAiSettingsService aiSettings,
  ILogger<RecordValidator> logger) : IRecordValidator
{
  private UploadValidation Rules => UploadValidation.Parse(settingRepository.Get(UploadValidation.SettingKey, string.Empty));

  public IDictionary<string, string> Validate(RecordTags tags) => Rules.InvalidFields(tags);

  public string? ValidateFile(string path)
  {
    RecordTags tags;
    try
    {
      using var file = TagLib.File.Create(path);
      tags = new RecordTags(file.Tag.Title, file.Tag.FirstPerformer, file.Tag.Album, file.Tag.FirstGenre, file.LanguageTag(), (int)file.Tag.Track, file.Tag.Pictures.Length > 0);
    }
    catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
    {
      return RecordErrors.Format;
    }

    var rules = Rules;
    var errors = rules.InvalidFields(tags);
    if (errors.Keys.Any(field => field is RecordFields.Title or RecordFields.Cover))
    {
      var defaults = Defaults(tags.Genre, tags.Artist, tags.Album);
      if (defaults.Title)
      {
        errors.Remove(RecordFields.Title);
      }

      if (defaults.Cover)
      {
        errors.Remove(RecordFields.Cover);
      }
    }

    return errors.Values.FirstOrDefault() ?? ValidateName(rules, Path.GetFileName(path));
  }

  public UploadDefaults Defaults(string? genre, string? artist, string? album) =>
    new(coverRepository.Match(genre, artist, album) != null, suggester.CreatesTitle(genre, aiSettings.Current()));

  private string? ValidateName(UploadValidation rules, string fileName)
  {
    if (!rules.HasValidFileNameFormat())
    {
      logger.LogWarning("The format of file names in the setting '{Key}' is no valid regular expression and is not checked.", UploadValidation.SettingKey);
      return null;
    }

    return rules.AcceptsFileName(fileName) ? null : RecordErrors.FileName;
  }
}
