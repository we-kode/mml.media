using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Media.Application.Extensions;

/// <summary>
/// Extensions to write the labels of the sections of prepared texts in the language of the text, which models mix up.
/// </summary>
public static partial class TranscriptLabelExtensions
{
  private const string Russian = "ru";
  private const string Ukrainian = "uk";
  private const string Bulgarian = "bg";
  private const string Greek = "el";

  // verse, chorus, bridge, intro, outro, summary, common thread and quotes by language
  private static readonly Dictionary<string, string[]> Labels = new()
  {
    ["de"] = ["Strophe", "Refrain", "Bridge", "Intro", "Outro", "Zusammenfassung", "Roter Faden", "Zitate"],
    ["en"] = ["Verse", "Chorus", "Bridge", "Intro", "Outro", "Summary", "Common thread", "Quotes"],
    ["fr"] = ["Couplet", "Refrain", "Pont", "Intro", "Outro", "Résumé", "Fil conducteur", "Citations"],
    ["es"] = ["Estrofa", "Estribillo", "Puente", "Introducción", "Final", "Resumen", "Hilo conductor", "Citas"],
    ["it"] = ["Strofa", "Ritornello", "Ponte", "Introduzione", "Finale", "Riassunto", "Filo conduttore", "Citazioni"],
    ["pt"] = ["Estrofe", "Refrão", "Ponte", "Introdução", "Final", "Resumo", "Fio condutor", "Citações"],
    ["nl"] = ["Couplet", "Refrein", "Brug", "Intro", "Outro", "Samenvatting", "Rode draad", "Citaten"],
    ["pl"] = ["Zwrotka", "Refren", "Bridge", "Wstęp", "Zakończenie", "Streszczenie", "Myśl przewodnia", "Cytaty"],
    ["cs"] = ["Sloka", "Refrén", "Bridge", "Úvod", "Závěr", "Shrnutí", "Červená nit", "Citáty"],
    ["sk"] = ["Sloha", "Refrén", "Bridge", "Úvod", "Záver", "Zhrnutie", "Červená niť", "Citáty"],
    ["ro"] = ["Strofa", "Refren", "Punte", "Introducere", "Încheiere", "Rezumat", "Firul roșu", "Citate"],
    ["hu"] = ["Versszak", "Refrén", "Átvezetés", "Bevezető", "Befejezés", "Összefoglalás", "Vezérfonal", "Idézetek"],
    ["sv"] = ["Vers", "Refräng", "Stick", "Intro", "Outro", "Sammanfattning", "Röd tråd", "Citat"],
    ["da"] = ["Vers", "Omkvæd", "Bro", "Intro", "Outro", "Resumé", "Rød tråd", "Citater"],
    ["no"] = ["Vers", "Refreng", "Bro", "Intro", "Outro", "Sammendrag", "Rød tråd", "Sitater"],
    ["fi"] = ["Säkeistö", "Kertosäe", "Väliosa", "Intro", "Outro", "Yhteenveto", "Punainen lanka", "Lainaukset"],
    ["hr"] = ["Strofa", "Refren", "Most", "Uvod", "Završetak", "Sažetak", "Crvena nit", "Citati"],
    ["sl"] = ["Kitica", "Refren", "Most", "Uvod", "Zaključek", "Povzetek", "Rdeča nit", "Citati"],
    ["el"] = ["Στροφή", "Ρεφρέν", "Γέφυρα", "Εισαγωγή", "Κλείσιμο", "Περίληψη", "Κεντρική ιδέα", "Αποσπάσματα"],
    ["ru"] = ["Куплет", "Припев", "Бридж", "Вступление", "Концовка", "Краткое содержание", "Ход мысли", "Цитаты"],
    ["uk"] = ["Куплет", "Приспів", "Бридж", "Вступ", "Закінчення", "Короткий зміст", "Хід думки", "Цитати"],
    ["bg"] = ["Куплет", "Припев", "Бридж", "Интро", "Финал", "Резюме", "Основна нишка", "Цитати"],
  };

  // other names models use for the labels, in the same order
  private static readonly string[][] OtherNames =
  [
    ["Vers", "Strofă", "Строфа"],
    ["Рефрен"],
    ["Brücke", "Brygga"],
    ["Einleitung", "Introduction"],
    ["Schluss"],
    ["Резюме"],
    ["Gemeinsamer Faden", "Line of thought"],
    [],
  ];

