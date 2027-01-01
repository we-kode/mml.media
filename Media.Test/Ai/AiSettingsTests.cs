using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using System.Collections.Generic;
using Xunit;

namespace Media.Test.Ai;

public class AiSettingsTests
{
  [Fact]
  public void Read_ReturnsDisabledDefaultsWithoutSettings()
  {
    var configuration = AiSettings.Read(_ => string.Empty, _ => "never");

    Assert.False(configuration.Enabled);
    Assert.False(configuration.TitleGeneration);
    Assert.Equal(AiSettings.DefaultContextTokens, configuration.ContextTokens);
    Assert.Equal(AiReasoningMode.Default, configuration.ReasoningMode);
    Assert.Equal(AiSettings.DefaultReasoningEffort, configuration.ReasoningEffort);
    Assert.Null(configuration.Chat.Key);
    Assert.False(configuration.Chat.IsConfigured);
  }

  [Fact]
  public void Read_DecryptsKeysAndIgnoresInvalidValues()
  {
    var values = new Dictionary<string, string>
    {
      [AiSettings.EnabledKey] = "True",
      [AiSettings.ChatEndpointKey] = "http://llm:8000",
      [AiSettings.ChatModelKey] = "model",
      [AiSettings.ChatKeyKey] = "protected",
      [AiSettings.ContextTokensKey] = "100",
      [AiSettings.ReasoningModeKey] = "Toggle",
      [AiSettings.ReasoningEffortKey] = "extreme",
      [AiSettings.SemanticThresholdKey] = "0.7",
    };

    var configuration = AiSettings.Read(key => values.GetValueOrDefault(key, string.Empty), value => value == "protected" ? "secret" : null);

    Assert.True(configuration.Enabled);
    Assert.Equal("secret", configuration.Chat.Key);
    Assert.True(configuration.Chat.IsConfigured);
    Assert.Equal(AiSettings.DefaultContextTokens, configuration.ContextTokens);
    Assert.Equal(AiReasoningMode.Toggle, configuration.ReasoningMode);
    Assert.Equal(AiSettings.DefaultReasoningEffort, configuration.ReasoningEffort);
    Assert.Equal(0.7, configuration.SemanticThreshold);
  }

  [Theory]
  [InlineData(null, true)]
  [InlineData("", true)]
  [InlineData("http://192.168.1.5:11434", true)]
  [InlineData("https://api.openai.com/v1", true)]
  [InlineData("ftp://server", false)]
  [InlineData("https://user:pass@server", false)]
  [InlineData("https://server?x=1", false)]
  [InlineData("server", false)]
  [InlineData("http://localhost:1234", false)]
  [InlineData("http://127.0.0.1:1234", false)]
  [InlineData("http://wekode.mml.db:5432", false)]
  [InlineData("http://wekode.mml.identity", false)]
  [InlineData("http://host.docker.internal:1234", true)]
  public void IsValidEndpoint_AcceptsOnlyHttpUrls(string? value, bool valid)
  {
    Assert.Equal(valid, AiSettings.IsValidEndpoint(value));
  }

  [Theory]
  [InlineData("https://api.openai.com/v1/", "https://api.openai.com")]
  [InlineData("http://llm:8000", "http://llm:8000")]
  [InlineData(" http://llm:8000/V1 ", "http://llm:8000")]
  public void BaseUrl_RemovesTrailingVersion(string endpoint, string expected)
  {
    Assert.Equal(expected, AiSettings.BaseUrl(endpoint));
  }

  [Theory]
  [InlineData("de", true)]
  [InlineData("deu", true)]
  [InlineData("DE", false)]
  [InlineData("german", false)]
  public void IsValidLanguage_AcceptsLanguageCodes(string value, bool valid)
  {
    Assert.Equal(valid, AiSettings.IsValidLanguage(value));
  }
}
