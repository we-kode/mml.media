using Media.Application.Contracts.Repositories.ClientAccess;
using Media.Application.Models.ClientAccess;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DBClientSetting = Media.DBContext.Models.ClientSetting;

namespace Media.Infrastructure.Repositories.ClientAccess;

public class SqlClientSettingsRepository(Func<ApplicationDBContext> contextFactory) : IClientSettingsRepository
{
  public ClientSettings Load(string clientId)
  {
    using var context = contextFactory();
    var settings = context.ClientSettings
      .Where(s => s.ClientId == clientId)
      .Select(s => new { s.Payload, s.TransferRevision })
      .FirstOrDefault();
    return settings == null
      ? new ClientSettings(null, 0)
      : new ClientSettings(JsonSerializer.Deserialize<ClientSettingsPayload>(settings.Payload, JsonSerializerOptions.Web), settings.TransferRevision);
  }

  public async Task<bool> Save(string clientId, ClientSettingsPayload payload, long transferRevision)
  {
    var json = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web);
    using var context = contextFactory();
    var updated = await context.ClientSettings
      .Where(s => s.ClientId == clientId && s.TransferRevision == transferRevision)
      .ExecuteUpdateAsync(u => u.SetProperty(s => s.Payload, json))
      .ConfigureAwait(false);
    if (updated > 0)
    {
      return true;
    }

    if (await context.ClientSettings.AnyAsync(s => s.ClientId == clientId).ConfigureAwait(false))
    {
      return false;
    }

    context.ClientSettings.Add(new DBClientSetting { ClientId = clientId, Payload = json });
    try
    {
      await context.SaveChangesAsync().ConfigureAwait(false);
      return true;
    }
    catch (DbUpdateException)
    {
      // The settings were created in parallel, e.g. by a transfer, so the client has to load them first.
      return false;
    }
  }

  public async Task Delete(string clientId)
  {
    using var context = contextFactory();
    await context.ClientSettings.Where(s => s.ClientId == clientId).ExecuteDeleteAsync().ConfigureAwait(false);
  }

  public async Task<bool> Transfer(string sourceClientId, string targetClientId)
  {
    using var context = contextFactory();
    var payload = await context.ClientSettings
      .Where(s => s.ClientId == sourceClientId)
      .Select(s => s.Payload)
      .FirstOrDefaultAsync()
      .ConfigureAwait(false);
    if (payload == null)
    {
      return false;
    }

    if (await ReplaceTarget(context, targetClientId, payload).ConfigureAwait(false))
    {
      return true;
    }

    context.ClientSettings.Add(new DBClientSetting { ClientId = targetClientId, Payload = payload, TransferRevision = 1 });
    try
    {
      await context.SaveChangesAsync().ConfigureAwait(false);
    }
    catch (DbUpdateException)
    {
      // The target saved its settings in parallel, so they are replaced.
      using var retry = contextFactory();
      await ReplaceTarget(retry, targetClientId, payload).ConfigureAwait(false);
    }

    return true;
  }

  private static async Task<bool> ReplaceTarget(ApplicationDBContext context, string targetClientId, string payload) =>
    await context.ClientSettings
      .Where(s => s.ClientId == targetClientId)
      .ExecuteUpdateAsync(u => u
        .SetProperty(s => s.Payload, payload)
        .SetProperty(s => s.TransferRevision, s => s.TransferRevision + 1))
      .ConfigureAwait(false) > 0;
}