  // frequent words by language; related languages share many of them, so the others decide
  private static readonly Dictionary<string, HashSet<string>> Words = new()
  {
    ["de"] = ["der", "das", "und", "ich", "ist", "nicht", "ein", "dem", "zu", "mit", "wir", "auf", "sich", "mir", "dich", "sie", "dein", "für", "auch", "wenn"],
    ["en"] = ["the", "and", "of", "to", "you", "my", "that", "it", "for", "with", "your", "he", "are", "his", "not", "be", "this", "have", "we", "me"],
    ["fr"] = ["le", "les", "des", "et", "est", "je", "ne", "pas", "que", "qui", "dans", "pour", "sur", "vous", "nous", "mon", "ton", "tu", "il", "une", "du", "au"],
    ["es"] = ["el", "los", "las", "y", "es", "que", "en", "mi", "tu", "no", "por", "para", "con", "del", "una", "yo", "eres", "su", "me", "se", "señor", "cuando"],
    ["it"] = ["il", "gli", "di", "e", "è", "che", "non", "mi", "per", "con", "del", "della", "sono", "sei", "tuo", "mio", "una", "io", "ti", "si", "nel", "più"],
    ["pt"] = ["o", "os", "as", "e", "é", "que", "em", "não", "meu", "teu", "por", "para", "com", "do", "da", "um", "uma", "eu", "tu", "me", "ao", "senhor"],
    ["nl"] = ["de", "het", "een", "en", "van", "ik", "is", "niet", "dat", "op", "voor", "met", "zijn", "mijn", "jij", "u", "heer", "wij", "ons", "maar", "naar"],
    ["pl"] = ["w", "i", "nie", "na", "się", "jest", "z", "do", "że", "mnie", "jak", "mój", "mi", "co", "ty", "ja", "to", "twój", "dla", "jesteś", "przez"],
    ["cs"] = ["a", "v", "je", "na", "se", "že", "mě", "můj", "ty", "jsi", "mi", "ve", "svůj", "pane", "jsem", "do", "když", "který", "jen", "s", "není"],
    ["sk"] = ["a", "v", "je", "na", "sa", "že", "ma", "môj", "ty", "si", "mi", "vo", "svoj", "pane", "som", "do", "keď", "ktorý", "len", "s", "nie"],
    ["ro"] = ["și", "nu", "în", "la", "cu", "de", "mă", "tu", "ești", "este", "eu", "că", "din", "pe", "meu", "tău", "să", "voi", "doamne", "pentru"],
    ["hu"] = ["a", "az", "és", "nem", "hogy", "egy", "is", "van", "én", "te", "meg", "mert", "uram", "ha", "csak", "minden", "ne", "vagy", "el"],
    ["sv"] = ["och", "jag", "är", "inte", "att", "det", "som", "mig", "dig", "för", "på", "av", "en", "ett", "till", "med", "du", "min", "herre", "när"],
    ["da"] = ["og", "jeg", "er", "ikke", "at", "det", "som", "mig", "dig", "for", "på", "af", "en", "et", "til", "med", "du", "min", "herre", "når"],
    ["no"] = ["og", "jeg", "er", "ikke", "at", "det", "som", "meg", "deg", "for", "på", "av", "en", "et", "til", "med", "du", "min", "herre", "når"],
    ["fi"] = ["ja", "on", "ei", "se", "että", "minä", "sinä", "minun", "sinun", "hän", "en", "mutta", "niin", "kun", "olet", "ole", "herra", "minua", "kuin", "mitä"],
    ["hr"] = ["i", "u", "je", "na", "se", "da", "ne", "me", "moj", "ti", "si", "mi", "za", "sam", "gospodine", "kad", "koji", "samo", "s", "nije"],
    ["sl"] = ["in", "je", "v", "na", "se", "da", "ne", "me", "moj", "ti", "si", "mi", "za", "sem", "gospod", "ko", "ki", "samo", "ni", "bo", "tudi", "so"],
    ["bg"] = ["и", "на", "да", "се", "ме", "е", "ми", "няма", "ще", "съм", "ти", "си", "моят", "не", "за", "в", "от", "като", "господ", "с"],
  };

