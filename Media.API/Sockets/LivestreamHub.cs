using Media.API.Authorization;
using Media.API.Extensions;
using Media.API.Services.ClientAccess;
using Media.API.Services.Livestreaming;
using Media.Application.Constants;
using Media.Application.Constants.Livestreaming;
using Media.Application.Contracts.Repositories.Livestreaming;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Media.API.Sockets;

/// <summary>
/// SignalR hub informing admins and clients about livestreams. Admins receive all events, clients the states of the livestreams of their groups.
/// The connection of a client keeps its listening sessions alive and is closed when its access token expires or its groups change.
/// </summary>
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class LivestreamHub(LivestreamSessions sessions, IAuthorizationClient authClient, ILivestreamRepository repository, LivestreamLevelReader levels) : Hub
{
  private const string LevelPrefix = "levels:";

  /// <summary>
  /// Returns the name of the SignalR group receiving the loudness of a livestream.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <returns>The name of the group.</returns>
  public static string LevelGroup(Guid id) => $"{LevelPrefix}{id}";

  public override async Task OnConnectedAsync()
  {
    var clientId = Context.User?.GetClaim(OpenIddictConstants.Claims.Subject);
    if (string.IsNullOrEmpty(clientId) || Context.GetHttpContext() is not { } context)
    {
      Context.Abort();
      return;
    }

    var admin = context.IsAdmin();
    if (admin && !await MayWatch(clientId).ConfigureAwait(false))
    {
      Context.Abort();
      return;
    }

    sessions.Connect(Context.ConnectionId, clientId, admin, admin ? [] : await authClient.GetGroups(clientId).ConfigureAwait(false) ?? [], DateTimeOffset.UtcNow, Context.Abort);
    await base.OnConnectedAsync().ConfigureAwait(false);
  }

  public override async Task OnDisconnectedAsync(Exception? exception)
  {
    sessions.Disconnect(Context.ConnectionId, DateTimeOffset.UtcNow);
    foreach (var subscription in Context.Items.Values.OfType<IDisposable>().ToList())
    {
      subscription.Dispose();
    }

    Context.Items.Clear();
    await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
  }

  /// <summary>
  /// Sends the loudness of a livestream to this connection, until it is unsubscribed. Admins may subscribe all livestreams,
  /// clients the started livestreams of their groups.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  /// <exception cref="HubException">If the livestream does not exist, may not be read or too many livestreams are subscribed.</exception>
  public async Task SubscribeLevels(Guid id)
  {
    var key = LevelGroup(id);
    if (Context.Items.ContainsKey(key))
    {
      return;
    }

    if (Context.Items.Count >= LivestreamEvents.MaxLevelSubscriptions || !await MayRead(id).ConfigureAwait(false))
    {
      throw new HubException("FORBIDDEN");
    }

    Context.Items[key] = levels.Subscribe(id);
    sessions.SetLevels(Context.ConnectionId, id, true);
    await Groups.AddToGroupAsync(Context.ConnectionId, key).ConfigureAwait(false);
  }

  /// <summary>
  /// Stops sending the loudness of a livestream to this connection.
  /// </summary>
  /// <param name="id">Id of the livestream.</param>
  public async Task UnsubscribeLevels(Guid id)
  {
    var key = LevelGroup(id);
    if (Context.Items.TryGetValue(key, out var subscription) && Context.Items.Remove(key))
    {
      (subscription as IDisposable)?.Dispose();
      sessions.SetLevels(Context.ConnectionId, id, false);
      await Groups.RemoveFromGroupAsync(Context.ConnectionId, key).ConfigureAwait(false);
    }
  }

  // checks the current permissions, since the connection outlives changes of them.
  private async Task<bool> MayWatch(string? userId)
    => long.TryParse(userId, out var id) && (await authClient.GetAdminPermissions(id, Context.User?.GetAuthorizationId()).ConfigureAwait(false))?.HasAny(Permissions.Livestreams.View) == true;

  private async Task<bool> MayRead(Guid id)
  {
    if (!repository.Exists(id) || Context.GetHttpContext() is not { } context)
    {
      return false;
    }

    if (context.IsAdmin())
    {
      return await MayWatch(Context.User?.GetClaim(OpenIddictConstants.Claims.Subject)).ConfigureAwait(false);
    }

    return repository.Load(id).Enabled && repository.IsInGroup(id, await context.ClientGroups(authClient).ConfigureAwait(false));
  }
}
