using Media.Application.Models.Sharing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;

namespace Media.API.Services.Sharing;

/// <summary>
/// Creates the public pages of share links. The pages are the same for all links and contain no titles of records, the player loads them
/// only when the user starts listening. Title and colors
/// are those of the app, see <see cref="ShareStyling"/>.
/// </summary>
/// <param name="styling">Title and colors of the pages.</param>
public class SharePages(ShareStyling styling)
{
  private static readonly Dictionary<string, string[]> Texts = new()
  {
    ["downloadTitle"] = ["Your download is ready", "Ihr Download ist bereit", "Ваша загрузка готова", "Ваше завантаження готове"],
    ["downloadCount"] = ["Recordings: {n}", "Aufnahmen: {n}", "Записей: {n}", "Записів: {n}"],
    ["downloadText"] = ["A single recording is downloaded as audio file, several recordings as ZIP archive.", "Eine einzelne Aufnahme wird als Audiodatei geladen, mehrere Aufnahmen als ZIP-Archiv.", "Одна запись скачивается как аудиофайл, несколько записей как ZIP-архив.", "Один запис завантажується як аудіофайл, кілька записів — як ZIP-архів."],
    ["downloadSingleUse"] = ["This is a single-use link. It becomes invalid after the download.", "Das ist ein Einmal-Link. Er wird nach dem Download ungültig.", "Это одноразовая ссылка. После загрузки она станет недействительной.", "Це одноразове посилання. Після завантаження воно стане недійсним."],
    ["downloadMultiUse"] = ["The link can be used several times until it expires.", "Der Link kann bis zum Ablauf mehrfach verwendet werden.", "Ссылку можно использовать несколько раз до истечения срока.", "Посилання можна використовувати кілька разів до завершення терміну дії."],
    ["downloadValidUntil"] = ["Valid until {date} ({left})", "Gültig bis {date} ({left})", "Действительна до {date} ({left})", "Дійсне до {date} ({left})"],
    ["listenSingleUse"] = ["Listening uses up this single-use link. Afterwards the recordings can only be played on this page as long as it stays open, and they can no longer be downloaded.", "Das Anhören verbraucht diesen Einmal-Link. Danach können die Aufnahmen nur noch auf dieser Seite abgespielt werden, solange sie geöffnet bleibt, und nicht mehr heruntergeladen werden.", "Прослушивание использует эту одноразовую ссылку. После этого записи можно слушать только на этой странице, пока она открыта, а скачать их уже нельзя.", "Прослуховування використовує це одноразове посилання. Після цього записи можна слухати лише на цій сторінці, доки вона відкрита, і завантажити їх уже не можна."],
    ["track"] = ["Recording {n}", "Aufnahme {n}", "Запись {n}", "Запис {n}"],
    ["listen"] = ["Listen", "Anhören", "Слушать", "Слухати"],
    ["download"] = ["Download", "Herunterladen", "Скачать", "Завантажити"],
    ["invalidTitle"] = ["This link is no longer valid", "Dieser Link ist nicht mehr gültig", "Эта ссылка больше недействительна", "Це посилання більше не дійсне"],
    ["invalidText"] = ["The link has expired or was already used. Please ask the sender for a new link.", "Der Link ist abgelaufen oder wurde bereits verwendet. Bitten Sie den Absender um einen neuen Link.", "Срок действия ссылки истёк или она уже использована. Попросите отправителя прислать новую ссылку.", "Термін дії посилання минув або його вже використано. Попросіть відправника надіслати нове посилання."],
    ["openTitle"] = ["Opening {app}", "{app} wird geöffnet", "Открывается {app}", "Відкривається {app}"],
    ["openText"] = ["If the app does not open, press the button. The app must be installed and set up for this server.", "Falls sich die App nicht öffnet, tippen Sie auf die Schaltfläche. Die App muss installiert und für diesen Server eingerichtet sein.", "Если приложение не открылось, нажмите кнопку. Приложение должно быть установлено и настроено для этого сервера.", "Якщо застосунок не відкрився, натисніть кнопку. Застосунок має бути встановлений і налаштований для цього сервера."],
    ["open"] = ["Open app", "App öffnen", "Открыть приложение", "Відкрити застосунок"],
  };

  private static readonly string Page = Load("SharePage.html");

  /// <summary>
  /// Creates the page, which starts the download of the records of a link. If listening is allowed, the page also offers a player with a
  /// list of the records, whose titles are only loaded when the user starts listening.
  /// </summary>
  /// <param name="count">Number of the records of the link.</param>
  /// <param name="singleUse">True, if the link can be used only once.</param>
  /// <param name="expiresAt">Date when the link expires.</param>
  /// <param name="listenToken">Secret token of the link, if its records can be listened to on the page; otherwise null.</param>
  /// <returns>The html of the page.</returns>
  public string Download(int count, bool singleUse, DateTime expiresAt, string? listenToken = null)
  {
    var listen = listenToken != null;
    return Create($"""
      {Text("downloadTitle", "h1")}
      {Text("downloadText", "p")}
      <span class="count" data-i="downloadCount" data-n="{count}">{Texts["downloadCount"][0].Replace("{n}", count.ToString(CultureInfo.InvariantCulture))}</span>
      <p class="validity" data-i="downloadValidUntil" data-exp="{Expiry(expiresAt)}"></p>
      {Text(singleUse ? "downloadSingleUse" : "downloadMultiUse", "p", "validity")}
      {(listen && singleUse ? Text("listenSingleUse", "p", "validity") : string.Empty)}
      {Player(count, singleUse, listenToken)}
      <div class="actions">
      {(listen ? $"""<button type="button" id="listen" class="text" data-i="listen">{Texts["listen"][0]}</button>""" : string.Empty)}
      <form method="post"><button type="submit" data-i="download">{Texts["download"][0]}</button></form>
      </div>
      """, listen ? PlayerScript : string.Empty);
  }

