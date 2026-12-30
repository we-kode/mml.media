using Media.API.Contracts.Ai;
using Media.API.Controllers.Ai;
using Media.API.Services.Ai;
using Media.API.Services.ClientAccess;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using Media.Application.Types.Ai;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Ai;

public class AiControllerTests
{
  private readonly Dictionary<string, string> values = [];
  private readonly Mock<ISettingRepository> settings = new();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<IVectorStore> vectors = new();
  private readonly AiActivity activity = new();
  private readonly Mock<IAiJobScheduler> scheduler = new();
  private readonly Mock<IAiClient> client = new();
  private readonly Mock<IAiSuggester> suggester = new();
  private readonly AiSettingsService service;

  public AiControllerTests()
  {
    settings.Setup(s => s.GetByPrefix(AiSettings.Prefix)).Returns(() => new Dictionary<string, string>(values));
    settings.Setup(s => s.Save(It.IsAny<string>(), It.IsAny<string>())).Callback<string, string>((key, value) => values[key] = value);
    service = new AiSettingsService(settings.Object, vectors.Object, new EphemeralDataProtectionProvider(), scheduler.Object, activity);
  }

  private AiController Create() => new(service, new AiConnectionTester(service, client.Object), ai.Object, new AiSuggestionService(service, suggester.Object), new AiJobService(ai.Object, activity, service), new Mock<IAuthorizationClient>().GrantAll().Object)
  {
    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", TestEnvironment.AdminSubject), new Claim("role", "Admin")], "test")) } },
  };

  private static AiSettingsRequest Request(string? chatKey = null, string embeddingModel = "embed") => new()
  {
    Enabled = true,
    ChatEndpoint = "http://llm:8000",
    ChatModel = "model",
    ChatKey = chatKey,
    EmbeddingEndpoint = "http://llm:8000",
    EmbeddingModel = embeddingModel,
    ReasoningMode = AiReasoningMode.Effort,
    ReasoningEffort = "high",
  };

  [Fact]
  public async Task SaveSettings_StoresKeysEncryptedAndNeverReturnsThem()
  {
    var controller = Create();

    await controller.SaveSettings(Request(chatKey: "sk-secret"));

    Assert.DoesNotContain("sk-secret", values[AiSettings.ChatKeyKey]);
    Assert.Equal("sk-secret", service.Current().Chat.Key);
    var response = controller.GetSettings();
    Assert.True(response.HasChatKey);
    Assert.False(response.HasTranscriptionKey);
    Assert.Equal("high", response.ReasoningEffort);
    Assert.Equal(AiSettings.ReasoningEfforts, response.ReasoningEfforts);
  }

  [Fact]
  public async Task SaveSettings_KeepsKeyIfNullAndRemovesItIfEmpty()
  {
    var controller = Create();
    await controller.SaveSettings(Request(chatKey: "sk-secret"));

    await controller.SaveSettings(Request(chatKey: null));
    Assert.Equal("sk-secret", service.Current().Chat.Key);

    await controller.SaveSettings(Request(chatKey: string.Empty));
    Assert.Null(service.Current().Chat.Key);
  }

  private static AiSettingsRequest SharedRequest(string? chatEndpoint = null, string? embeddingEndpoint = null, string? key = null)
  {
    var request = Request();
    request.SharedEndpoint = "http://shared";
    request.SharedKey = key;
    request.ChatEndpoint = chatEndpoint;
    request.EmbeddingEndpoint = embeddingEndpoint;
    return request;
  }

  [Fact]
  public async Task SharedApi_IsUsedForAllModelsWithoutAnOwnApi()
  {
    var controller = Create();
    await controller.SaveSettings(Request(chatKey: "sk-chat"));

    await controller.SaveSettings(SharedRequest(embeddingEndpoint: "http://own", key: "sk-shared"));

    Assert.DoesNotContain("sk-shared", values[AiSettings.SharedKeyKey]);
    var current = service.Current();
    Assert.Equal(new AiEndpoint("http://shared", "model", "sk-shared"), current.Chat);
    Assert.All(new[] { current.Transcription, current.Image }, api => Assert.Equal(new AiEndpoint("http://shared", string.Empty, "sk-shared"), api));
    // the key of the shared API is never sent to another server
    Assert.Equal(new AiEndpoint("http://own", "embed", null), current.Embedding);
    var response = controller.GetSettings();
    Assert.Equal(("http://shared", true), (response.SharedEndpoint, response.HasSharedKey));
    Assert.Equal((string.Empty, "http://own", false), (response.ChatEndpoint, response.EmbeddingEndpoint, response.HasEmbeddingKey));

    // older admin apps do not know the shared API and send own ones, whose keys have to be entered again
    await controller.SaveSettings(Request());
    Assert.Equal(new AiEndpoint("http://llm:8000", "model", null), service.Current().Chat);
    Assert.Equal(new AiEndpoint("http://shared", string.Empty, "sk-shared"), service.Current().Transcription);
  }

