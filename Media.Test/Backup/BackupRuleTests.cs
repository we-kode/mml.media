using Media.API.Contracts.Backup;
using Media.API.Controllers.Backup;
using Media.API.Services.ClientAccess;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Backup;
using Media.Application.Contracts.Services.Backup;
using Media.Application.Extensions;
using Media.Application.Models;
using Media.Application.Models.Backup;
using Media.Application.Models.Library;
using Media.Application.Types.Backup;
using Media.Infrastructure.Services.Backup;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Media.Test.Backup;

public class BackupRuleTests
{
  private static readonly BackupValues Values = new(new DateOnly(2024, 5, 11), 106, 2, "Pfingsten", "Thema", "Titel", "Chor", "Album", "Deutsch", "R_0001");

  private static BackupPart Part(BackupPartType type, int? digits = null, BackupDateName? name = null, string? fallback = null) =>
    new() { Type = type, Digits = digits, Name = name, Fallback = fallback };

  private static BackupPart T(string text) => new() { Type = BackupPartType.Text, Text = text };

  private static readonly BackupPart[] ShortDate = [Part(BackupPartType.Year, 2), Part(BackupPartType.Month, 2), Part(BackupPartType.Day, 2)];

  private static readonly BackupPart[] ShortName = [.. ShortDate, T("-"), Part(BackupPartType.TrackNumber, 3), T("_"), Part(BackupPartType.Genre)];

  private static BackupRule Rule(IReadOnlyList<BackupPart> fileName, params BackupPart[][] folders) => new() { Folders = folders, FileName = fileName, Language = "de" };

  private static string Name(BackupValues values, params BackupPart[] parts) => Rule(parts).CreatePath(values);

  public static TheoryData<string, string> Examples => new()
  {
    { "day", "240511/240511-106_Thema.mp3" },
    { "subfolder", "240511/2/240511-106_Thema.mp3" },
    { "session", "24051102/240511-106_Thema.mp3" },
    { "spaces", "2024/05 Mai/2024 05 11 106 Thema.mp3" },
    { "other", "11.05.2024 Samstag/106 - Titel (Chor).mp3" },
    { "flat", "Titel.mp3" },
  };

