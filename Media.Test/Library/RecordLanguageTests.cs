using Media.Application.Constants.Library;
using Media.Application.Extensions;
using System;
using System.Linq;
using Xunit;

namespace Media.Test.Library;

public class RecordLanguageTests
{
  [Theory]
  [InlineData("Deutsch", "de")]
  [InlineData("german", "de")]
  [InlineData("немецкий", "de")]
  [InlineData("Німецька", "de")]
  [InlineData("de", "de")]
  [InlineData("Russisch/Deutsch", "de/ru")]
  [InlineData("German; Russian, Deutsch", "de/ru")]
  [InlineData("Kyrgyz", "ky")]
  [InlineData("Belarussian", "be")]
  [InlineData("Musik", "zxx")]
  [InlineData("Music", "zxx")]
  [InlineData("Instrumental", "zxx")]
  [InlineData("Инструментальная", "zxx")]
  [InlineData("Unknown", "und")]
  [InlineData("Klingon", "Klingon")]
  [InlineData("Klingon / Deutsch", "de/Klingon")]
  [InlineData(" ; ", null)]
  [InlineData("", null)]
  [InlineData(null, null)]
  public void ToLanguageCodes_ConvertsNamesOfAllLanguages(string? names, string? codes) => Assert.Equal(codes, names.ToLanguageCodes());

  [Theory]
  [InlineData("de/ru", "Deutsch/Russisch")]
  [InlineData("zxx", "Musik")]
  [InlineData("und", "Unbekannt")]
  [InlineData("de/Klingon", "Deutsch/Klingon")]
  [InlineData(null, "")]
  public void ToLanguageNames_ReturnsNamesKnownByOldApps(string? codes, string names) => Assert.Equal(names, codes.ToLanguageNames());

  [Fact]
  public void All_HasUniqueLanguages()
  {
    Assert.Equal(152, RecordLanguages.All.Count);
    var names = RecordLanguages.All.SelectMany(l => l.Names.Append(l.Code).Distinct(StringComparer.OrdinalIgnoreCase)).ToList();
    Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    Assert.All(RecordLanguages.All, l => Assert.Equal(l.Code, l.Name.ToLanguageCodes()));
  }

  [Fact]
  public void LanguageMatches_SearchesAllNames()
  {
    Assert.True("ru".LanguageMatches("russ"));
    Assert.True("ru".LanguageMatches("рус"));
    Assert.True("zxx".LanguageMatches("instrum"));
    Assert.True("zxx".LanguageMatches("musik"));
    Assert.True("Klingon".LanguageMatches("kling"));
    Assert.False("ru".LanguageMatches("deutsch"));
  }
}
