using Media.API.Contracts.ClientAccess;
using Media.API.Controllers.ClientAccess;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.Application.Constants;
using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Media.Application.Types.ClientAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.ClientAccess;

public class FavoriteControllerTests
{
  private readonly Mock<IFavoriteRepository> repository = new();

  private FavoriteController Create()
  {
    var claims = new List<Claim> { new("sub", "client") };
    return new FavoriteController(repository.Object)
    {
      ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } },
    };
  }

  private static FavoriteChange Upsert(string? name = "List") => new() { Type = FavoriteChangeType.UpsertList, ListId = Guid.NewGuid(), Name = name };

  private static FavoriteChange Add(string? checksum = "abc", Guid? recordId = null) =>
    new() { Type = FavoriteChangeType.AddEntry, ListId = Guid.NewGuid(), RecordId = recordId ?? Guid.NewGuid(), Checksum = checksum, Title = "Title" };

  [Fact]
  public void Normalize_AcceptsAllKindsOfValidChanges()
  {
    var changes = new List<FavoriteChange>
    {
      Upsert(),
      new() { Type = FavoriteChangeType.DeleteList, ListId = Guid.NewGuid() },
      Add(),
      new() { Type = FavoriteChangeType.RemoveEntry, ListId = Guid.NewGuid(), RecordId = Guid.NewGuid() },
    };

    Assert.Equal(4, FavoriteChangeExtensions.Normalize(changes)!.Count);
  }

  [Fact]
  public void Normalize_ShortensNamesAndTitles()
  {
    var upsert = Upsert($"  {new string('n', 250)}  ");
    var add = Add();
    add.Title = new string('t', 400);

    FavoriteChangeExtensions.Normalize([upsert, add]);

    Assert.Equal(200, upsert.Name!.Length);
    Assert.Equal(300, add.Title.Length);
  }

  public static TheoryData<FavoriteChange> InvalidChanges() =>
  [
    Upsert(null),
    Upsert(" "),
    Add(null),
    Add(new string('c', 129)),
    Add(recordId: Guid.Empty),
    new FavoriteChange { Type = FavoriteChangeType.RemoveEntry, ListId = Guid.NewGuid() },
    new FavoriteChange { Type = (FavoriteChangeType)99, ListId = Guid.NewGuid() },
    new FavoriteChange { Type = FavoriteChangeType.DeleteList, ListId = Guid.Empty },
  ];

  [Theory]
  [MemberData(nameof(InvalidChanges))]
  public void Normalize_RejectsInvalidChanges(FavoriteChange change)
  {
    Assert.Null(FavoriteChangeExtensions.Normalize([Upsert(), change]));
  }

  [Fact]
  public void Normalize_RejectsEmptyAndTooLargeBatches()
  {
    Assert.Null(FavoriteChangeExtensions.Normalize([]));
    Assert.Null(FavoriteChangeExtensions.Normalize(null));
    Assert.Null(FavoriteChangeExtensions.Normalize([.. Enumerable.Range(0, FavoriteChangeExtensions.MaxChanges + 1).Select(_ => Upsert())]));
    Assert.NotNull(FavoriteChangeExtensions.Normalize([.. Enumerable.Range(0, FavoriteChangeExtensions.MaxChanges).Select(_ => Upsert())]));
  }

  [Fact]
  public async Task Changes_AppliesChangesOfTheRequestingClientAndReturnsTransferRevision()
  {
    repository.Setup(r => r.TransferRevision("client")).Returns(3);
    repository.Setup(r => r.Apply("client", It.IsAny<IList<FavoriteChange>>())).ReturnsAsync(true);
    var change = Upsert();

    var result = await Create().Changes(new FavoriteChangesRequest { Changes = [change] });

    Assert.Equal(3, result.Value!.TransferRevision);
    Assert.True(result.Value.LimitReached);
    repository.Verify(r => r.Apply("client", It.Is<IList<FavoriteChange>>(c => c.Single() == change)), Times.Once);
  }

  [Fact]
  public async Task Changes_InvalidRequestIsRejectedWithoutChanges()
  {
    var result = await Create().Changes(new FavoriteChangesRequest { Changes = [Upsert(null)] });

    Assert.IsType<BadRequestResult>(result.Result);
    repository.Verify(r => r.Apply(It.IsAny<string>(), It.IsAny<IList<FavoriteChange>>()), Times.Never);
  }

  [Fact]
  public void Lists_LimitsTheChunkSize()
  {
    Create().Lists(-5, 100000);
    Create().Lists(0, 0);

    repository.Verify(r => r.Lists("client", 0, FavoriteController.MaxTake), Times.Once);
    repository.Verify(r => r.Lists("client", 0, 1), Times.Once);
  }

  [Fact]
  public void Entries_UnknownListIsNotFound()
  {
    var id = Guid.NewGuid();
    repository.Setup(r => r.Entries("client", id, 0, 100)).Returns((FavoriteEntries?)null);

    Assert.IsType<NotFoundResult>(Create().Entries(id).Result);
  }

  [Fact]
  public async Task DeleteAll_DeletesFavoritesOfTheRequestingClientOnly()
  {
    await Create().DeleteAll();

    repository.Verify(r => r.DeleteAll("client"), Times.Once);
  }

  [Theory]
  [InlineData("", "target")]
  [InlineData("source", " ")]
  [InlineData("same", "same")]
  public async Task Transfer_InvalidClientsAreRejected(string source, string target)
  {
    var result = await Create().Transfer(new ClientTransferRequest { SourceClientId = source, TargetClientId = target }, Access(true));

    Assert.IsType<BadRequestResult>(result);
    repository.Verify(r => r.Transfer(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Transfer_CopiesFavorites()
  {
    var result = await Create().Transfer(new ClientTransferRequest { SourceClientId = "old", TargetClientId = "new" }, Access(true));

    Assert.IsType<OkResult>(result);
    repository.Verify(r => r.Transfer("old", "new"), Times.Once);
  }

  [Theory]
  [InlineData(nameof(FavoriteController.State), Roles.Client)]
  [InlineData(nameof(FavoriteController.Changes), Roles.Client)]
  [InlineData(nameof(FavoriteController.Lists), Roles.Client)]
  [InlineData(nameof(FavoriteController.Entries), Roles.Client)]
  [InlineData(nameof(FavoriteController.DeleteAll), Roles.Client)]
  [InlineData(nameof(FavoriteController.Transfer), Roles.Admin)]
  public void Actions_RequireTheirRole(string action, string role)
  {
    var policies = typeof(FavoriteController).GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).ToList();

    Assert.Equal([role], policies);
  }

  private static IAuthorizationClient Access(bool isConfirmed)
  {
    var client = new Mock<IAuthorizationClient>();
    client.Setup(a => a.GetAccess("new", false)).ReturnsAsync(new ClientAccessState(false, isConfirmed, []));
    return client.Object;
  }

  [Fact]
  public async Task Transfer_ToADeviceWithoutConfirmedCode_IsRefused()
  {
    Assert.IsType<ConflictResult>(await Create().Transfer(new ClientTransferRequest { SourceClientId = "old", TargetClientId = "new" }, Access(false)));

    repository.Verify(r => r.Transfer(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }
}