  [Fact]
  public async Task SharedApi_RemovesEmbeddingsOnlyIfTheUsedApiChanges()
  {
    var controller = Create();
    await controller.SaveSettings(SharedRequest(embeddingEndpoint: "http://shared"));
    vectors.Invocations.Clear();

    await controller.SaveSettings(SharedRequest());
    vectors.Verify(v => v.Clear(), Times.Never);

    await controller.SaveSettings(SharedRequest(embeddingEndpoint: "http://own"));
    vectors.Verify(v => v.Clear(), Times.Once);
  }

  [Theory]
  [InlineData(null, "http://shared", "sk-shared")]
  [InlineData("http://own", "http://own", null)]
  public async Task SharedApi_IsTestedWithTheEnteredValuesBeforeSaving(string? chatEndpoint, string expectedUrl, string? expectedKey)
  {
    AiConfiguration? used = null;
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()))
      .Callback<AiConfiguration, string, string, System.Threading.CancellationToken>((configuration, _, _, _) => used = configuration)
      .ReturnsAsync(("OK", false));

    Assert.True((await new AiConnectionTester(service, client.Object).Test("chat", SharedRequest(chatEndpoint, key: "sk-shared")))!.Success);

    Assert.Equal(new AiEndpoint(expectedUrl, "model", expectedKey), used!.Chat);
    Assert.Empty(values);
  }

  [Fact]
  public async Task SharedApi_NeedsAValidEndpoint()
  {
    var request = SharedRequest();
    request.SharedEndpoint = "http://localhost";

    Assert.IsType<BadRequestResult>(await Create().SaveSettings(request));
    Assert.Empty(values);
  }

  [Theory]
  [InlineData("ftp://llm", null, "low")]
  [InlineData("http://llm", "german", "low")]
  [InlineData("http://llm", null, "extreme")]
  public async Task SaveSettings_RejectsInvalidValues(string endpoint, string? language, string effort)
  {
    var request = Request();
    request.ChatEndpoint = endpoint;
    request.TranscriptionLanguage = language;
    request.ReasoningEffort = effort;

    Assert.IsType<BadRequestResult>(await Create().SaveSettings(request));
    Assert.Empty(values);
  }

  [Fact]
  public async Task SaveSettings_RecomputesEmbeddingsAfterTheModelChanged()
  {
    var controller = Create();
    await controller.SaveSettings(Request());
    vectors.Invocations.Clear();

    await controller.SaveSettings(Request());
    vectors.Verify(v => v.Clear(), Times.Never);

    await controller.SaveSettings(Request(embeddingModel: "other"));
    vectors.Verify(v => v.Clear(), Times.Once);
    scheduler.Verify(sc => sc.ScheduleMissingEmbeddings(), Times.Exactly(3));
  }

  [Fact]
  public void Status_ReportsSemanticSearchOnlyWithVectorStoreAndEmbeddingApi()
  {
    values[AiSettings.EnabledKey] = "True";
    values[AiSettings.EmbeddingEndpointKey] = "http://llm";
    values[AiSettings.EmbeddingModelKey] = "embed";

    Assert.False(Create().Status().SemanticSearch);

    vectors.Setup(v => v.IsAvailable).Returns(true);
    var status = Create().Status();
    Assert.True(status.Enabled);
    Assert.True(status.SemanticSearch);
  }

  [Fact]
  public void Jobs_MarkTheRunningJobWithItsProgressAndHideTheOutline()
  {
    var running = Guid.NewGuid();
    activity.Start(new AiJob { RecordId = running, Step = AiJobStep.Prepare }, System.Threading.CancellationToken.None).Report(0.4);
    ai.Setup(a => a.Jobs(It.IsAny<AiJobFilter>(), 0, It.IsAny<int>())).Returns(new AiJobs
    {
      TotalCount = 2,
      Items = [new AiJob { RecordId = running, Outline = "outline" }, new AiJob { RecordId = Guid.NewGuid() }],
    });

    var jobs = Create().Jobs(new AiJobsRequest());

    Assert.True(jobs.Items[0].Running);
    Assert.Equal(AiJobStep.Prepare, jobs.Items[0].Step);
    // the preparation is the second of four steps
    Assert.Equal(0.35, jobs.Items[0].Progress!.Value, 3);
    Assert.False(jobs.Items[1].Running);
    Assert.Null(jobs.Items[1].Progress);
    Assert.All(jobs.Items, j => Assert.Null(j.Outline));
  }

  [Fact]
  public void Jobs_PassStatesStepsAndRunningJobs()
  {
    var running = Guid.NewGuid();
    activity.Start(new AiJob { RecordId = running }, System.Threading.CancellationToken.None);
    AiJobFilter? used = null;
    ai.Setup(a => a.Jobs(It.IsAny<AiJobFilter>(), 0, It.IsAny<int>()))
      .Callback<AiJobFilter, int, int>((filter, _, _) => used = filter)
      .Returns(new AiJobs { TotalCount = 0, Items = [] });

    Create().Jobs(new AiJobsRequest { States = [AiJobState.Running], Steps = [AiJobStep.Title], Filter = "a" });
    Assert.Equal([AiJobState.Running], used!.States);
    Assert.Equal([AiJobStep.Title], used.Steps);
    Assert.Equal([running], used.Running);
    Assert.Equal("a", used.Text);

    Create().Jobs(new AiJobsRequest { FailedOnly = true });
    Assert.Equal([AiJobState.Failed], used!.States);
  }

  [Fact]
  public void Cancel_RemovesTheJobAndStopsItIfRunning()
  {
    var running = Guid.NewGuid();
    var token = activity.Start(new AiJob { RecordId = running }, System.Threading.CancellationToken.None).Token;
    ai.Setup(a => a.Remove(running)).Returns(true);

    Assert.IsType<OkResult>(Create().Cancel(running));
    Assert.True(token.IsCancellationRequested);
    Assert.IsType<NotFoundResult>(Create().Cancel(Guid.NewGuid()));
  }

  [Fact]
  public async Task SaveSettings_WakesTheProcessing()
  {
    var change = activity.NextChange;

    await Create().SaveSettings(Request());

    Assert.True(change.IsCompleted);
  }

  [Fact]
  public void Activity_TracksSeveralRunningJobs()
  {
    var first = activity.Start(new AiJob { RecordId = Guid.NewGuid() }, System.Threading.CancellationToken.None);
    var second = activity.Start(new AiJob { RecordId = Guid.NewGuid() }, System.Threading.CancellationToken.None);

    activity.Finish(first);

    Assert.Equal([second.Job.RecordId], activity.Running);
    Assert.Null(activity.Find(first.Job.RecordId));
  }

  [Fact]
  public void Reprocess_EnqueuesTheRecordsFromTheTranscription()
  {
    var id = Guid.NewGuid();

    Create().Reprocess(new AiReprocessRequest { RecordIds = [id], Force = true });

    ai.Verify(a => a.Enqueue(It.Is<IEnumerable<Guid>>(ids => ids.Single() == id), AiJobStep.Transcribe, true));
  }

  [Fact]
  public async Task Test_ReturnsNotFoundForUnknownApis()
  {
    Assert.IsType<NotFoundResult>((await Create().Test("unknown")).Result);
  }

  [Fact]
  public async Task Test_ReportsTheErrorOfAnUnconfiguredApi()
  {
    client.Setup(c => c.Embed(It.IsAny<AiEndpoint>(), It.IsAny<IList<string>>(), It.IsAny<System.Threading.CancellationToken>()))
      .ThrowsAsync(new Media.Infrastructure.Exceptions.AiRequestException("The API is not configured.", true));
    var controller = Create();

    var result = (await controller.Test("embedding")).Value!;

    Assert.False(result.Success);
    Assert.Equal("The API is not configured.", result.Message);
  }
  [Fact]
  public async Task Test_UsesThePassedSettingsAndTheStoredKey()
  {
    await Create().SaveSettings(Request(chatKey: "sk-stored"));
    AiConfiguration? used = null;
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()))
      .Callback<AiConfiguration, string, string, System.Threading.CancellationToken>((configuration, _, _, _) => used = configuration)
      .ReturnsAsync(("OK", false));
    var controller = Create();
    var request = Request();
    request.ChatEndpoint = "http://llm:8000/v1";
    request.ChatModel = "unsaved";

    var result = (await controller.Test("chat", request)).Value!;

    Assert.True(result.Success);
    Assert.Equal(new AiEndpoint("http://llm:8000/v1", "unsaved", "sk-stored"), used!.Chat);
    Assert.Equal("model", service.Current().Chat.Model);
  }

  [Fact]
  public async Task StoredKey_IsNeverSentToAnotherServer()
  {
    var controller = Create();
    await controller.SaveSettings(Request(chatKey: "sk-stored"));
    var request = Request();

    request.ChatEndpoint = "http://llm:8000/v1";
    Assert.Equal("sk-stored", service.With(request).Chat.Key);

    request.ChatEndpoint = "http://attacker:8000";
    Assert.Null(service.With(request).Chat.Key);

    // the detour without an own url does not help either
    request.ChatEndpoint = string.Empty;
    await controller.SaveSettings(request);
    request.ChatEndpoint = "http://attacker:8000";
    await controller.SaveSettings(request);
    Assert.Null(service.Current().Chat.Key);
  }

  [Fact]
  public async Task Test_UsesNoKeyIfTheKeyIsRemoved()
  {
    await Create().SaveSettings(Request(chatKey: "sk-stored"));
    AiConfiguration? used = null;
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()))
      .Callback<AiConfiguration, string, string, System.Threading.CancellationToken>((configuration, _, _, _) => used = configuration)
      .ReturnsAsync(("OK", false));
    var controller = Create();

    await controller.Test("chat", Request(chatKey: ""));

    Assert.Null(used!.Chat.Key);
  }

  [Fact]
  public async Task Test_RejectsInvalidEndpoints()
  {
    var request = Request();
    request.ChatEndpoint = "http://localhost:1234";

    Assert.IsType<BadRequestResult>((await Create().Test("chat", request)).Result);
  }

  [Fact]
  public async Task Test_ReturnsTheStatusCodeOfTheAnswer()
  {
    client.Setup(c => c.Chat(It.IsAny<AiConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()))
      .ThrowsAsync(new Media.Infrastructure.Exceptions.AiRequestException("429 Too Many Requests: rate-limited upstream", statusCode: 429));
    var controller = Create();

    var result = (await controller.Test("chat", Request())).Value!;

    Assert.False(result.Success);
    Assert.Equal(429, result.StatusCode);
  }

  [Theory]
  [InlineData("transcription", new[] { "plain", "whisper" })]
  [InlineData("chat", new[] { "llm", "plain" })]
  public async Task Models_AreSortedAndOnlyOfTheKindOfTheApi(string api, string[] expected)
  {
    client.Setup(c => c.Models(It.IsAny<AiEndpoint>(), It.IsAny<System.Threading.CancellationToken>()))
      .ReturnsAsync([new("whisper", "automatic-speech-recognition"), new("plain", null), new("voice", "text-to-speech"), .. api == "chat" ? new AiModel[] { new("llm", "generate") } : []]);

    var result = (await Create().Models(api, Request())).Value!;

    Assert.True(result.Success);
    Assert.Equal(expected, result.Models);
  }

  [Theory]
  [InlineData("True", true, true)]
  [InlineData("True", false, false)]
  [InlineData("False", true, false)]
  public void Processing_NeedsAnOpenJobAndActiveAi(string enabled, bool open, bool expected)
  {
    var record = Guid.NewGuid();
    values[AiSettings.EnabledKey] = enabled;
    ai.Setup(a => a.HasOpenJob(record)).Returns(open);

    Assert.Equal(expected, Create().Processing(record).Processing);
  }

  [Fact]
  public void Processing_IncludesARunningJob()
  {
    var job = new AiJob { RecordId = Guid.NewGuid() };
    values[AiSettings.EnabledKey] = "True";
    var run = activity.Start(job, System.Threading.CancellationToken.None);

    Assert.True(Create().Processing(job.RecordId).Processing);
    activity.Finish(run);
    Assert.False(Create().Processing(job.RecordId).Processing);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("transcription")]
  public async Task Models_OfServersWithoutKnownTasksAreAllOffered(string? task)
  {
    client.Setup(c => c.Models(It.IsAny<AiEndpoint>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync([new("llm", null), new("whisper-1", task)]);

    foreach (var api in new[] { "transcription", "chat", "embedding" })
    {
      Assert.Equal(["llm", "whisper-1"], (await Create().Models(api, Request())).Value!.Models);
    }
  }

  [Fact]
  public async Task Models_ReportErrorsAndRejectInvalidRequests()
  {
    client.Setup(c => c.Models(It.IsAny<AiEndpoint>(), It.IsAny<System.Threading.CancellationToken>()))
      .ThrowsAsync(new Media.Infrastructure.Exceptions.AiRequestException("401 Unauthorized"));
    var invalid = Request();
    invalid.ChatEndpoint = "http://localhost";

    var failed = (await Create().Models("chat", Request())).Value!;

    Assert.False(failed.Success);
    Assert.Equal("401 Unauthorized", failed.Message);
    Assert.IsType<NotFoundResult>((await Create().Models("unknown", Request())).Result);
    Assert.IsType<BadRequestResult>((await Create().Models("chat", invalid)).Result);
  }

  [Fact]
  public async Task Suggest_ReturnsTheValueOrTheErrorOnlyIfAvailable()
  {
    var record = Guid.NewGuid();
    Assert.IsType<NotFoundResult>((await Create().SuggestTitle(record)).Result);

    suggester.Setup(s => s.Available(record, It.IsAny<string?>(), It.IsAny<AiConfiguration>())).Returns(new AiSuggestions(true, false));
    suggester.Setup(s => s.Title(record, "Songs", It.IsAny<AiConfiguration>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync("Amazing Grace");
    Assert.Equal("Amazing Grace", (await Create().SuggestTitle(record, "Songs")).Value!.Value);
    Assert.IsType<ConflictResult>((await Create().SuggestLanguage(record)).Result);

    suggester.Setup(s => s.Title(record, null, It.IsAny<AiConfiguration>(), It.IsAny<System.Threading.CancellationToken>()))
      .ThrowsAsync(new Media.Infrastructure.Exceptions.AiRequestException("429"));
    var failed = (await Create().SuggestTitle(record)).Value!;
    Assert.False(failed.Success);
    Assert.Equal("429", failed.Message);
  }

  [Theory]
  [InlineData(nameof(AiController.Suggestions))]
  [InlineData(nameof(AiController.SuggestTitle))]
  [InlineData(nameof(AiController.SuggestLanguage))]
  public void Suggestions_NeedOnlyThePermissionToEditRecords(string action)
  {
    var attribute = Assert.Single(typeof(AiController).GetMethod(action)!.GetCustomAttributes(typeof(Media.API.Authorization.RequirePermissionAttribute), false));

    Assert.Equal([Media.Application.Constants.Permissions.Records.Edit], ((Media.API.Authorization.RequirePermissionAttribute)attribute).AnyOf);
  }

  [Fact]
  public async Task SaveSettings_KeepsTheImageApiOfRequestsWithoutIt()
  {
    var request = Request();
    request.ImageEndpoint = "http://images";
    request.ImageModel = "painter";
    request.ImageKey = "sk-image";
    await Create().SaveSettings(request);

    await Create().SaveSettings(Request());
    Assert.Equal(new AiEndpoint("http://images", "painter", "sk-image"), service.Current().Image);
    Assert.True(Create().GetSettings().HasImageKey);

    request.ImageEndpoint = request.ImageModel = request.ImageKey = string.Empty;
    await Create().SaveSettings(request);
    Assert.False(service.Current().Image.IsConfigured);
  }

  [Theory]
  [InlineData(true, "http://images", "painter", true)]
  [InlineData(true, "http://images", "", false)]
  [InlineData(true, "", "painter", false)]
  [InlineData(false, "http://images", "painter", false)]
  public async Task Status_OffersCoversOnlyWithAnImageApi(bool enabled, string endpoint, string model, bool expected)
  {
    var request = Request();
    request.Enabled = enabled;
    request.ImageEndpoint = endpoint;
    request.ImageModel = model;
    await Create().SaveSettings(request);

    Assert.Equal(expected, service.Status().CoverDesign);
  }
}
