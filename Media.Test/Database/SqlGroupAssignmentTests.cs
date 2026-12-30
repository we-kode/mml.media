using Media.Application.Constants;
using Media.DBContext.Models;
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

  [Fact]
  public async Task Folders_AssignAndLockOnlyTheirRecords()
  {
    RequireDatabase();
    Record New(string title, DateTime date, params Group[] groups) => new() { RecordId = Guid.NewGuid(), Title = title, Checksum = title, FilePath = "/records/", Date = date, OwnerInstance = Env.INSTANCE, Groups = groups };
    var inside = New("inside", new DateTime(2024, 5, 11, 12, 0, 0, DateTimeKind.Utc), kept, removed);
    var outside = New("outside", new DateTime(2023, 5, 11, 12, 0, 0, DateTimeKind.Utc), kept, removed);
    using (var context = Context())
    {
      context.AddRange(inside, outside, added);
      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var repository = new SqlRecordsRepository(Context);
    var folder = new Application.Models.Recordings.RecordFolder(2024, 5, null);
    Assert.Equal([inside.RecordId], repository.GetRecords(folder));
    Assert.Equal(["Kept", "Removed"], repository.GetAssignedFolderGroups([folder]).Items.Select(g => g.Name).Order());

    repository.AssignFolder([folder], [kept.GroupId], [kept.GroupId, added.GroupId]);
    repository.LockFolder([folder]);

    using var changed = Context();
    var records = await changed.Records.Include(r => r.Groups).ToDictionaryAsync(r => r.Title, TestContext.Current.CancellationToken);
    Assert.Equal(["Added", "Kept"], records["inside"].Groups.Select(g => g.Name).Order());
    Assert.Equal(["Kept", "Removed"], records["outside"].Groups.Select(g => g.Name).Order());
    Assert.True(records["inside"].Locked);
    Assert.False(records["outside"].Locked);

    repository.Assign([outside.RecordId], [removed.GroupId], []);
    Assert.Equal(["Removed"], repository.GetAssignedGroups([outside.RecordId]).Items.Select(g => g.Name));
  }
}
