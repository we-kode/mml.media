using Media.API.Controllers;
using Media.API.Services;
using Media.Application.Constants;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test;

public sealed class RecordValidatorTests : IDisposable
{
  private static readonly RecordTags Empty = new(null, null, null, null, null, 0, false);
  private readonly Mock<ISettingRepository> settings = new();
  private readonly Mock<ICoverRepository> covers = new();
  private readonly Mock<IAiSuggester> suggester = new();
  private readonly string folder = Directory.CreateTempSubdirectory("mml-validator-").FullName;

  public void Dispose() => Directory.Delete(folder, recursive: true);

  private RecordValidator Create(string setting)
  {
    settings.Setup(s => s.Get(UploadValidation.SettingKey, It.IsAny<string>())).Returns(setting);
    return new RecordValidator(settings.Object, covers.Object, suggester.Object, Mock.Of<IAiSettingsService>(a => a.Current() == new AiConfiguration()), NullLogger<RecordValidator>.Instance);
  }

  // an ID3v2.3 tag with text frames, followed by silent MP3 frames
  private string Mp3(string name, params (string Frame, string Text)[] frames)
  {
    var content = frames.SelectMany(f =>
    {
      byte[] text = [0, .. Encoding.Latin1.GetBytes(f.Text)];
      return (byte[])[.. Encoding.ASCII.GetBytes(f.Frame), 0, 0, 0, (byte)text.Length, 0, 0, .. text];
    }).ToArray();
    byte[] silence = [0xFF, 0xFB, 0x90, 0x64, .. new byte[413]];
    var path = Path.Combine(folder, name);
    File.WriteAllBytes(path, [.. Encoding.ASCII.GetBytes("ID3"), 3, 0, 0, 0, 0, (byte)(content.Length >> 7), (byte)(content.Length & 0x7F), .. content, .. Enumerable.Repeat(silence, 10).SelectMany(b => b)]);
    return path;
  }

  // the same cases as in the admin app
  [Theory]
  [InlineData("", "genre", null, null)]
  [InlineData("no json", "genre", null, null)]
  [InlineData("""{"validateArtist":"required"}""", "artist", " ", RecordErrors.Artist)]
  [InlineData("""{"validateArtist":"doNotValidate"}""", "artist", null, null)]
  [InlineData("""{"validateTrackNumber":"required"}""", "number", null, RecordErrors.Number)]
  [InlineData("""{"validateCover":"required"}""", "cover", null, RecordErrors.Cover)]
  [InlineData("""{"validateLanguage":"required"}""", "language", null, RecordErrors.Language)]
  [InlineData("""{"validateLanguage":"validate"}""", "language", "de", null)]
  [InlineData("""{"validateLanguage":"validate"}""", "language", "xyz", RecordErrors.Language)]
  [InlineData("""{"validateLanguage":"validate"}""", "language", "Unbekannt", RecordErrors.Language)]
  [InlineData("""{"validateGenre":"validate","genres":"Sermon, Song"}""", "genre", null, null)]
  [InlineData("""{"validateGenre":"validate","genres":"Sermon, Song"}""", "genre", "song", null)]
  [InlineData("""{"validateGenre":"validate","genres":"Sermon, Song"}""", "genre", "Other", RecordErrors.Genres)]
  [InlineData("""{"validateAlbum":"required","albums":""}""", "album", "Any", null)]
  [InlineData("""{"validateAlbum":"required","albums":""}""", "album", "", RecordErrors.Album)]
  public void Validate_FollowsTheSetting(string setting, string field, string? value, string? expected)
  {
    var tags = field switch
    {
      "artist" => Empty with { Artist = value },
      "language" => Empty with { Language = value },
      "genre" => Empty with { Genre = value },
      "album" => Empty with { Album = value },
      _ => Empty,
    };

    Assert.Equal(expected, Create(setting).Validate(tags).TryGetValue(field, out var error) ? error : null);
  }

  [Fact]
  public void ReplaceAcceptedName_KeepsAllOtherValues()
  {
    var rules = UploadValidation.Parse("""{"validateGenre":"doNotValidate","genres":"Song, Sermon","albums":"Any","validationErrors":["x"],"new":{"a":1}}""");

    Assert.False(rules.ReplaceAcceptedName(Media.Application.Types.LibraryType.Artists, "Song", "Hymn"));
    Assert.True(rules.ReplaceAcceptedName(Media.Application.Types.LibraryType.Genres, "song", "Hymn"));

    Assert.Equal("""{"validateGenre":"doNotValidate","albums":"Any","genres":"Hymn,Sermon","validationErrors":["x"],"new":{"a":1}}""", rules.ToSetting());
  }