  /// <summary>
  /// Creates the page for links which are expired, used or unknown.
  /// </summary>
  /// <returns>The html of the page.</returns>
  public string Invalid()
  {
    return Create($"""
      {Text("invalidTitle", "h1")}
      {Text("invalidText", "p")}
      """, string.Empty);
  }

  /// <summary>
  /// Creates the page, which opens the app with the search or record of a link.
  /// </summary>
  /// <returns>The html of the page.</returns>
  public string Open()
  {
    return Create($"""
      {Text("openTitle", "h1")}
      {Text("openText", "p")}
      <a class="button" id="open" href="#" data-i="open">{Texts["open"][0]}</a>
      """, """
      var q=location.search?location.search+"&":"?";
      var u="mml://open"+q+"server="+encodeURIComponent(location.host);
      document.getElementById("open").href=u;
      location.href=u;
      """);
  }

  private static readonly string PlayerScript = Load("SharePlayer.js");

  private static string Load(string fileName)
  {
    using var stream = typeof(SharePages).Assembly.GetManifestResourceStream($"Media.API.Resources.{fileName}")!;
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd().TrimEnd();
  }

  private static string Player(int count, bool singleUse, string? token)
  {
    if (token == null)
    {
      return string.Empty;
    }

    var path = WebUtility.HtmlEncode(Uri.EscapeDataString(token));
    var tracks = Enumerable.Range(1, count).Select(n => string.Create(CultureInfo.InvariantCulture,
      $"""<li><button type="button"><span class="text"><span class="title" data-i="track" data-n="{n}">{Texts["track"][0].Replace("{n}", n.ToString(CultureInfo.InvariantCulture))}</span><span class="artist"></span></span><span class="eq" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></span></button></li>"""));
    return $"""
      <p id="gone" class="validity" data-i="invalidText" hidden>{WebUtility.HtmlEncode(Texts["invalidText"][0])}</p>
      <section id="player" data-src="../stream/{path}/"{(singleUse ? " data-single=\"1\"" : string.Empty)} hidden>
      <div class="bar"><audio controls preload="none"></audio></div>
      <ol class="tracks">{string.Concat(tracks)}</ol>
      </section>
      """;
  }

  private static string Expiry(DateTime expiresAt)
  {
    var utc = expiresAt.Kind == DateTimeKind.Local ? expiresAt.ToUniversalTime() : DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc);
    return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
  }

  private string Text(string key, string tag, string cssClass = "")
  {
    var attribute = cssClass.Length > 0 ? $" class=\"{cssClass}\"" : string.Empty;
    return $"<{tag}{attribute} data-i=\"{key}\">{WebUtility.HtmlEncode(Texts[key][0].Replace("{app}", styling.Title["Default"]))}</{tag}>";
  }

  private string Create(string body, string script)
  {
    var languages = new[] { "en", "de", "ru", "uk" };
    var texts = languages
      .Select((language, index) => (language, texts: Texts.ToDictionary(t => t.Key, t => t.Value[index])))
      .ToDictionary(l => l.language, l => l.texts);

    return Page
      .Replace("@@COLORS@@", Colors())
      .Replace("@@BODY@@", body)
      .Replace("@@SCRIPT@@", script)
      .Replace("@@TEXTS@@", Json(texts))
      .Replace("@@TITLES@@", Json(styling.Title))
      .Replace("@@APP@@", WebUtility.HtmlEncode(styling.Title["Default"]));
  }

  private static string Json(object value)
  {
    return JsonSerializer.Serialize(value).Replace("<", "\\u003c");
  }

  private string Colors()
  {
    return $":root{{{Variables(styling.Light)}}}@media (prefers-color-scheme:dark){{:root{{{Variables(styling.Dark)}}}}}";
  }

  private static string Variables(ShareColors colors)
  {
    return $"--wkd-sys-color-surface:{colors.Surface};--wkd-sys-color-on-surface:{colors.OnSurface};"
      + $"--wkd-sys-color-surface-container:{colors.SurfaceContainer};--wkd-sys-color-surface-container-high:{colors.SurfaceContainerHigh};"
      + $"--wkd-sys-color-on-surface-variant:{colors.OnSurfaceVariant};--wkd-sys-color-primary:{colors.Primary};"
      + $"--wkd-sys-color-secondary-container:{colors.SecondaryContainer};--wkd-sys-color-on-secondary-container:{colors.OnSecondaryContainer};";
  }
}
