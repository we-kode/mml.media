namespace Media.Application.Models.Options;

/// <summary>
/// Colors of a theme of the share pages as hex values, named like the roles of the color scheme of the app. The defaults are the colors
/// of the light theme of the WeKoDe design system, which the default app uses.
/// </summary>
public class ShareColors
{
  /// <summary>
  /// Background of the pages and of the records in the list of the player.
  /// </summary>
  public string Surface { get; set; } = "#F8F9FC";

  /// <summary>
  /// Text on the background.
  /// </summary>
  public string OnSurface { get; set; } = "#191C20";

  /// <summary>
  /// Background of the card.
  /// </summary>
  public string SurfaceContainerHighest { get; set; } = "#E1E2E8";

  /// <summary>
  /// Secondary text.
  /// </summary>
  public string OnSurfaceVariant { get; set; } = "#43474E";

  /// <summary>
  /// Buttons and the animation.
  /// </summary>
  public string Primary { get; set; } = "#0E42A0";

  /// <summary>
  /// Text on buttons.
  /// </summary>
  public string OnPrimary { get; set; } = "#FFFFFF";

  /// <summary>
  /// Background of the record count, the listen button and the playing record.
  /// </summary>
  public string PrimaryContainer { get; set; } = "#D8E2FF";

  /// <summary>
  /// Text on the record count, the listen button and the playing record.
  /// </summary>
  public string OnPrimaryContainer { get; set; } = "#001A41";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string Outline { get; set; } = "#686C74";
}
