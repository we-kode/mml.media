using Media.Application.Extensions;
using Media.Application.Models.Ai;
using System.Linq;
using Xunit;

namespace Media.Test.Ai;

public class TranscriptTextExtensionsTests
{
  [Fact]
  public void SplitIntoChunks_KeepsAllTextAndRespectsTheSize()
  {
    var text = string.Join("\n\n", Enumerable.Range(1, 40).Select(i => $"Paragraph {i}. " + string.Join(' ', Enumerable.Repeat("word", 30))));

    var chunks = text.SplitIntoChunks(100);

    Assert.True(chunks.Count > 1);
    Assert.All(chunks, chunk => Assert.True(chunk.Length <= 100 * TranscriptTextExtensions.CharsPerToken));
    Assert.Equal(text.Split(' ', '\n').Count(w => w.Length > 0), chunks.Sum(c => c.Split(' ', '\n').Count(w => w.Length > 0)));
    Assert.StartsWith("Paragraph 1.", chunks[0]);
  }

  [Fact]
  public void SplitIntoChunks_SplitsLongParagraphsAtSentences()
  {
    var text = string.Join(' ', Enumerable.Range(1, 30).Select(i => $"This is sentence number {i}."));

    var chunks = text.SplitIntoChunks(30);

    Assert.All(chunks, chunk => Assert.EndsWith(".", chunk));
    Assert.Equal(text, string.Join(' ', chunks));
  }

  [Fact]
  public void SplitIntoChunks_ReturnsShortTextAsOneChunk()
  {
    Assert.Equal(["Short text."], "Short text.".SplitIntoChunks(1000));
  }

  [Fact]
  public void Tail_ReturnsTheLastWords()
  {
    Assert.Equal("c d", "a b\nc d".Tail(2));
  }

  [Theory]
  [InlineData("Amazing Grace", "Amazing Grace")]
  [InlineData("Title: \"Amazing Grace\".", "Amazing Grace")]
  [InlineData("<think>The song is about grace.</think>\n„Amazing Grace“\nSecond line", "Amazing Grace")]
  [InlineData("one two three four five six seven eight nine", "one two three four five six seven")]
  [InlineData("**Titel: Ein Lied für dich!**", "Ein Lied für dich")]
  public void ToTitle_ReturnsOneLineOfAtMostSevenWords(string answer, string expected)
  {
    Assert.Equal(expected, answer.ToTitle());
  }

  [Theory]
  [InlineData("")]
  [InlineData("<think>only reasoning</think>")]
  [InlineData("\"\"")]
  public void ToTitle_ReturnsNullWithoutTitle(string answer)
  {
    Assert.Null(answer.ToTitle());
  }

  [Fact]
  public void WithoutThinking_RemovesUnfinishedReasoning()
  {
    Assert.Equal("Answer", "<think>a\nb</think>Answer".WithoutThinking());
    Assert.Equal(string.Empty, "<think>cut off".WithoutThinking());
  }

  [Fact]
  public void WordCount_IgnoresMarks()
  {
    Assert.Equal(4, "> Amazing grace\n- how sweet".WordCount());
  }

  [Fact]
  public void RawLines_StartsALineForEachPartAndAParagraphAfterAPause()
  {
    var transcript = new Transcript
    {
      RawText = "One two. Three four. Five",
      Segments = [new() { Start = 0, End = 2, Text = "One two." }, new() { Start = 2.2, End = 4, Text = "Three four." }, new() { Start = 6, End = 7, Text = "Five" }],
    };

    Assert.Equal("One two.\nThree four.\n\nFive", transcript.RawLines());

    transcript.RawText += " six";
    Assert.Equal(transcript.RawText, transcript.RawLines());
  }

  [Theory]
  [InlineData("**[Refrain]**\nText", "[Refrain]\nText")]
  [InlineData("### Strophe 1\nText", "[Strophe 1]\nText")]
  [InlineData("**Refrain:**\nText", "[Refrain]\nText")]
  [InlineData("**Refrain**:\nText", "[Refrain]\nText")]
  [InlineData("[Strophe 1] Eins zwei [Refrain]: Drei", "[Strophe 1]\nEins zwei\n[Refrain]\nDrei")]
  [InlineData("Ein **fettes** Wort [Applaus] im Satz", "Ein **fettes** Wort [Applaus] im Satz")]
  [InlineData("> Zitat\n\n- Punkt", "> Zitat\n\n- Punkt")]
  public void NormalizeLabels_PutsLabelsOnTheirOwnLine(string text, string expected)
  {
    Assert.Equal(expected, text.NormalizeLabels());
  }

