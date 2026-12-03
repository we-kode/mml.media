using Media.Application.Extensions;
using Xunit;

namespace Media.Test.Statistics;

public class TitleExtensionsTests
{
  [Theory]
  [InlineData("Yesterday", "yesterday")]
  [InlineData("Yesterday (Remastered 2009)", "yesterday")]
  [InlineData("Yesterday - Live", "yesterday")]
  [InlineData("03 - Yesterday", "yesterday")]
  [InlineData("3. Yesterday [Live at Wembley]", "yesterday")]
  [InlineData("  Hey,   Jude! ", "hey jude")]
  [InlineData("Ännchen von Tharau", "ännchen von tharau")]
  [InlineData("1999", "1999")]
  [InlineData("(Intro)", "(intro)")]
  public void NormalizedTitle_ReducesVersionsToTheSameTitle(string title, string expected)
  {
    Assert.Equal(expected, title.NormalizedTitle());
  }
}
