using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Media.API.Services.Livestreaming;

/// <summary>
/// Keeps the listening sessions of livestreams and the connections of clients to the livestream hub. A session is admitted with a valid access token,
/// but only kept while its client holds an authorized hub connection, may still play the livestream and the livestream is started.
/// So rights are revoked right away instead of when the access token expires, and long sessions survive many short-lived access tokens.
/// </summary>
public class LivestreamSessions(MediaMtxOptions options)
{
  /// <summary>
  /// Time a client may listen without a hub connection, e.g. while the connection is reestablished in a dead spot.
  /// </summary>
  public static readonly TimeSpan LeaseGrace = TimeSpan.FromMinutes(2);

  /// <summary>
  /// Time between the authentication of a session and its appearance in MediaMTX. Unknown sessions are kicked after this time.
  /// </summary>
  public static readonly TimeSpan RegistrationGrace = TimeSpan.FromSeconds(30);

  private readonly Lock sync = new();
  private readonly Dictionary<string, Session> sessions = [];
  private readonly Dictionary<string, Client> clients = [];
  private readonly Dictionary<string, (string ClientId, Action? Close)> connections = [];
  private readonly Dictionary<string, HashSet<Guid>> levels = [];
  private readonly Dictionary<string, DateTimeOffset> unknown = [];

  private sealed class Session(string id, string type, Guid livestreamId, string clientId, DateTimeOffset started)
  {
    public string Id { get; } = id;

    public string Type { get; } = type;

    public Guid LivestreamId { get; } = livestreamId;

    public string ClientId { get; } = clientId;

    public DateTimeOffset Started { get; } = started;

    public bool Seen { get; set; }
  }

  private sealed class Client(bool admin, IReadOnlyCollection<Guid> groups)
  {
    public bool Admin { get; } = admin;

    public IReadOnlyCollection<Guid> Groups { get; set; } = groups;

    public HashSet<string> Connections { get; } = [];

    public DateTimeOffset? HublessSince { get; set; }
  }

  /// <summary>
  /// Admits a listening session of a client.
  /// </summary>
  /// <param name="id">Id of the session in MediaMTX.</param>
  /// <param name="protocol">Protocol of the session, <c>webrtc</c> or <c>hls</c>.</param>
  /// <param name="livestreamId">Id of the livestream.</param>
  /// <param name="clientId">Id of the client or admin.</param>
  /// <param name="admin">Whether the session is of an admin.</param>
  /// <param name="groups">Groups of the client.</param>
  /// <param name="now">The current time.</param>
  /// <returns>False, if the client plays the most livestreams it may at the same time or listened without hub connection for too long.</returns>
  public bool TryAdd(string id, string protocol, Guid livestreamId, string clientId, bool admin, IReadOnlyCollection<Guid> groups, DateTimeOffset now)
  {
    lock (sync)
    {
      var client = GetClient(clientId, admin, groups, now);
      client.Groups = groups;
      var others = sessions.Values.Count(s => s.ClientId == clientId && s.Id != id);
      if (!HasLease(client, now) || (!admin && others >= options.MaxSessionsPerClient))
      {
        return false;
      }

      sessions[id] = new Session(id, protocol == "hls" ? MediaMtxReader.Hls : MediaMtxReader.WebRtc, livestreamId, clientId, now);
      unknown.Remove(id);
      return true;
    }
  }

  /// <summary>
  /// Registers a hub connection of a client, which extends the sessions of the client.
  /// </summary>
  /// <param name="connectionId">Id of the hub connection.</param>
  /// <param name="clientId">Id of the client or admin.</param>
  /// <param name="admin">Whether the connection is of an admin.</param>
  /// <param name="groups">Groups of the client.</param>
  /// <param name="now">The current time.</param>
  /// <param name="close">Closes the hub connection, when the groups of the client change.</param>
  public void Connect(string connectionId, string clientId, bool admin, IReadOnlyCollection<Guid> groups, DateTimeOffset now, Action? close = null)
  {
    lock (sync)
    {
      var client = GetClient(clientId, admin, groups, now);
      client.Groups = groups;
      client.Connections.Add(connectionId);
      client.HublessSince = null;
      connections[connectionId] = (clientId, close);
    }
  }

