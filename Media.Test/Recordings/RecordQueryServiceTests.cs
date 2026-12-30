using Media.Application.Contracts.Repositories.Recordings;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.ClientAccess;
using Media.Application.Types.Recordings;
using Media.Infrastructure.Services.Recordings;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Recordings;

public class RecordQueryServiceTests
{
  private readonly Guid id = Guid.NewGuid();
  private readonly Mock<IRecordRepository> repository = new();
  private readonly Mock<ISemanticSearch> semanticSearch = new();

  private RecordQueryService Create() => new(repository.Object, semanticSearch.Object);

  [Theory]
  [InlineData(false, true, true, RecordAccess.NotFound)]
  [InlineData(true, false, false, RecordAccess.Denied)]
  [InlineData(true, true, false, RecordAccess.Granted)]
  [InlineData(true, false, true, RecordAccess.Granted)]
  public void Check_AllowsAdminsAllAndClientsRecordsOfTheirGroups(bool exists, bool inGroup, bool admin, RecordAccess expected)
  {
    var scope = new ClientScope(admin, admin ? [] : [Guid.NewGuid()]);
    repository.Setup(r => r.Exists(id)).Returns(exists);
    repository.Setup(r => r.IsInGroup(id, scope.Groups)).Returns(inGroup);

    Assert.Equal(expected, Create().Check(id, scope));
  }

  [Fact]
  public async Task Playback_UsesTheSameFiltersAsTheList()
  {
    var matches = new List<Guid> { Guid.NewGuid() };
    var scope = new ClientScope(false, [Guid.NewGuid()]);
    semanticSearch.Setup(s => s.Matches("grace")).ReturnsAsync(matches);

    await Create().Next(id, "grace", new TagFilter(), scope, true, false);
    await Create().Previous(id, "grace", new TagFilter(), scope, true);
    await Create().Upcoming(id, "grace", new TagFilter(), scope, true, 500);

    repository.Verify(r => r.Next(id, "grace", It.Is<TagFilter>(f => f.SemanticMatches == matches), true, scope.Groups, true, false));
    repository.Verify(r => r.Previous(id, "grace", It.Is<TagFilter>(f => f.SemanticMatches == matches), true, scope.Groups, true));
    repository.Verify(r => r.Upcoming(id, "grace", It.Is<TagFilter>(f => f.SemanticMatches == matches), true, scope.Groups, true, 50));
  }
}
