using Media.DBContext;
using Media.DBContext.Migrations;
using Media.Infrastructure.Repositories.Sharing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System;
using System.Linq;
using Xunit;
using DBShareLink = Media.DBContext.Models.ShareLink;

namespace Media.Test.Sharing;

public class SqlShareLinkRepositoryTests
{
  private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

  private static DBShareLink Link(string name, int expiresInHours, bool used = false, bool listening = false) => new()
  {
    TokenHash = name,
    ExpiresAt = Now.AddHours(expiresInHours),
    UsedAt = used ? Now.AddHours(-1) : null,
    ListenGrantHash = listening ? "grant" : null,
  };

  private static readonly DBShareLink[] Links =
  [
    Link("active", 1),
    Link("expired", -1),
    Link("downloaded", 1, used: true),
    Link("listening", 1, used: true, listening: true),
    Link("listenedAndExpired", -1, used: true, listening: true),
  ];

  [Fact]
  public void Removable_KeepsUsedLinksWithListenGrantUntilTheyExpire()
  {
    var removable = SqlShareLinkRepository.Removable(Links.AsQueryable(), Now).Select(l => l.TokenHash).ToArray();

    Assert.Equal(["expired", "downloaded", "listenedAndExpired"], removable);
  }

  [Fact]
  public void Active_ContainsUsedLinksWithListenGrantUntilTheyExpire()
  {
    var active = SqlShareLinkRepository.Active(Links.AsQueryable(), Now).Select(l => l.TokenHash).ToArray();

    Assert.Equal(["active", "listening"], active);
  }

  [Fact]
  public void Filters_AreTranslatedToSql()
  {
    var options = new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql("Host=localhost").Options;
    using var context = new ApplicationDBContext(options);

    Assert.Contains("listen_grant_hash", SqlShareLinkRepository.Removable(context.ShareLinks, Now).ToQueryString());
    Assert.Contains("listen_grant_hash", SqlShareLinkRepository.Active(context.ShareLinks, Now).ToQueryString());
  }

  [Fact]
  public void AllowListeningMigration_DisablesListeningOnlyForExistingInstallations()
  {
    var migration = new Added_ShareLinkAllowListening();

    var up = Assert.Single(migration.UpOperations.OfType<SqlOperation>()).Sql;
    var down = Assert.Single(migration.DownOperations.OfType<SqlOperation>()).Sql;

    Assert.Contains("INSERT INTO public.settings (setting_id, key, value) SELECT gen_random_uuid(), 'Share.UserAllowListening', 'False'", up);
    Assert.Contains("WHERE EXISTS (SELECT 1 FROM public.records) OR EXISTS (SELECT 1 FROM public.share_links) ON CONFLICT (key) DO NOTHING", up);
    Assert.Equal("DELETE FROM public.settings WHERE key = 'Share.UserAllowListening';", down);
  }
}