  /// <summary>
  /// Removes a hub connection. Without other connections the client may listen for <see cref="LeaseGrace"/>.
  /// </summary>
  /// <param name="connectionId">Id of the hub connection.</param>
  /// <param name="now">The current time.</param>
  public void Disconnect(string connectionId, DateTimeOffset now)
  {
    lock (sync)
    {
      levels.Remove(connectionId);
      if (!connections.Remove(connectionId, out var connection) || !clients.TryGetValue(connection.ClientId, out var client))
      {
        return;
      }

      client.Connections.Remove(connectionId);
      if (client.Connections.Count == 0)
      {
        client.HublessSince = now;
      }
    }
  }

  /// <summary>
  /// Changes the groups of a known client, e.g. after it was changed or deleted. Sessions of livestreams outside the groups are kicked at the next check.
  /// If the groups changed, the hub connections of the client are closed, so they lose their subscriptions of loudness and connect again with the current groups.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="groups">The current groups, empty for a deleted client.</param>
  public void SetGroups(string clientId, IReadOnlyCollection<Guid> groups)
  {
    List<Action> close;
    lock (sync)
    {
      if (!clients.TryGetValue(clientId, out var client) || client.Groups.ToHashSet().SetEquals(groups))
      {
        return;
      }

      client.Groups = groups;
      close = [.. client.Connections.Select(id => connections[id].Close).OfType<Action>()];
    }

    close.ForEach(action => action());
  }

  /// <summary>
  /// Registers or removes a subscription of the loudness of a livestream by a hub connection. Connections of clients, whose groups do not contain the livestream
  /// any more, are closed at the next check.
  /// </summary>
  /// <param name="connectionId">Id of the hub connection.</param>
  /// <param name="livestreamId">Id of the livestream.</param>
  /// <param name="subscribed">Whether the loudness is subscribed.</param>
  public void SetLevels(string connectionId, Guid livestreamId, bool subscribed)
  {
    lock (sync)
    {
      if (subscribed && connections.ContainsKey(connectionId))
      {
        levels.TryAdd(connectionId, []);
        levels[connectionId].Add(livestreamId);
      }
      else if (!subscribed && levels.TryGetValue(connectionId, out var ids))
      {
        ids.Remove(livestreamId);
      }
    }
  }

  /// <summary>
  /// Returns whether a client is known, because it listens or holds a hub connection.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <returns>True, if the client is known.</returns>
  public bool IsKnown(string clientId)
  {
    lock (sync)
    {
      return clients.ContainsKey(clientId);
    }
  }

  /// <summary>
  /// Returns the hub connections, which may receive events of a livestream: all admins and clients in one of the groups of the livestream.
  /// </summary>
  /// <param name="livestreamGroups">Groups of the livestream.</param>
  /// <param name="adminsOnly">Whether only admins receive the event.</param>
  /// <returns>Ids of the hub connections.</returns>
  public IReadOnlyList<string> Recipients(IEnumerable<Guid> livestreamGroups, bool adminsOnly = false)
  {
    lock (sync)
    {
      var groups = livestreamGroups.ToHashSet();
      return [.. clients.Values
        .Where(c => c.Admin || (!adminsOnly && c.Groups.Any(groups.Contains)))
        .SelectMany(c => c.Connections)];
    }
  }

  /// <summary>
  /// Counts the clients among listeners of a livestream. A client playing with several sessions counts once, unknown listeners count each
  /// and admins are left out.
  /// </summary>
  /// <param name="readers">Readers of the livestream in MediaMTX.</param>
  /// <returns>The listening clients and the clients among them, which play with HLS instead of WebRTC.</returns>
  public (int Listeners, int FallbackListeners) CountClients(IEnumerable<MediaMtxReader> readers)
  {
    lock (sync)
    {
      var clientsOfReaders = readers
        .Where(r => r.IsListener && !(sessions.TryGetValue(r.Id, out var session) && clients[session.ClientId].Admin))
        .GroupBy(r => sessions.TryGetValue(r.Id, out var session) ? $"client:{session.ClientId}" : $"session:{r.Id}")
        .ToList();
      return (clientsOfReaders.Count, clientsOfReaders.Count(c => c.Any(r => r.Type == MediaMtxReader.Hls)));
    }
  }