  private static readonly Dictionary<string, int> Known = Labels.Values
    .Concat([.. Enumerable.Range(0, OtherNames.Max(names => names.Length)).Select(column => OtherNames.Select(names => names.ElementAtOrDefault(column) ?? string.Empty).ToArray())])
    .SelectMany(names => names.Select((name, label) => (name, label)))
    .Where(entry => entry.name.Length > 0)
    .DistinctBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
    .ToDictionary(entry => entry.name, entry => entry.label, StringComparer.OrdinalIgnoreCase);

  private const string CyrillicLetters = "абвгдежзийклмнопрстуфхцчшщъьюяыэёіїєґ";

  // share of letters of another language, e.g. in names, up to which a text still belongs to a language
  private const double MaxForeignLetters = 0.01;

  // share of frequent words a text needs and how much more of them than the next language
  private const double MinFrequentWords = 0.1;
  private const double MinLead = 1.1;

  // unsupported languages share one or two frequent words with others
  private const int MinDifferentWords = 3;

  // a language given for the record is taken, if the text has at least this part of the frequent words of the best language
  private const double MinKnownShare = 0.6;

  /// <summary>
  /// Returns the text with the known labels of its sections in the language of the text. Other labels and texts in languages, whose labels
  /// are unknown or which are not recognised, stay as they are.
  /// </summary>
  /// <param name="text">The prepared text with each label alone on its line.</param>
  /// <param name="languages">The stored codes of the languages of the record or null.</param>
  public static string LocalizeLabels(this string text, string? languages = null)
  {
    if (LanguageOf(text.WithoutLabels().ToLowerInvariant(), languages.SplitLanguages()) is not { } language)
    {
      return text;
    }

    return Label().Replace(text, match => Known.TryGetValue(match.Groups["name"].Value, out var label)
      ? $"[{Labels[language][label]}{match.Groups["number"].Value}]"
      : match.Value);
  }

  private static string? LanguageOf(string text, string[] known)
  {
    var letters = text.Where(char.IsLetter).ToList();
    double Share(Func<char, bool> matches) => letters.Count(matches) / (double)Math.Max(1, letters.Count);

    if (Share(letter => letter is >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF') > 0.5)
    {
      return Greek;
    }

    var words = Word().Matches(text).Select(match => match.Value).ToList();
    if (Share(letter => letter is >= '\u0400' and <= '\u04FF') > 0.5)
    {
      if (Share(letter => letter is >= '\u0400' and <= '\u04FF' && !CyrillicLetters.Contains(letter)) > MaxForeignLetters)
      {
        return null;
      }

      // Belarusian has the distinctive letters of both languages, Bulgarian none of them
      var russian = Share(letter => letter is 'ы' or 'э' or 'ё');
      var ukrainian = Share(letter => letter is 'і' or 'ї' or 'є' or 'ґ');
      return russian > 0 && ukrainian <= MaxForeignLetters ? Russian
        : ukrainian > 0 && russian <= MaxForeignLetters ? Ukrainian
        : russian + ukrainian == 0 && Frequency(Bulgarian, words) >= MinFrequentWords ? Bulgarian : null;
    }

    var ranked = Words.Keys
      .Where(language => language != Bulgarian)
      .Select(language => (Language: language, Frequency: Frequency(language, words)))
      .OrderByDescending(entry => entry.Frequency)
      .ToList();
    var best = ranked[0];
    if (best.Frequency < MinFrequentWords)
    {
      return null;
    }

    return ranked.FirstOrDefault(entry => known.Contains(entry.Language) && entry.Frequency >= best.Frequency * MinKnownShare).Language
      ?? (best.Frequency >= ranked[1].Frequency * MinLead ? best.Language : null);
  }

  // the share of the frequent words of the language in a text, which contains enough different ones
  private static double Frequency(string language, List<string> words)
  {
    var found = words.Where(Words[language].Contains).ToList();
    return found.Distinct().Count() < MinDifferentWords ? 0 : found.Count / (double)words.Count;
  }

  [GeneratedRegex(@"^\[(?<name>[^\[\]\d]+?)(?<number>\s*\d+)?\](?=\r?$)", RegexOptions.Multiline)]
  private static partial Regex Label();

  [GeneratedRegex(@"\p{L}+")]
  private static partial Regex Word();
}
