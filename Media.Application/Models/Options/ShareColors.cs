namespace Media.Application.Models.Options;

/// <summary>
/// Colors of a theme of the share pages as hex values, named like the roles of the color scheme of the app. The defaults are the colors
/// of the light theme of the WeKoDe design system, which the default app uses.
/// </summary>
public class ShareColors
{
  /// <summary>
  /// Background of the pages.
  /// </summary>
  public string Surface { get; set; } = "#F8F9FC";

  /// <summary>
  /// Text on the background.
  /// </summary>
  public string OnSurface { get; set; } = "#191C20";

  /// <summary>
  /// Background of the records in the list of the player.
  /// </summary>
  public string SurfaceContainer { get; set; } = "#ECEEF4";

  /// <summary>
  /// Background of the card.
  /// </summary>
  public string SurfaceContainerHigh { get; set; } = "#E6E8EE";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string SurfaceContainerHighest { get; set; } = "#E1E2E8";

  /// <summary>
  /// Secondary text.
  /// </summary>
  public string OnSurfaceVariant { get; set; } = "#43474E";

  /// <summary>
  /// Animation, text buttons and the focus ring.
  /// </summary>
  public string Primary { get; set; } = "#0E42A0";

  /// <summary>
  /// Background of the record count, the buttons and the playing record.
  /// </summary>
  public string SecondaryContainer { get; set; } = "#D7E3F7";

  /// <summary>
  /// Text on the record count, the buttons and the playing record.
  /// </summary>
  public string OnSecondaryContainer { get; set; } = "#101C2B";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string OnPrimary { get; set; } = "#FFFFFF";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string PrimaryContainer { get; set; } = "#D8E2FF";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string OnPrimaryContainer { get; set; } = "#001A41";

  /// <summary>
  /// Not used by the pages. Kept, so existing styling files stay valid.
  /// </summary>
  public string Outline { get; set; } = "#686C74";
}