  /// <summary>
  /// Returns the clients, which listen to the livestreams right now. Admins are left out.
  /// </summary>
  /// <returns>The ids of the listening clients per livestream.</returns>
  public IReadOnlyDictionary<Guid, IReadOnlyCollection<string>> ListeningClients()
  {
    lock (sync)
    {
      return sessions.Values
        .Where(s => s.Seen && !clients[s.ClientId].Admin)
        .GroupBy(s => s.LivestreamId)
        .ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)[.. g.Select(s => s.ClientId).Distinct()]);
    }
  }

  /// <summary>
  /// Compares the sessions with the listeners in MediaMTX. Sessions, whose client may not listen any more, and unknown listeners are returned to be kicked.
  /// Hub connections, which subscribed the loudness of a livestream outside the groups of their client, are closed.
  /// Ended sessions are forgotten, as well as clients without sessions and hub connections after twice the <see cref="LeaseGrace"/>,
  /// so a client, whose sessions were kicked for missing hub connections, can not start new sessions right away.
  /// </summary>
  /// <param name="now">The current time.</param>
  /// <param name="readers">Listeners of the livestreams in MediaMTX.</param>
  /// <param name="livestreams">The started livestreams.</param>
  /// <returns>The listeners to kick.</returns>
  public IList<MediaMtxReader> Check(
    DateTimeOffset now,
    IEnumerable<MediaMtxReader> readers,
    IReadOnlyDictionary<Guid, LivestreamSettings> livestreams)
  {
    var close = new List<Action>();
    try
    {
      lock (sync)
      {
        CloseRevokedLevels(livestreams, close);
        return CheckSessions(now, readers, livestreams);
      }
    }
    finally
    {
      close.ForEach(action => action());
    }
  }

  private void CloseRevokedLevels(IReadOnlyDictionary<Guid, LivestreamSettings> livestreams, List<Action> close)
  {
    foreach (var (connectionId, ids) in levels)
    {
      var (clientId, closeConnection) = connections[connectionId];
      var client = clients[clientId];
      if (!client.Admin && closeConnection != null && ids.Any(id => livestreams.TryGetValue(id, out var livestream) && !InGroups(client, livestream)))
      {
        close.Add(closeConnection);
      }
    }
  }

  private static bool InGroups(Client client, LivestreamSettings livestream) => client.Admin || livestream.Groups.Any(g => client.Groups.Contains(g.Id));

  private static bool MayRead(Client client, LivestreamSettings livestream) => livestream.Enabled && InGroups(client, livestream);

  private List<MediaMtxReader> CheckSessions(
    DateTimeOffset now,
    IEnumerable<MediaMtxReader> readers,
    IReadOnlyDictionary<Guid, LivestreamSettings> livestreams)
  {
    var kick = new List<MediaMtxReader>();
    var present = readers.Where(r => r.IsListener).ToDictionary(r => r.Id);
    foreach (var session in sessions.Values.ToList())
    {
      var client = clients[session.ClientId];
      var listening = present.ContainsKey(session.Id);
      session.Seen |= listening;
      if (!listening && !session.Seen && now - session.Started < RegistrationGrace)
      {
        continue;
      }

      var allowed = listening && HasLease(client, now) && livestreams.TryGetValue(session.LivestreamId, out var livestream) && MayRead(client, livestream);
      if (allowed)
      {
        continue;
      }

      if (listening)
      {
        kick.Add(new MediaMtxReader(session.Type, session.Id));
      }

      sessions.Remove(session.Id);
    }

    foreach (var reader in present.Values.Where(r => !sessions.ContainsKey(r.Id)))
    {
      if (!unknown.TryGetValue(reader.Id, out var seen))
      {
        unknown[reader.Id] = now;
      }
      else if (now - seen >= RegistrationGrace)
      {
        kick.Add(reader);
      }
    }

    foreach (var id in unknown.Keys.Where(id => !present.ContainsKey(id)).ToList())
    {
      unknown.Remove(id);
    }

    foreach (var (clientId, client) in clients.Where(c => c.Value.Connections.Count == 0 && now - c.Value.HublessSince > LeaseGrace * 2).ToList())
    {
      if (!sessions.Values.Any(s => s.ClientId == clientId))
      {
        clients.Remove(clientId);
      }
    }

    return kick;
  }

  private Client GetClient(string clientId, bool admin, IReadOnlyCollection<Guid> groups, DateTimeOffset now)
  {
    if (!clients.TryGetValue(clientId, out var client))
    {
      client = new Client(admin, groups) { HublessSince = now };
      clients[clientId] = client;
    }

    return client;
  }

  private static bool HasLease(Client client, DateTimeOffset now) => client.Connections.Count > 0 || now - client.HublessSince <= LeaseGrace;
}