  [Fact]
  public void ValidateFile_ChecksTheTags()
  {
    var validator = Create("""{"validateTitle":"required","validateGenre":"required","genres":"Song","validateTrackNumber":"required"}""");

    Assert.Null(validator.ValidateFile(Mp3("a.mp3", ("TIT2", "Title"), ("TCON", "Song"), ("TRCK", "3"))));
    Assert.Equal(RecordErrors.Genres, validator.ValidateFile(Mp3("b.mp3", ("TIT2", "Title"), ("TCON", "Other"), ("TRCK", "3"))));
    Assert.Equal(RecordErrors.Number, validator.ValidateFile(Mp3("c.mp3", ("TIT2", "Title"), ("TCON", "Song"))));
  }

  [Fact]
  public void ValidateFile_AcceptsTagsAddedAfterTheUpload()
  {
    var validator = Create("""{"validateTitle":"required","validateCover":"required"}""");
    var path = Mp3("a.mp3", ("TCON", "Song"), ("TPE1", "Choir"));
    Assert.Equal(RecordErrors.Title, validator.ValidateFile(path));

    suggester.Setup(s => s.CreatesTitle("Song", It.IsAny<AiConfiguration>())).Returns(true);
    Assert.Equal(RecordErrors.Cover, validator.ValidateFile(path));

    covers.Setup(c => c.Match("Song", "Choir", null)).Returns("default.jpg");
    Assert.Null(validator.ValidateFile(path));
  }

  [Theory]
  [InlineData("^\\\\d{6}-", "240101-a.mp3", null)]
  [InlineData("^\\\\d{6}-", "a.mp3", RecordErrors.FileName)]
  [InlineData("(", "a.mp3", null)]
  [InlineData("^(a+)+$", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.mp3", RecordErrors.FileName)]
  public void ValidateFile_ChecksTheFileName(string format, string name, string? expected)
  {
    Assert.Equal(expected, Create($"{{\"fileNameTemplate\":\"{format}\"}}").ValidateFile(Mp3(name)));
  }

  [Theory]
  [InlineData("""{"fileNameTemplate":"("}""", false)]
  [InlineData("""{"fileNameTemplate":"(.*)"}""", true)]
  [InlineData("{}", true)]
  public async Task Setting_RejectsInvalidFormats(string value, bool accepted)
  {
    var controller = new SettingsController(settings.Object, new ConfigurationBuilder().Build(), new Mock<IAuthorizationClient>().GrantAll().Object)
    {
      ControllerContext = new ControllerContext { HttpContext = TestEnvironment.AdminContext() },
    };

    var result = await controller.Post(UploadValidation.SettingKey, new API.Contracts.ValueRequest { Value = value });

    Assert.Equal(accepted ? typeof(OkResult) : typeof(BadRequestResult), result.GetType());
  }

  [Theory]
  [InlineData(RecordErrors.Genre)]
  [InlineData(null)]
  public async Task Upload_RejectsAndDeletesInvalidFiles(string? error)
  {
    var name = $"{Guid.NewGuid():N}.mp3";
    var path = Path.Combine("/tmp/records", name);
    var index = new Mock<IIndexService>();
    var context = TestEnvironment.AdminContext();
    context.Request.Form = new FormCollection(
      new() { ["LastModifiedDate"] = "2024-01-01" },
      new FormFileCollection { new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "file", name) });
    var controller = new UploadController(
      index.Object,
      Mock.Of<IAudioInspector>(i => i.IsMp3(It.IsAny<Stream>())),
      Mock.Of<IGroupRepository>(),
      new Mock<IAuthorizationClient>().GrantAll().Object,
      Mock.Of<IRecordValidator>(v => v.ValidateFile(It.IsAny<string>()) == error),
      NullLogger<UploadController>.Instance)
    {
      ControllerContext = new ControllerContext { HttpContext = context },
    };

    try
    {
      var result = await controller.Post();

      Assert.Equal(error, (result as BadRequestObjectResult)?.Value);
      Assert.Equal(error == null, File.Exists(path));
      index.Verify(i => i.IndexFile(name, It.IsAny<DateTime>(), It.IsAny<List<Guid>>()), Times.Exactly(error == null ? 1 : 0));
    }
    finally
    {
      File.Delete(path);
    }
  }
}
