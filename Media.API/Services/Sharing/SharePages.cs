using Media.Application.Models.Sharing;
using System;
using System.Collections.Generic;
using System.Globalization;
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

  private const string Page = """
    <!doctype html>
    <html lang="en">
    <head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
    <meta name="referrer" content="no-referrer">
    <meta name="robots" content="noindex,nofollow">
    <meta name="color-scheme" content="light dark">
    <title>@@APP@@</title>
    <style>
    @@COLORS@@
    :root{--wkd-space-1:.25rem;--wkd-space-2:.5rem;--wkd-space-3:.75rem;--wkd-space-4:1rem;--wkd-space-6:1.5rem;--wkd-space-8:2rem;
    --wkd-sys-shape-corner-extra-small:.25rem;--wkd-sys-shape-corner-medium:.75rem;--wkd-sys-shape-corner-extra-large:1.75rem;--wkd-sys-shape-corner-full:999rem;
    --wkd-sys-state-hover-state-layer-opacity:.08;--wkd-sys-state-focus-state-layer-opacity:.1;--wkd-sys-state-pressed-state-layer-opacity:.1;
    --wkd-sys-elevation-level1:0 .0625rem .125rem 0 rgba(0,0,0,.3),0 .0625rem .1875rem .0625rem rgba(0,0,0,.15);
    --wkd-motion-short:300ms cubic-bezier(.65,0,.35,1)}
    *{box-sizing:border-box}
    [hidden]{display:none!important}
    body{margin:0;min-height:100vh;min-height:100dvh;display:flex;align-items:center;justify-content:center;padding:max(var(--wkd-space-6),env(safe-area-inset-top)) max(var(--wkd-space-4),env(safe-area-inset-right)) max(var(--wkd-space-6),env(safe-area-inset-bottom)) max(var(--wkd-space-4),env(safe-area-inset-left));font:400 1rem/1.5 Roboto,"Roboto Flex",system-ui,-apple-system,sans-serif;letter-spacing:.0312em;color:var(--wkd-sys-color-on-surface);background:var(--wkd-sys-color-surface)}
    main{width:100%;max-width:35rem;padding:var(--wkd-space-8) var(--wkd-space-6) var(--wkd-space-6);text-align:center;background:var(--wkd-sys-color-surface-container-high);border-radius:var(--wkd-sys-shape-corner-extra-large)}
    @media (prefers-color-scheme:light){main{box-shadow:var(--wkd-sys-elevation-level1)}}
    .logo{display:flex;align-items:flex-end;justify-content:center;gap:.25rem;height:3.5rem;margin:0 auto var(--wkd-space-6)}
    .logo i{width:.75rem;border-radius:.375rem;background:var(--wkd-sys-color-primary)}
    .logo i:nth-child(1),.logo i:nth-child(5){height:3.5rem}.logo i:nth-child(2),.logo i:nth-child(4){height:2.59rem}.logo i:nth-child(3){height:1.75rem}
    h1{margin:0 0 var(--wkd-space-3);font-size:1.5rem;font-weight:400;line-height:1.3333;letter-spacing:0}
    p{margin:0 0 var(--wkd-space-3);color:var(--wkd-sys-color-on-surface-variant)}
    p.validity{font-size:.875rem;line-height:1.4286;letter-spacing:.0179em}
    .count{display:inline-block;margin:var(--wkd-space-1) 0 var(--wkd-space-4);padding:var(--wkd-space-1) var(--wkd-space-2);border-radius:var(--wkd-sys-shape-corner-extra-small);font-size:.75rem;font-weight:500;line-height:1.3333;letter-spacing:.0417em;color:var(--wkd-sys-color-on-secondary-container);background:var(--wkd-sys-color-secondary-container)}
    a.button,button{position:relative;display:inline-flex;align-items:center;justify-content:center;min-height:2.5rem;margin:var(--wkd-space-2) 0 var(--wkd-space-4);padding:var(--wkd-space-2) var(--wkd-space-6);border:0;border-radius:var(--wkd-sys-shape-corner-full);overflow:hidden;font:inherit;font-size:.875rem;font-weight:500;line-height:1.4286;letter-spacing:.0071em;color:var(--wkd-sys-color-on-secondary-container);text-decoration:none;cursor:pointer;background:var(--wkd-sys-color-secondary-container);transition:border-radius var(--wkd-motion-short)}
    a.button::after,button::after{content:"";position:absolute;inset:0;background:currentColor;opacity:0;transition:opacity var(--wkd-motion-short);pointer-events:none}
    a.button:hover::after,button:hover::after{opacity:var(--wkd-sys-state-hover-state-layer-opacity)}
    a.button:focus-visible::after,button:focus-visible::after{opacity:var(--wkd-sys-state-focus-state-layer-opacity)}
    a.button:active::after,button:active::after{opacity:var(--wkd-sys-state-pressed-state-layer-opacity)}
    a.button:active,.actions button:active{border-radius:var(--wkd-sys-shape-corner-medium)}
    a.button:focus-visible,button:focus-visible{outline:.125rem solid var(--wkd-sys-color-primary);outline-offset:.125rem}
    button.text{color:var(--wkd-sys-color-primary);background:transparent}
    button:disabled{cursor:default;opacity:.38}
    .actions{display:flex;flex-wrap:wrap;justify-content:center;gap:var(--wkd-space-2);margin:var(--wkd-space-2) 0 var(--wkd-space-4)}
    .actions form,.actions button{margin:0}
    #player{margin:0 0 var(--wkd-space-4);text-align:left}
    body.listening{height:100vh;height:100dvh}
    body.listening main{display:flex;flex-direction:column;max-height:100%;overflow-y:auto}
    body.listening main>*{flex-shrink:0}
    body.listening main>.logo{display:none}
    body.listening .count{align-self:center}
    body.listening #player{display:flex;flex-direction:column;flex:1 1 auto;min-height:0}
    body.listening ol.tracks{flex:1 1 auto;min-height:10rem;overflow-y:auto;overscroll-behavior:contain}
    #player .bar{padding:var(--wkd-space-3) 0}
    audio{display:block;width:100%}
    ol.tracks{display:flex;flex-direction:column;gap:.125rem;margin:0;padding:0;list-style:none;border-radius:var(--wkd-sys-shape-corner-medium)}
    ol.tracks li{flex-shrink:0}
    ol.tracks button{display:flex;align-items:center;justify-content:flex-start;gap:var(--wkd-space-3);width:100%;min-height:3.5rem;margin:0;padding:var(--wkd-space-2) var(--wkd-space-4);border-radius:var(--wkd-sys-shape-corner-extra-small);text-align:left;font-size:1rem;font-weight:400;line-height:1.5;letter-spacing:.0312em;color:var(--wkd-sys-color-on-surface);background:var(--wkd-sys-color-surface-container)}
    ol.tracks li:first-child button{border-top-left-radius:var(--wkd-sys-shape-corner-medium);border-top-right-radius:var(--wkd-sys-shape-corner-medium)}
    ol.tracks li:last-child button{border-bottom-left-radius:var(--wkd-sys-shape-corner-medium);border-bottom-right-radius:var(--wkd-sys-shape-corner-medium)}
    ol.tracks button[aria-current]{color:var(--wkd-sys-color-on-secondary-container);background:var(--wkd-sys-color-secondary-container)}
    ol.tracks .text{flex:1;min-width:0;overflow-wrap:break-word}
    ol.tracks .title,ol.tracks .artist{display:block}
    ol.tracks .artist{font-size:.875rem;line-height:1.4286;letter-spacing:.0179em;color:var(--wkd-sys-color-on-surface-variant)}
    ol.tracks button[aria-current] .artist{color:inherit}
    .eq{display:none;flex-shrink:0;align-items:center;justify-content:space-between;width:1rem;height:1rem}
    .eq i{width:calc(1rem / 9);border-radius:calc(1rem / 18);background:currentColor;animation:wa 1.4s ease-in-out infinite}
    .eq i:nth-child(1){height:.45rem;animation-name:wc}.eq i:nth-child(2){height:.8rem;animation-delay:-.28s}.eq i:nth-child(3){height:1rem;animation-delay:-.56s}
    .eq i:nth-child(4){height:.65rem;animation-name:wb;animation-delay:-.84s}.eq i:nth-child(5){height:.4rem;animation-name:wc;animation-delay:-1.12s}
    @keyframes wa{0%,50%,100%{transform:scaleY(.6)}25%{transform:scaleY(1)}75%{transform:scaleY(.2)}}
    @keyframes wb{0%,50%,100%{transform:scaleY(.6)}25%{transform:scaleY(1)}75%{transform:scaleY(.31)}}
    @keyframes wc{0%,50%,100%{transform:scaleY(.6)}25%{transform:scaleY(1)}75%{transform:scaleY(.47)}}
    ol.tracks button[aria-current] .eq{display:flex}
    #player:not(.playing) .eq i{animation:none}
    footer{margin-top:var(--wkd-space-4);font-size:.75rem;font-weight:500;line-height:1.3333;letter-spacing:.0417em;color:var(--wkd-sys-color-on-surface-variant)}
    @media (prefers-reduced-motion:reduce){.eq i{animation:none!important}a.button,button,a.button::after,button::after{transition:none}}
    </style>
    </head>
    <body>
    <main>
    <div class="logo" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></div>
    @@BODY@@
    <footer id="app">@@APP@@</footer>
    </main>
    <script>
    var T=@@TEXTS@@;
    var A=@@TITLES@@;
    var lang=((navigator.language||"en").slice(0,2));
    if(!T[lang]){lang="en";}
    var app=A[lang]||A.Default;
    document.documentElement.lang=lang;
    document.title=app;
    document.getElementById("app").textContent=app;
    function expiry(t,iso,l){
      var d=new Date(iso),ms=d-new Date(),m=Math.round(ms/60000),u="minute",v=m;
      if(Math.abs(m)>=1440){u="day";v=Math.round(m/1440);}else if(Math.abs(m)>=60){u="hour";v=Math.round(m/60);}
      var left=new Intl.RelativeTimeFormat(l,{numeric:"auto"}).format(v,u);
      return t.replace("{date}",d.toLocaleString(l,{dateStyle:"medium",timeStyle:"short"})).replace("{left}",left);
    }
    document.querySelectorAll("[data-i]").forEach(function(e){
      var t=T[lang][e.dataset.i]||T.en[e.dataset.i];
      if(e.dataset.exp){t=expiry(t,e.dataset.exp,lang);}
      e.textContent=t.replace("{n}",e.dataset.n||"").replace("{app}",app);
    });
    @@SCRIPT@@
    </script>
    </body>
    </html>
    """;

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

  private const string PlayerScript = """
    var P=document.getElementById("player"),L=document.getElementById("listen"),au=P.querySelector("audio"),items=P.querySelectorAll("ol button"),cur=-1;
    function play(i){
      if(i<0||i>=items.length){return;}
      if(cur>=0){items[cur].removeAttribute("aria-current");}
      cur=i;items[i].setAttribute("aria-current","true");items[i].scrollIntoView({block:"nearest"});
      au.src=P.dataset.src+i;au.play().catch(function(){});
    }
    items.forEach(function(b,i){b.onclick=function(){play(i);};});
    au.onended=function(){play(cur+1);};
    au.onplaying=function(){P.classList.add("playing");};
    au.onpause=function(){P.classList.remove("playing");};
    L.onclick=function(){
      L.disabled=true;
      fetch(P.dataset.src+"titles",{credentials:"same-origin"})
        .then(function(r){return r.status===410?null:r.ok?r.json():[];},function(){return [];})
        .then(function(t){
          L.hidden=true;
          if(t===null){document.getElementById("gone").hidden=false;return;}
          t.forEach(function(x,i){
            if(x&&items[i]){items[i].querySelector(".title").textContent=x.title;items[i].querySelector(".artist").textContent=x.artist||"";}
          });
          if(P.dataset.single){document.querySelector(".actions").hidden=true;}
          document.body.classList.add("listening");P.hidden=false;play(0);
        });
    };
    """;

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
