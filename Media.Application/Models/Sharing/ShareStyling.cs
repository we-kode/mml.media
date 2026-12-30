using System.Collections.Generic;

namespace Media.Application.Models.Sharing;

/// <summary>
/// Title and colors of the public share pages, read from the file <c>styling.json</c>. The defaults are the title of the default mobile app and
/// the colors of the WeKoDe design system, which the app uses by default, so the pages look like the app.
/// </summary>
public class ShareStyling
{
  /// <summary>
  /// The title of the app per language. The entry <c>Default</c> is used for other languages.
  /// </summary>
  public Dictionary<string, string> Title { get; set; } = new()
  {
    ["Default"] = "Meine Mediathek",
    ["de"] = "Meine Mediathek",
    ["en"] = "My Media Lib",
    ["ru"] = "Моя Медиятека",
    ["uk"] = "Моя медіатека",
  };

  /// <summary>
  /// The colors of the light theme.
  /// </summary>
  public ShareColors Light { get; set; } = new();

  /// <summary>
  /// The colors of the dark theme.
  /// </summary>
  public ShareColors Dark { get; set; } = new()
  {
    Surface = "#111318",
    OnSurface = "#E1E2E8",
    SurfaceContainer = "#1D2024",
    SurfaceContainerHigh = "#282A2F",
    SurfaceContainerHighest = "#33353A",
    OnSurfaceVariant = "#C3C6CF",
    Primary = "#B3C6E8",
    OnPrimary = "#002E69",
    PrimaryContainer = "#004494",
    OnPrimaryContainer = "#D8E2FF",
    SecondaryContainer = "#3B4858",
    OnSecondaryContainer = "#D7E3F7",
    Outline = "#8D9199",
  };
}