  [Theory]
  [InlineData("[Strophe 1]\nGroßer Gott, wir loben dich,\nHerr, wir preisen", "Großer Gott wir loben dich")]
  [InlineData("Dies ist eine sehr lange erste Zeile ohne ein Ende", "Dies ist eine sehr lange erste Zeile")]
  [InlineData("Du armer Mensch, besinne dich doch, geht's noch?", "Du armer Mensch besinne dich doch geht's")]
  [InlineData("Kurzer Satz. Und danach noch viele weitere Worte", "Kurzer Satz Und danach noch viele weitere")]
  [InlineData("[Refrain]\n...", null)]
  [InlineData("", null)]
  public void ToBeginningTitle_TakesUpToSevenWordsWithoutPunctuation(string text, string? expected)
  {
    Assert.Equal(expected, text.ToBeginningTitle());
  }

  [Fact]
  public void SpokenText_IgnoresASummary()
  {
    var transcript = new Transcript { RawText = "One two three four five six", PreparedText = "[Summary]\nNumbers" };
    Assert.Equal(transcript.RawText, transcript.SpokenText());

    transcript.PreparedText = "[Verse 1]\nOne two three\nfour five six";
    Assert.Equal(transcript.PreparedText, transcript.SpokenText());
  }

  [Fact]
  public void Sample_KeepsBeginningMiddleAndEndOfALongText()
  {
    var text = string.Join(' ', Enumerable.Range(1, 500).Select(i => $"Sentence {i}."));

    var sample = text.Sample(150);

    Assert.True(sample.EstimateTokens() <= 155);
    Assert.StartsWith("Sentence 1.", sample);
    Assert.EndsWith("Sentence 500.", sample);
    Assert.Equal("short", "short".Sample(150));
  }

  [Theory]
  [InlineData(new[] { "german" }, "Deutsch")]
  [InlineData(new[] { "ru", "de-AT" }, "Deutsch/Russisch")]
  [InlineData(new[] { "jw" }, "Javanisch")]
  [InlineData(new[] { "The language is German", "zxx", "und", "" }, null)]
  public void ToDetectedLanguageNames_LeavesOutUnsupportedLanguages(string[] languages, string? expected)
  {
    Assert.Equal(expected, languages.ToDetectedLanguageNames());
  }

  [Theory]
  [InlineData("Lass eine gute Spur zurück Nur einmal machst du diese Reise", false)]
  [InlineData("Der Friedefürst gibt uns den Frieden, er ist der Retter. Der Friedefürst gibt uns den Frieden.", false)]
  [InlineData("♪ ♪", true)]
  [InlineData("", false)]
  public void IsStuck_IgnoresLyricsWithRepetitions(string text, bool expected)
  {
    Assert.Equal(expected, text.IsStuck());
  }

  [Fact]
  public void IsStuck_FindsLoops()
  {
    Assert.True(string.Join(' ', Enumerable.Repeat("Du kannst nicht eine Stunde halten", 9)).IsStuck());
  }

  [Theory]
  [InlineData("Untertitelung des ZDF, 2020", true)]
  [InlineData("Untertitel der Amara.org-Community", true)]
  [InlineData("Musik", true)]
  [InlineData("Субтитры сделал DimaTorzok", true)]
  [InlineData("Musik erfüllt mein Herz", false)]
  [InlineData("Das war's für heute.", false)]
  public void IsInvented_FindsOnlyCreditsAndMusicMarks(string text, bool expected)
  {
    Assert.Equal(expected, text.IsInvented());
  }

  [Theory]
  [InlineData("de", "de")]
  [InlineData("Deutsch", "de")]
  [InlineData("jv", "jw")]
  [InlineData("de/ru", null)]
  [InlineData("zxx", null)]
  [InlineData("ady", null)]
  [InlineData(null, null)]
  public void ToTranscriptionLanguage_NeedsOneKnownLanguage(string? codes, string? expected)
  {
    Assert.Equal(expected, codes.ToTranscriptionLanguage());
  }