  [Theory]
  [MemberData(nameof(Examples))]
  public void CreatePath_SupportsAnyScheme(string example, string expected)
  {
    var rule = example switch
    {
      "day" => Rule(ShortName, ShortDate),
      "subfolder" => Rule(ShortName, ShortDate, [Part(BackupPartType.Session)]),
      "session" => Rule(ShortName, [.. ShortDate, Part(BackupPartType.Session, 2)]),
      "spaces" => Rule([Part(BackupPartType.Year), T(" "), Part(BackupPartType.Month, 2), T(" "), Part(BackupPartType.Day, 2), T(" "), Part(BackupPartType.TrackNumber, 3), T(" "), Part(BackupPartType.Genre)],
        [Part(BackupPartType.Year)], [Part(BackupPartType.Month, 2), T(" "), Part(BackupPartType.Month, name: BackupDateName.Long)]),
      "other" => Rule([Part(BackupPartType.TrackNumber), T(" - "), Part(BackupPartType.Title), T(" ("), Part(BackupPartType.Artist), T(")")],
        [Part(BackupPartType.Day, 2), T("."), Part(BackupPartType.Month, 2), T("."), Part(BackupPartType.Year), T(" "), Part(BackupPartType.Weekday)]),
      _ => Rule([Part(BackupPartType.Title)]),
    };

    Assert.True(rule.IsValid());
    Assert.Equal(expected, rule.CreatePath(Values));
    Assert.Equal(expected, JsonSerializer.Deserialize<BackupRule>(JsonSerializer.Serialize(rule, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!.CreatePath(Values));
  }

  [Theory]
  [InlineData(6, "006")]
  [InlineData(42, "042")]
  [InlineData(106, "106")]
  [InlineData(1000, "1000")]
  [InlineData(12345, "12345")]
  public void TrackNumber_IsFilledButNeverCut(int number, string expected) =>
    Assert.Equal($"{expected}.mp3", Name(Values with { TrackNumber = number }, Part(BackupPartType.TrackNumber, 3)));

  [Fact]
  public void EveryPart_HasAValue()
  {
    foreach (var type in Enum.GetValues<BackupPartType>().Where(t => t != BackupPartType.Text))
    {
      Assert.NotEqual("record.mp3", Name(Values, Part(type)));
    }

    Assert.Equal("Pfingsten-Album-Deutsch-R_0001.mp3", Name(Values, Part(BackupPartType.SessionName), T("-"), Part(BackupPartType.Album), T("-"), Part(BackupPartType.Language), T("-"), Part(BackupPartType.FileName)));
  }

  [Theory]
  [InlineData("de", "Mai Samstag Sa")]
  [InlineData("en", "May Saturday Sat")]
  [InlineData("ru", "май суббота сб")]
  [InlineData("uk", "травень субота сб")]
  public void NamesOfDates_UseTheLanguage(string language, string expected)
  {
    var rule = Rule([Part(BackupPartType.Month, name: BackupDateName.Long), T(" "), Part(BackupPartType.Weekday), T(" "), Part(BackupPartType.Weekday, name: BackupDateName.Short)]) with { Language = language };
    Assert.Equal($"{expected}.mp3", rule.CreatePath(Values));
  }

  [Fact]
  public void MissingValues_AreLeftOutWithTheTextInFront()
  {
    var empty = new BackupValues(new DateOnly(2024, 5, 11), 6);

    Assert.Equal("240511/240511-006.mp3", Rule(ShortName, ShortDate, [Part(BackupPartType.Session)]).CreatePath(empty));
    Assert.Equal("240511.mp3", Name(empty with { TrackNumber = 0 }, ShortName));
    Assert.Equal("6 - Titel.mp3", Name(empty with { Title = "Titel" }, Part(BackupPartType.TrackNumber), T(" - "), Part(BackupPartType.Title), T(" ("), Part(BackupPartType.Artist), T(")")));
    Assert.Equal("6 Titel.mp3", Name(empty with { Title = "Titel" }, Part(BackupPartType.TrackNumber), T(" ["), Part(BackupPartType.Genre), T("] "), Part(BackupPartType.Title)));
    Assert.Equal("6_Unbekannt.mp3", Name(empty with { Genre = " " }, Part(BackupPartType.TrackNumber), T("_"), Part(BackupPartType.Genre, fallback: "Unbekannt")));
    Assert.Equal("record.mp3", Name(empty, Part(BackupPartType.Genre)));
  }

  [Fact]
  public void Values_AreWrittenInTheChosenWay()
  {
    var values = Values with { Title = "Über den Weg" };
    Assert.Equal("ÜBER_DEN_WEG.mp3", Name(values, new BackupPart { Type = BackupPartType.Title, Case = BackupLetterCase.Upper, Space = "_" }));
    Assert.Equal("überdenweg.mp3", Name(values, new BackupPart { Type = BackupPartType.Title, Case = BackupLetterCase.Lower, Space = string.Empty }));
  }

  [Theory]
  [InlineData("../../etc/passwd", "-..-etc-passwd.mp3")]
  [InlineData("..", "record.mp3")]
  [InlineData("a/b\\c:d|e", "a-b-c-d-e.mp3")]
  [InlineData("Wer bin ich?\n", "Wer bin ich.mp3")]
  [InlineData(".mml-backup", "mml-backup.mp3")]
  [InlineData("Ende... ", "Ende.mp3")]
  [InlineData("con", "_con.mp3")]
  [InlineData("LPT1.a", "_LPT1.a.mp3")]
  [InlineData("COM¹", "_COM¹.mp3")]
  [InlineData("Господь", "Господь.mp3")]
  [InlineData("U\u0308ber", "Über.mp3")]
  public void Names_AreValidOnEverySystem(string title, string expected)
  {
    Assert.Equal(expected, Name(Values with { Title = title }, Part(BackupPartType.Title)));
    Assert.Equal(2, Rule([Part(BackupPartType.TrackNumber)], [T("x"), Part(BackupPartType.Title)]).CreatePath(Values with { Title = title }).Split('/').Length);
  }

  [Fact]
  public void NoValue_LeavesTheFolder()
  {
    string[] pieces = ["..", ".", "/", "\\", ":", " ", "\0", "\n", "~", "%2e%2e%2f", "C:", "\uFF0F", "\u2215", "\uFF0E", "\u200B", "\u202E", "\uD800", "a", "CON", "COM\u00B9", "$(id)", "\u00A0"];
    var random = new Random(1);
    string Next() => string.Concat(Enumerable.Range(0, random.Next(0, 7)).Select(_ => pieces[random.Next(pieces.Length)]));
    BackupPart[] parts = [Part(BackupPartType.Title), T("."), Part(BackupPartType.Genre), T(".."), new BackupPart { Type = BackupPartType.Artist, Space = "..", Fallback = ".." }];
    var root = System.IO.Path.GetFullPath("backup");
    for (var i = 0; i < 50000; i++)
    {
      var rule = Rule(parts, [parts[0]], [parts[1]], [parts[3], parts[2]], [parts[4]]);
      var path = rule.CreatePath(Values with { Title = Next(), Genre = Next(), Artist = Next() });

      Assert.StartsWith(root + System.IO.Path.DirectorySeparatorChar, System.IO.Path.GetFullPath(System.IO.Path.Combine(root, path)));
      Assert.DoesNotContain(path.Split('/'), name => name.Length == 0 || name[0] is '.' or ' ' || name[^1] is '.' or ' ' || !name.All(FileNameExtensions.IsValidInFileName));
    }
  }

  [Fact]
  public void LongNames_AreShortened()
  {
    var name = Name(Values with { Title = string.Concat(Enumerable.Repeat("ü👍", 100)) }, Part(BackupPartType.Title));
    Assert.InRange(Encoding.UTF8.GetByteCount(name), 200, 240);
    Assert.StartsWith("ü👍ü👍", name);
  }

  [Theory]
  [InlineData("""{"fileName":[]}""", false)]
  [InlineData("""{"fileName":[null]}""", false)]
  [InlineData("""{"fileName":null}""", false)]
  [InlineData("""{"folders":null,"fileName":[{"type":"Title"}]}""", false)]
  [InlineData("""{"folders":[null],"fileName":[{"type":"Title"}]}""", false)]
  [InlineData("""{"fileName":[{"type":"Text","text":"a/b"}]}""", false)]
  [InlineData("""{"fileName":[{"type":"Text"}]}""", false)]
  [InlineData("""{"fileName":[{"type":"Title","fallback":".."},{"type":"Genre","space":"\\"}]}""", false)]
  [InlineData("""{"fileName":[{"type":99}]}""", false)]
  [InlineData("""{"fileName":[{"type":"Year","digits":3}]}""", false)]
  [InlineData("""{"fileName":[{"type":"TrackNumber","digits":1000000}]}""", false)]
  [InlineData("""{"language":"xx-unknown","fileName":[{"type":"Title"}]}""", false)]
  [InlineData("""{"language":"","fileName":[{"type":"Title"}]}""", false)]
  [InlineData("""{"fileName":[{"type":"Title"}]}""", true)]
  public void Rule_IsValidated(string json, bool expected) =>
    Assert.Equal(expected, JsonSerializer.Deserialize<BackupRule>(json, JsonSerializerOptions.Web)!.IsValid());

  [Fact]
  public void LongTexts_AreAllowedAndOnlyTheNameOfTheFileIsShortened()
  {
    var text = new string('ä', 300);
    var rule = Rule([T(text)], [T(text[..110])]);
    Assert.True(rule.IsValid());
    var path = rule.CreatePath(Values);
    Assert.True(path.IsBackupPath());
    Assert.StartsWith($"{text[..110]}/{text[..110]}", path);
    Assert.Equal(text, UploadBackup.Parse($$"""{"sessionName":"{{text}}"}""")!.SessionName);
  }

  [Theory]
  [InlineData("a/b.mp3", true)]
  [InlineData("a/b (2).mp3", true)]
  [InlineData("a/b (17).mp3", true)]
  [InlineData("a/b (x).mp3", false)]
  [InlineData("a/b ().mp3", false)]
  [InlineData("a/b (.mp3", false)]
  [InlineData("a/b2.mp3", false)]
  [InlineData("b.mp3", false)]
  public void Variants_AreRecognized(string path, bool expected)
  {
    Assert.Equal(expected, path.IsVariantOf("a/b.mp3"));
    Assert.All("a/b.mp3".Variants().Take(5), variant => Assert.True(variant.IsVariantOf("a/b.mp3")));
  }

  [Theory]
  [InlineData("a/b.mp3", true)]
  [InlineData("b.MP3", true)]
  [InlineData("a/b.wav", false)]
  [InlineData("../b.mp3", false)]
  [InlineData("/b.mp3", false)]
  [InlineData("a\\b.mp3", false)]
  [InlineData("", false)]
  public void BackupPaths_AreValidated(string path, bool expected) => Assert.Equal(expected, path.IsBackupPath());

  [Fact]
  public void SimilarNames_AreRecognized()
  {
    Assert.True(Rule(ShortName, [Part(BackupPartType.Session)]).Uses(BackupPartType.Session));
    Assert.False(Rule(ShortName).Uses(BackupPartType.Session));
    Assert.True(Rule([Part(BackupPartType.Year), Part(BackupPartType.Genre)]).HasSimilarNames());
    Assert.False(Rule(ShortName).HasSimilarNames());
  }

  [Fact]
  public void Settings_AreSavedAndUsedByThePreview()
  {
    var stored = string.Empty;
    var repository = new Mock<ISettingRepository>();
    repository.Setup(r => r.Get(BackupSettings.SettingKey, It.IsAny<string>())).Returns(() => stored);
    repository.Setup(r => r.Save(BackupSettings.SettingKey, It.IsAny<string>())).Callback((string _, string value) => stored = value);
    var controller = new BackupController(new BackupService(Mock.Of<IBackupTarget>(), repository.Object), Mock.Of<IBackupRepository>(), Mock.Of<IRecordBackupService>(), null!, Mock.Of<IAuthorizationClient>());

    Assert.Equal("2024-05-11/106 Titel.mp3", controller.Preview(new BackupPreviewRequest(Values)).Value!.Path);
    Assert.IsType<BadRequestResult>(controller.Save(new BackupSettings { Rule = Rule([]) }));
    Assert.IsType<BadRequestResult>(controller.Preview(new BackupPreviewRequest(Values, Rule([]))).Result);
    Assert.Empty(stored);

    Assert.IsType<OkResult>(controller.Save(new BackupSettings { Rule = Rule(ShortName, ShortDate) }));
    Assert.Equal("240511/240511-106_Thema.mp3", controller.Preview(new BackupPreviewRequest(Values)).Value!.Path);

    stored = "damaged";
    Assert.True(controller.Settings().Rule.IsValid());
  }
}
