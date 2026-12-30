using Media.API.Extensions;
using Media.API.Services.Sharing;
using Media.Application.Models.Sharing;
using System;
using System.IO;
using Xunit;

namespace Media.Test.Sharing;

public class SharePagesTests : IDisposable
{
  private readonly string folder = TestEnvironment.CreateTempFolder();

  public void Dispose()
  {
    Directory.Delete(folder, true);
    GC.SuppressFinalize(this);
  }

  private ShareStyling Load(string json)
  {
    var path = Path.Combine(folder, "styling.json");
    File.WriteAllText(path, json);
    return new ShareOptions { StylingPath = path }.LoadShareStyling();
  }

  [Fact]
  public void Default_UsesTitleAndColorsOfTheDefaultApp()
  {
    var page = new SharePages(new ShareStyling()).Download(3, true, new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    Assert.Contains("--wkd-sys-color-primary:#0E42A0;", page);
    Assert.Contains("--wkd-sys-color-primary:#B3C6E8;", page);
    Assert.Contains("<title>Meine Mediathek</title>", page);
  }

  [Fact]
  public void Default_ContainsTextsAndTitleInUkrainian()
  {
    var page = new SharePages(new ShareStyling()).Invalid();

    Assert.Contains("\"uk\":{\"downloadTitle\":", page);
    Assert.Contains("\"uk\":\"", page);
  }

  [Fact]
  public void MissingFile_UsesTheDefaults()
  {
    var page = new SharePages(new ShareOptions { StylingPath = Path.Combine(folder, "missing.json") }.LoadShareStyling()).Invalid();

    Assert.Contains("--wkd-sys-color-primary:#0E42A0;", page);
    Assert.Contains("<title>Meine Mediathek</title>", page);
  }

  [Theory]
  [InlineData("")]
  [InlineData("{ not json")]
  [InlineData("[1, 2]")]
  [InlineData("\"text\"")]
  public void UnreadableFile_UsesTheDefaults(string content)
  {
    var page = new SharePages(Load(content)).Download(1, true, DateTime.UtcNow);

    Assert.Contains("--wkd-sys-color-primary:#0E42A0;", page);
    Assert.Contains("<title>Meine Mediathek</title>", page);
  }

  [Fact]
  public void StylingFile_ReplacesTitleAndColors()
  {
    var appearance = Load("""
      {
        "title": { "default": "Chor Archiv", "en": "Choir Archive" },
        "colors": { "light": { "primary": "#112233" }, "dark": { "Primary": "#AABBCC" } }
      }
      """);

    var page = new SharePages(appearance).Open();

    Assert.Contains("<title>Chor Archiv</title>", page);
    Assert.Contains("\"en\":\"Choir Archive\"", page);
    Assert.Contains("\"de\":\"Meine Mediathek\"", page);
    Assert.Contains("--wkd-sys-color-primary:#112233;", page);
    Assert.Contains("--wkd-sys-color-primary:#AABBCC;", page);
    Assert.Contains("--wkd-sys-color-surface:#F8F9FC;", page);
  }

  [Theory]
  [InlineData("\"red\"")]
  [InlineData("\"#12345\"")]
  [InlineData("\"#112233;}</style><script>alert(1)</script>\"")]
  [InlineData("12")]
  public void StylingFile_IgnoresColorsWhichAreNoHexValues(string color)
  {
    var page = new SharePages(Load($$"""{ "colors": { "light": { "primary": {{color}} } } }""")).Download(1, true, DateTime.UtcNow);

    Assert.Contains("--wkd-sys-color-primary:#0E42A0;", page);
    Assert.DoesNotContain("alert(1)", page);
  }

  [Fact]
  public void StylingFile_WithoutTheNewRoles_UsesTheirDefaults()
  {
    var page = new SharePages(Load("""
      { "colors": { "light": { "surfaceContainerHighest": "#010203", "secondaryContainer": "#445566" } } }
      """)).Download(1, true, DateTime.UtcNow);

    Assert.Contains("--wkd-sys-color-surface-container-high:#E6E8EE;", page);
    Assert.Contains("--wkd-sys-color-surface-container-high:#282A2F;", page);
    Assert.Contains("--wkd-sys-color-surface-container:#ECEEF4;", page);
    Assert.Contains("--wkd-sys-color-secondary-container:#445566;", page);
    Assert.Contains("--wkd-sys-color-on-secondary-container:#D7E3F7;", page);
    Assert.DoesNotContain("#010203", page);
  }

  [Fact]
  public void StylingFile_TitlesAreEncoded()
  {
    var page = new SharePages(Load("""{ "title": { "default": "<b>Archive</b>", "de": "</script><i>" } }""")).Invalid();

    Assert.DoesNotContain("<b>Archive</b>", page);
    Assert.DoesNotContain("</script><i>", page);
    Assert.Contains("&lt;b&gt;Archive&lt;/b&gt;", page);
  }

  [Fact]
  public void Pages_ContainTheCountOnly()
  {
    var page = new SharePages(new ShareStyling()).Download(7, false, DateTime.UtcNow);

    Assert.Contains("data-n=\"7\"", page);
    Assert.Contains("Recordings: 7", page);
  }

  [Theory]
  [InlineData(true, "downloadSingleUse")]
  [InlineData(false, "downloadMultiUse")]
  public void DownloadPage_ShowsSingleUseAndExpiry(bool singleUse, string text)
  {
    var page = new SharePages(new ShareStyling()).Download(2, singleUse, new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    Assert.Contains($"data-i=\"{text}\"", page);
    Assert.Contains("data-exp=\"2030-01-02T03:04:05Z\"", page);
  }

  [Fact]
  public void DownloadPage_EncodesTheTokenOfThePlayer()
  {
    var page = new SharePages(new ShareStyling()).Download(1, false, DateTime.UtcNow, "a\"><script>");

    Assert.DoesNotContain("<script>\"", page);
    Assert.Contains("data-src=\"../stream/a%22%3E%3Cscript%3E/\"", page);
  }

  [Fact]
  public void DownloadPage_HasOnePlayerWithAListOfAllRecords()
  {
    var page = new SharePages(new ShareStyling()).Download(3, false, DateTime.UtcNow, "a");

    Assert.Equal(1, page.Split("<audio ").Length - 1);
    Assert.Equal(3, page.Split("<li>").Length - 1);
    Assert.Contains("data-i=\"track\" data-n=\"3\">Recording 3</span>", page);
    Assert.Contains("id=\"listen\"", page);
    Assert.DoesNotContain("data-single", page);
  }

  [Theory]
  [InlineData(true, "a", true)]
  [InlineData(false, "a", false)]
  [InlineData(true, null, false)]
  public void DownloadPage_HintsThatListeningUsesUpSingleUseLinks(bool singleUse, string? token, bool hint)
  {
    var page = new SharePages(new ShareStyling()).Download(1, singleUse, DateTime.UtcNow, token);

    Assert.Equal(hint, page.Contains("data-i=\"listenSingleUse\">Listening uses up this single-use link. Afterwards the recordings can only be played on this page as long as it stays open"));
    Assert.Equal(hint, page.Contains("data-single"));
    Assert.Equal(token != null, page.Contains("<audio "));
    Assert.Equal(token != null, page.Contains("id=\"listen\""));
    Assert.Contains("<form method=\"post\">", page);
  }
}
