using Media.Application.Constants.Recordings;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Extensions;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Media.Infrastructure.Services.Recordings;

public class RecordValidator(
  ISettingRepository settingRepository,
  ICoverRepository coverRepository,
  IAiSuggester suggester,
  IAiSettingsService aiSettings,
  ILogger<RecordValidator> logger) : IRecordValidator
{
  private UploadValidation Rules => UploadValidation.Parse(settingRepository.Get(UploadValidation.SettingKey, string.Empty));

  public IDictionary<string, string> Validate(RecordTags tags) => Rules.InvalidFields(tags);

  public string? ValidateFile(string path, AudioProbe? probe)
  {
    RecordTags tags;
    try
    {
      using var file = TagLib.File.Create(path);
      tags = file.RecordTags(probe);
    }
    catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
    {
      return RecordErrors.Format;
    }

    var rules = Rules;
    return FirstError(rules, tags) ?? ValidateName(rules, Path.GetFileName(path));
  }

  public string? ValidateUpload(RecordTags tags) => FirstError(Rules, tags);

  private string? FirstError(UploadValidation rules, RecordTags tags)
  {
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

    return errors.Values.FirstOrDefault();
  }

  public UploadDefaults Defaults(string? genre, string? artist, string? album)
  {
    var cover = coverRepository.Match(genre, artist, album);
    return new(cover != null, suggester.CreatesTitle(genre, aiSettings.Current()), cover == null ? null : coverRepository.Find(cover)?.CoverId, cover);
  }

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
