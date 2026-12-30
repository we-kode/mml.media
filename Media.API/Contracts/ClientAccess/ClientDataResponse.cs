using Media.Application.Models;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Messaging;
using Media.Application.Models.Sharing;
using System.Collections.Generic;

namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// Personal data, which the media service stores about the requesting client.
/// </summary>
/// <param name="Favorites">Favorite lists backed up on the server.</param>
/// <param name="Settings">Personal settings backed up on the server or null.</param>
/// <param name="ShareLinks">Active share links created by the client.</param>
/// <param name="Notifications">Notifications addressed to the client by name.</param>
public record ClientDataResponse(
  IList<ClientDataFavoriteList> Favorites,
  ClientSettingsPayload? Settings,
  IList<ShareLinkInfo> ShareLinks,
  IList<ClientDataNotification> Notifications);
