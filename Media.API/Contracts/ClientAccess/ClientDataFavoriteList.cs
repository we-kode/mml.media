using Media.Application.Models.ClientAccess;
using System.Collections.Generic;

namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// A favorite list of the requesting client with all its entries.
/// </summary>
/// <param name="Name">Name of the list.</param>
/// <param name="Entries">Entries of the list.</param>
public record ClientDataFavoriteList(string Name, IList<FavoriteEntry> Entries);