  [Theory]
  [InlineData("[Verse 1]\nIch weiß, du bist bei mir und nicht fern\n\n[Chorus]\nDer Herr ist gut", "[Strophe 1]\nIch weiß, du bist bei mir und nicht fern\n\n[Refrain]\nDer Herr ist gut")]
  [InlineData("[Vers 2]\nDu bist der Weg und ich bin dein", "[Strophe 2]\nDu bist der Weg und ich bin dein")]
  [InlineData("[Strophe 1]\nI once was lost and you are my light", "[Verse 1]\nI once was lost and you are my light")]
  [InlineData("[Chorus]\nЯ его так люблю, мы были вместе", "[Припев]\nЯ его так люблю, мы были вместе")]
  [InlineData("[Chorus]\nЯ її так люблю, ми є разом і тут", "[Приспів]\nЯ її так люблю, ми є разом і тут")]
  [InlineData("[Common thread]\n- Der Friede ist nicht von der Welt", "[Roter Faden]\n- Der Friede ist nicht von der Welt")]
  [InlineData("[Halleluja]\nDer Herr ist gut und du bist mein", "[Halleluja]\nDer Herr ist gut und du bist mein")]
  [InlineData("[Chorus]\nGloria in excelsis Deo", "[Chorus]\nGloria in excelsis Deo")]
  public void LocalizeLabels_UsesTheLanguageOfTheText(string text, string expected)
  {
    Assert.Equal(expected, text.LocalizeLabels());
  }

  [Fact]
  public void SeparateReturning_SplitsTheChorusFromVerses()
  {
    var text = string.Join('\n',
      "Der Herr hat dich so wunderbar gemacht",
      "",
      "Hast du schon dafür gedacht, dass du ganz gesund bist?",
      "Kein Auge ist blind, kein Ohr ist taub, preise deinen Gott",
      "Denk mal daran, wie viele Kinder nicht sehen",
      "Und doch hat Gott mit jedem einen Plan",
      "Hast du schon dafür gedankt, dass du ganz gesund bist?",
      "",
      "Kein Auge ist blöd, kein Ohr ist auf, preise deinen Gott");

    var returning = text.ReturningLines();
    var blocks = text.SeparateReturning(returning).Split("\n\n");

    Assert.Equal(2, returning.Count);
    Assert.Equal([1, 2, 2, 2], blocks.Select(block => block.Split('\n').Length));
    Assert.StartsWith("Denk mal", blocks[2]);
  }

  [Fact]
  public void RawLines_NeedsLongerPausesInSlowSongs()
  {
    var transcript = new Transcript
    {
      RawText = "a b c d e",
      Segments = [.. new[] { 0d, 4, 8, 17, 21 }.Zip("abcde", (start, text) => new TranscriptSegment { Start = start, End = start + 2, Text = text.ToString() })],
    };

    Assert.Equal("a\nb\nc\n\nd\ne", transcript.RawLines());
  }

  [Fact]
  public void ReturningLines_IgnoresShortAndSingleLines()
  {
    Assert.Empty("Halleluja Amen\nHalleluja Amen\nEin ganz anderer Satz steht hier".ReturningLines());
  }

  [Theory]
  [InlineData("Couplet", "Seigneur, tu es mon berger et je ne manquerai de rien, tu me conduis vers les eaux du repos")]
  [InlineData("Couplet", "Je chante pour toi, car ton amour est dans mon cœur et il ne me quitte pas")]
  [InlineData("Estrofa", "Señor, tú eres mi pastor y nada me falta, me llevas a las aguas de la paz y tu amor es eterno")]
  [InlineData("Estrofa", "Cuando estoy solo en la noche, yo sé que no me dejas y que tu luz es mi camino")]
  [InlineData("Strofa", "Signore, tu sei il mio pastore e non manco di nulla, mi conduci ad acque tranquille")]
  [InlineData("Strofa", "Io canto per te perché il tuo amore è più grande di tutto e non mi lascia mai")]
  [InlineData("Estrofe", "O Senhor é o meu pastor e nada me faltará, ele me leva para as águas de descanso")]
  [InlineData("Estrofe", "Eu canto para ti, porque o teu amor é grande e não me deixa na noite")]
  [InlineData("Couplet", "Heer, wij danken u voor de liefde die er is, want we weten dat u bij ons bent en me hebt gered")]
  [InlineData("Couplet", "Ik zing een lied voor jou, want het licht van de morgen is niet ver")]
  [InlineData("Zwrotka", "Panie, jesteś moim pasterzem i niczego mi nie braknie, do wód spokojnych mnie prowadzisz")]
  [InlineData("Zwrotka", "Śpiewam dla ciebie, bo twoja miłość jest wielka i nie opuszcza mnie w nocy")]
  [InlineData("Sloka", "Pane, ty jsi můj pastýř a nic mi nechybí, k tichým vodám mě vedeš, když jsem unavený")]
  [InlineData("Sloha", "Pane, ty si môj pastier a nič mi nechýba, k tichým vodám ma vedieš, keď som unavený")]
  [InlineData("Strofa", "Doamne, tu ești păstorul meu și nu voi duce lipsă de nimic, mă duci la ape de odihnă")]
  [InlineData("Versszak", "Az Úr az én pásztorom, és nem szűkölködöm, mert te velem vagy, és csak te vezetsz")]
  [InlineData("Vers", "Herre, du är min herde och mig ska intet fattas, du för mig till vatten där jag finner ro")]
  [InlineData("Vers", "Herre, du er min hyrde, og jeg mangler ikke noget, du leder mig til vand, når jeg er træt af vejen")]
  [InlineData("Vers", "Herre, du er min hyrde, og jeg mangler ikke noe, du leder meg til vann når jeg er trøtt av veien")]
  [InlineData("Säkeistö", "Herra on minun paimeneni, ei minulta mitään puutu, sinä olet minun kanssani ja en pelkää")]
  [InlineData("Strofa", "Gospodine, ti si moj pastir i ni u čemu ne oskudijevam, kad sam umoran, ti me vodiš na vodu")]
  [InlineData("Kitica", "Gospod je moj pastir in nič mi ne manjka, ko sem utrujen, me vodi k tihi vodi")]
  [InlineData("Куплет", "Господь пастырь мой, Jesus is Lord, и я ни в чём не буду нуждаться, ты со мною")]
  [InlineData("Στροφή", "Κύριε, εσύ είσαι ο ποιμένας μου και τίποτα δεν θα μου λείψει")]
  [InlineData("Куплет", "Господ е мой пастир и няма да остана в нужда, на тихи води ме завежда и съживява душата ми")]
  public void LocalizeLabels_KnowsTheCommonEuropeanLanguages(string expected, string text)
  {
    Assert.StartsWith($"[{expected} 2]\n", $"[Verse 2]\n{text}".LocalizeLabels());
  }

