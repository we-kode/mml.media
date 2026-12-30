using Media.API.Services.Livestreaming;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Livestreaming;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Media.Test.Livestreaming;

public class LivestreamSessionsTests
{
  private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
  private readonly LivestreamSessions sessions = new(new MediaMtxOptions());
  private readonly Guid group = Guid.NewGuid();
  private readonly LivestreamSettings livestream;
  private readonly Dictionary<Guid, LivestreamSettings> livestreams;

  public LivestreamSessionsTests()
  {
    livestream = new LivestreamSettings { RecordId = Guid.NewGuid(), Enabled = true, Groups = [new Group(group, "group", false)] };
    livestreams = new() { [livestream.RecordId] = livestream };
  }

  private static MediaMtxReader WebRtc(string id) => new(MediaMtxReader.WebRtc, id);

  private IList<MediaMtxReader> Check(TimeSpan after, params MediaMtxReader[] readers) =>
    sessions.Check(Now + after, readers, livestreams);

  [Fact]
  public void Check_ClientWithHubConnection_KeepsListening()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));

    Assert.Empty(Check(TimeSpan.FromHours(3), WebRtc("a")));
  }

  [Fact]
  public void Check_HubConnectionLostLongerThanTheGrace_KicksTheSession()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));
    sessions.Disconnect("connection", Now.AddMinutes(1));

    Assert.Empty(Check(TimeSpan.FromMinutes(1) + LivestreamSessions.LeaseGrace, WebRtc("a")));
    Assert.Equal([WebRtc("a")], Check(TimeSpan.FromMinutes(1) + LivestreamSessions.LeaseGrace + TimeSpan.FromSeconds(1), WebRtc("a")));
    Assert.False(sessions.TryAdd("b", "webrtc", livestream.RecordId, "client", false, [group], Now.AddMinutes(4)));
  }

  [Fact]
  public void Check_GroupRemovedOrLivestreamStopped_KicksTheSessions()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    sessions.Connect("admin-connection", "admin", true, [], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("b", "hls", livestream.RecordId, "admin", true, [], Now));

    sessions.SetGroups("client", []);
    Assert.Equal([WebRtc("a")], Check(TimeSpan.FromSeconds(1), WebRtc("a"), new(MediaMtxReader.Hls, "b")));

    livestream.Enabled = false;
    Assert.Equal([new MediaMtxReader(MediaMtxReader.Hls, "b")], Check(TimeSpan.FromSeconds(2), new MediaMtxReader(MediaMtxReader.Hls, "b")));
  }

  [Fact]
  public void Check_UnknownListeners_AreKickedAfterTheRegistrationGrace()
  {
    Assert.Empty(Check(TimeSpan.Zero, WebRtc("x"), new("rtspSession", "media")));
    Assert.Empty(Check(LivestreamSessions.RegistrationGrace - TimeSpan.FromSeconds(1), WebRtc("x")));

    Assert.Equal([WebRtc("x")], Check(LivestreamSessions.RegistrationGrace, WebRtc("x"), new("rtspSession", "media")));
  }

  [Fact]
  public void Check_EndedSessions_AreForgotten()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("b", "webrtc", livestream.RecordId, "client", false, [group], Now));
    Check(TimeSpan.FromSeconds(5), WebRtc("a"));

    Assert.Empty(Check(TimeSpan.FromMinutes(10)));

    Assert.Empty(sessions.ListeningClients());
    Assert.True(sessions.TryAdd("c", "webrtc", livestream.RecordId, "client", false, [group], Now.AddMinutes(10)));
    Assert.True(sessions.TryAdd("d", "webrtc", livestream.RecordId, "client", false, [group], Now.AddMinutes(10)));
  }

  [Fact]
  public void CountClients_CountsAClientWithSeveralSessionsOnceAndUnknownListenersEach()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("b", "hls", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("c", "webrtc", livestream.RecordId, "admin", true, [], Now));

    var counts = sessions.CountClients([WebRtc("a"), new(MediaMtxReader.Hls, "b"), WebRtc("c"), WebRtc("unknown"), new("rtspSession", "media")]);

    Assert.Equal((2, 1), counts);
  }

  [Fact]
  public void ListeningClients_OnlyClientsWhoseSessionsAppearedWithoutAdmins()
  {
    sessions.Connect("connection", "client", false, [group], Now);
    Assert.True(sessions.TryAdd("a", "webrtc", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("b", "hls", livestream.RecordId, "client", false, [group], Now));
    Assert.True(sessions.TryAdd("c", "webrtc", livestream.RecordId, "admin", true, [], Now));
    Assert.True(sessions.TryAdd("d", "webrtc", livestream.RecordId, "other", false, [group], Now));
    Check(TimeSpan.FromSeconds(1), WebRtc("a"), new(MediaMtxReader.Hls, "b"), WebRtc("c"));

    Assert.Equal(["client"], sessions.ListeningClients()[livestream.RecordId]);
  }

  [Fact]
  public void SetGroups_ChangedGroups_CloseTheHubConnectionsOfTheClient()
  {
    var closed = 0;
    sessions.Connect("connection", "client", false, [group], Now, () => closed++);

    sessions.SetGroups("client", [group]);
    Assert.Equal(0, closed);
    sessions.SetGroups("client", []);
    Assert.Equal(1, closed);
  }

  [Fact]
  public void Check_LoudnessOfALivestreamRemovedFromTheGroups_ClosesTheHubConnection()
  {
    var closed = new List<string>();
    sessions.Connect("member", "member", false, [group], Now, () => closed.Add("member"));
    sessions.Connect("admin", "admin", true, [], Now, () => closed.Add("admin"));
    sessions.SetLevels("member", livestream.RecordId, true);
    sessions.SetLevels("admin", livestream.RecordId, true);

    Check(TimeSpan.Zero);
    Assert.Empty(closed);
    livestream.Groups.Clear();
    Check(TimeSpan.FromSeconds(1));
    Assert.Equal(["member"], closed);

    closed.Clear();
    sessions.SetLevels("member", livestream.RecordId, false);
    Check(TimeSpan.FromSeconds(2));
    Assert.Empty(closed);
  }

  [Fact]
  public void Recipients_AdminsAndClientsOfTheGroups()
  {
    sessions.Connect("admin", "admin", true, [], Now);
    sessions.Connect("member", "member", false, [group], Now);
    sessions.Connect("stranger", "stranger", false, [Guid.NewGuid()], Now);

    Assert.Equal(["admin", "member"], sessions.Recipients([group]).Order());
    Assert.Equal(["admin"], sessions.Recipients([group], true));
    sessions.Disconnect("member", Now);
    Assert.Equal(["admin"], sessions.Recipients([group]));
  }
}
