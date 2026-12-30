using Media.API.Authorization;
using Media.API.Controllers.Recordings;
using Media.API.Services.ClientAccess;
using Media.Application.Contracts.IO;
using Media.Application.Contracts.Repositories.Ai;
using Media.Application.Contracts.Repositories.Library;
using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Contracts.Services.Recordings;
using Media.Application.Models.Ai;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.Application.Types.Ai;
using Media.Infrastructure.Services.Ai;
using Media.Infrastructure.Services.Recordings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;
using Record = Media.Application.Models.Recordings.Record;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Media.Test.Recordings;

public class RecordControllerTests
{
  private readonly Guid group = Guid.NewGuid();
  private readonly Mock<IRecordRepository> repository = new();
  private readonly Mock<IAuthorizationClient> authClient = new Mock<IAuthorizationClient>().GrantAll();
  private readonly Mock<ISemanticSearch> semanticSearch = new();
  private readonly Mock<ITranscriptRepository> transcripts = new();
  private readonly Mock<IAiRepository> ai = new();
  private readonly Mock<ICoverRepository> covers = new();
  private readonly Mock<IRecordService> recordService = new();
  private readonly Mock<IRecordValidator> validator = new();

  public RecordControllerTests()
  {
    authClient.Setup(a => a.GetGroups("client")).ReturnsAsync([group]);
    semanticSearch.Setup(s => s.Matches(It.IsAny<string?>())).ReturnsAsync([]);
    semanticSearch.Setup(s => s.Similar(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<int>())).ReturnsAsync([]);
    repository.Setup(r => r.Exists(It.IsAny<Guid>())).Returns(true);
    repository.Setup(r => r.IsInGroup(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>())).Returns(true);
    repository.Setup(r => r.GetRecord(It.IsAny<Guid>())).Returns(NewRecord);
    repository.Setup(r => r.GetRecords(It.IsAny<List<string>>(), It.IsAny<IList<Guid>>())).Returns(() => [NewRecord()]);
    repository
      .Setup(r => r.List(It.IsAny<string?>(), It.IsAny<TagFilter>(), It.IsAny<bool>(), It.IsAny<IList<Guid>>(), It.IsAny<int>(), It.IsAny<int>()))
      .Returns(() => new Records { TotalCount = 1, Items = [NewRecord()] });
  }

  private Record NewRecord() => new(Guid.NewGuid(), "Title", 1, null, DateTime.UtcNow, TimeSpan.Zero, 0, [new Group(group, "Group", false)]);

  private RecordController Create(string? role = null)
  {
    var claims = new List<Claim> { new("sub", role == "Admin" ? TestEnvironment.AdminSubject : "client") };
    if (role != null)
    {
      claims.Add(new Claim(Claims.Role, role));
    }

    return new RecordController(
      repository.Object,
      new RecordQueryService(repository.Object, semanticSearch.Object),
      recordService.Object,
      Mock.Of<ICoverLoader>(),
      authClient.Object,
      new ConfigurationBuilder().Build(),
      transcripts.Object,
      new TranscriptService(transcripts.Object, ai.Object),
      new RecordChangeService(covers.Object, validator.Object, recordService.Object))
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private async Task<IEnumerable<Record>> Load(RecordController controller, string endpoint) => endpoint switch
  {
    "list" => (await controller.List(new API.Contracts.Recordings.TagFilter(), null)).Value!.Items,
    "get" => [(await controller.Get(Guid.NewGuid())).Value!],
    _ => (await controller.Check(["checksum"])).Value!,
  };

  [Theory]
  [InlineData("list")]
  [InlineData("get")]
  [InlineData("check")]
  public async Task Records_ForClients_ContainNoGroups(string endpoint)
  {
    var record = Assert.Single(await Load(Create(), endpoint));

    Assert.Equal("Title", record.Title);
    Assert.Empty(record.Groups);
  }

  [Theory]
  [InlineData("list")]
  [InlineData("get")]
  [InlineData("check")]
  public async Task Records_ForAdmins_ContainTheGroups(string endpoint)
  {
    var record = Assert.Single(await Load(Create("Admin"), endpoint));

    Assert.Equal("Group", Assert.Single(record.Groups).Name);
  }

  [Fact]
  public async Task Post_KeepsTrackNumberOfOlderAppsAndResolvesChosenCover()
  {
    var cover = Guid.NewGuid();
    covers.Setup(c => c.Get(It.IsAny<IEnumerable<Guid>>())).Returns([]);
    covers.Setup(c => c.Get(It.Is<IEnumerable<Guid>>(ids => ids.Single() == cover))).Returns([new Cover { CoverId = cover, FileName = "chosen.jpg" }]);
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions([Application.Constants.Permissions.FullAccess], true));
    var request = new API.Contracts.Recordings.RecordChangeRequest(Guid.NewGuid(), "Title", null, []) { CoverId = cover };

    Assert.IsType<OkResult>(await Create("Admin").Post(request));
    recordService.Verify(s => s.Update(It.Is<Record>(r => r.TrackNumber == 1 && r.Cover == "chosen.jpg"), It.IsAny<byte[]>(), false));

    request.TrackNumber = 0;
    request.CoverId = null;
    Assert.IsType<OkResult>(await Create("Admin").Post(request));
    recordService.Verify(s => s.Update(It.Is<Record>(r => r.TrackNumber == 0 && r.Cover == null), It.IsAny<byte[]>(), false));

    request.CoverId = Guid.NewGuid();
    Assert.IsType<NotFoundResult>(await Create("Admin").Post(request));
  }