  [Theory]
  [InlineData("da", "Herre, du er min hyrde, og du er med", "Omkvæd")]
  [InlineData("no", "Herre, du er min hyrde, og du er med", "Refreng")]
  [InlineData(null, "Herre, du er min hyrde, og du er med", "Chorus")]
  [InlineData("de", "Herre, du er min hyrde, og jeg mangler ikke noget, du leder mig, når jeg er træt af vejen", "Omkvæd")]
  public void LocalizeLabels_PrefersTheLanguageOfTheRecordBetweenRelatedOnes(string? languages, string text, string expected)
  {
    Assert.StartsWith($"[{expected}]\n", $"[Chorus]\n{text}".LocalizeLabels(languages));
  }

  [Theory]
  [InlineData("be", "Гасподзь — пастыр мой, і ні ў чым я не буду мець нястачы, Ён вядзе мяне да ціхіх вод")]
  [InlineData("sr", "Господ је пастир мој и ништа ми неће недостајати, на тиху воду ме води")]
  [InlineData("kk", "Жаратқан Ие – бағушым менің, ештеңеден таршылық көрмеймін, тынық суларға ол мені бастайды")]
  [InlineData("tr", "Rab çobanımdır, eksiğim olmaz, beni sakin suların kıyısına götürür ve içimi tazeler")]
  [InlineData("la", "Dominus pascit me et nihil mihi deerit, super aquas refectionis educavit me")]
  [InlineData("lv", "Tas Kungs ir mans gans, man netrūks nekā, viņš mani vada pie mierīga ūdens")]
  [InlineData("lt", "Viešpats yra mano ganytojas, man nieko netrūksta, jis veda mane prie ramių vandenų")]
  [InlineData("et", "Issand on mu karjane, mul pole millestki puudust, ta juhib mind vaikse vee äärde")]
  [InlineData("sq", "Zoti është bariu im, asgjë nuk do të më mungojë, ai më çon pranë ujërave të qeta")]
  [InlineData("cy", "Yr Arglwydd yw fy mugail i, ni bydd eisiau arnaf, i borfeydd gwelltog y mae yn fy arwain i")]
  [InlineData("is", "Drottinn er minn hirðir, mig mun ekkert bresta, að vötnum þar sem ég má næðis njóta leiðir hann mig")]
  [InlineData("ar", "الرب راعي فلا يعوزني شيء في مراع خضر يربضني إلى مياه الراحة يوردني")]
  [InlineData("zh", "耶和华是我的牧者，我必不至缺乏。他使我躺卧在青草地上，领我在可安歇的水边。")]
  public void LocalizeLabels_KeepsLabelsOfOtherLanguages(string language, string text)
  {
    var labelled = $"[Chorus]\n{text}";
    Assert.True(labelled.LocalizeLabels() == labelled, $"{language}: {labelled.LocalizeLabels()}");
  }
}
