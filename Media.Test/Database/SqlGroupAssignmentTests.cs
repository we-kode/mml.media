using Media.Application.Constants;
using Media.DBContext.Models;
using Media.Infrastructure.Repositories.ClientAccess;
using Media.Infrastructure.Repositories.Livestreaming;
using Media.Infrastructure.Repositories.Recordings;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using ModelGroup = Media.Application.Models.ClientAccess.Group;
using Record = Media.DBContext.Models.Record;

namespace Media.Test.Database;

/// <summary>
/// Groups of saved records and livestreams.
/// </summary>
public sealed class SqlGroupAssignmentTests : LibraryDatabase
{
  private readonly Group kept = new() { GroupId = Guid.NewGuid(), Name = "Kept", IsDefault = true };
  private readonly Group removed = new() { GroupId = Guid.NewGuid(), Name = "Removed" };
  private readonly Group added = new() { GroupId = Guid.NewGuid(), Name = "Added", IsDefault = true };

  // an app may send outdated names of groups and groups, which were deleted meanwhile
  private ModelGroup[] Requested => [new(kept.GroupId, "Old name", false), new(added.GroupId, "Old name", false), new(Guid.NewGuid(), "Deleted", false)];

  private async Task Create(object entity)
  {
    using var context = Context();
    context.AddRange(entity, added);
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);
  }

  private async Task AssertGroups(params Group[] assigned)
  {
    Assert.Equal(new[] { kept.GroupId, added.GroupId }.Order(), assigned.Select(g => g.GroupId).Order());
    using var context = Context();
    Assert.Equal([("Added", true), ("Kept", true), ("Removed", false)],
      (await context.Groups.OrderBy(g => g.Name).ToListAsync(TestContext.Current.CancellationToken)).Select(g => (g.Name, g.IsDefault)));
  }

  [Fact]
  public async Task SavedRecord_ChangesItsGroupsButNotTheGroupsThemselves()
  {
    RequireDatabase();
    var record = new Record { RecordId = Guid.NewGuid(), Title = "Title", Checksum = "a", FilePath = "/records/", Date = DateTime.UtcNow, OwnerInstance = Env.INSTANCE, Groups = [kept, removed] };
    await Create(record);

    await new SqlRecordsRepository(Context).Update(
      new Application.Models.Recordings.Record(record.RecordId, "Title", Env.INSTANCE) { Groups = Requested }, default);

    using var context = Context();
    await AssertGroups([.. context.Records.Include(r => r.Groups).Single().Groups]);
  }

  [Fact]
  public async Task SavedLivestream_ChangesItsGroupsButNotTheGroupsThemselves()
  {
    RequireDatabase();
    var stream = new Livestream { RecordId = Guid.NewGuid(), Title = "Radio", Groups = [kept, removed] };
    await Create(stream);

    await new SqlLivestreamRepository(Context).Update(
      new Application.Models.Livestreaming.LivestreamSettings { RecordId = stream.RecordId, Title = "Radio", Groups = Requested }, null);

    using var context = Context();
    await AssertGroups([.. context.Livestreams.Include(r => r.Groups).Single().Groups]);
  }
}