  [Theory]
  [InlineData("Title", TestEnvironment.Instance, false, false)]
  [InlineData("New", TestEnvironment.Instance, false, true)]
  [InlineData("Title", TestEnvironment.Instance, true, true)]
  [InlineData("New", "beta", false, false)]
  public async Task Post_ValidatesOnlyChangedMetadataOfOwnRecords(string title, string owner, bool removeCover, bool rejected)
  {
    var record = NewRecord();
    record.OwnerInstance = owner;
    record.Cover = "old.jpg";
    repository.Setup(r => r.GetRecord(record.RecordId)).Returns(record);
    authClient.Setup(a => a.GetAdminPermissions(It.IsAny<long>(), It.IsAny<string?>())).ReturnsAsync(new AdminPermissions([Application.Constants.Permissions.FullAccess], true));
    validator.Setup(v => v.Validate(It.Is<RecordTags>(t => t.HasCover == !removeCover))).Returns(new Dictionary<string, string> { ["genre"] = "uploadInvalidGenre" });

    var result = await Create("Admin").Post(new API.Contracts.Recordings.RecordChangeRequest(record.RecordId, title, null, []) { RemoveCover = removeCover, Locked = true });

    if (rejected)
    {
      var details = Assert.IsType<ValidationProblemDetails>(Assert.IsType<UnprocessableEntityObjectResult>(result).Value);
      Assert.Equal(["uploadInvalidGenre"], details.Errors["genre"]);
    }
    else
    {
      Assert.IsType<OkResult>(result);
    }

    recordService.Verify(s => s.Update(It.IsAny<Record>(), It.IsAny<byte[]>(), It.IsAny<bool>()), Times.Exactly(rejected ? 0 : 1));
  }

  [Fact]
  public async Task List_PassesTheSemanticMatchesOfTheFilter()
  {
    var match = Guid.NewGuid();
    semanticSearch.Setup(s => s.Matches("what about grace?")).ReturnsAsync([match]);

    await Create().List(new API.Contracts.Recordings.TagFilter(), "what about grace?");

    repository.Verify(r => r.List("what about grace?", It.Is<TagFilter>(f => f.SemanticMatches.Single() == match), true, It.IsAny<IList<Guid>>(), It.IsAny<int>(), It.IsAny<int>()));
  }

  [Fact]
  public async Task GetTranscript_ForbidsRecordsOutsideTheGroupsOfTheClient()
  {
    repository.Setup(r => r.IsInGroup(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>())).Returns(false);

    var result = await Create().GetTranscript(Guid.NewGuid());

    Assert.IsType<ForbidResult>(result.Result);
    transcripts.Verify(t => t.Get(It.IsAny<Guid>()), Times.Never);
  }

  [Fact]
  public async Task GetTranscript_ReturnsNotFoundWithoutTranscript()
  {
    var result = await Create().GetTranscript(Guid.NewGuid());

    Assert.IsType<NotFoundResult>(result.Result);
  }

  [Fact]
  public async Task GetTranscript_ReturnsThePreparedText()
  {
    var id = Guid.NewGuid();
    transcripts.Setup(t => t.Get(id)).Returns(new Transcript { RecordId = id, RawText = "raw", PreparedText = "prepared" });

    var result = await Create().GetTranscript(id);

    Assert.Equal("prepared", result.Value!.Text);
  }

  [Fact]
  public void SaveTranscript_StoresAnEditedTranscriptAndRefreshesTheEmbeddings()
  {
    var id = Guid.NewGuid();

    Create("Admin").SaveTranscript(id, new API.Contracts.Ai.TranscriptRequest { RawText = "raw", PreparedText = "fixed" });

    transcripts.Verify(t => t.Save(It.Is<Transcript>(x => x.RecordId == id && x.PreparedText == "fixed"), true, false));
    ai.Verify(a => a.Enqueue(It.Is<IEnumerable<Guid>>(ids => ids.Single() == id), AiJobStep.Embed, false));
  }

  [Fact]
  public async Task Similar_ReturnsTheSimilarRecordsInTheirOrderWithoutGroups()
  {
    var id = Guid.NewGuid();
    var live = Guid.NewGuid();
    var similar = Guid.NewGuid();
    semanticSearch.Setup(s => s.Similar(id, true, It.IsAny<IList<Guid>>(), 20)).ReturnsAsync([live, similar]);
    repository.Setup(r => r.GetRecordsByIds(It.IsAny<IEnumerable<Guid>>()))
      .Returns((IEnumerable<Guid> ids) => [.. ids.Reverse().Select(i => new Record(i, "x", TestEnvironment.Instance) { Groups = [new Group(group, "Group", false)] })]);

    var result = await Create().Similar(id);

    Assert.Equal([live, similar], result.Value!.Items.Select(r => r.RecordId));
    Assert.All(result.Value.Items, r => Assert.Empty(r.Groups));
  }
}
