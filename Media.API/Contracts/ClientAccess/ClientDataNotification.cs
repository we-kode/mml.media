using System;

namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// A notification addressed to the requesting client by name.
/// </summary>
/// <param name="Title">Title of the notification.</param>
/// <param name="ValidFrom">Start of the validity or null.</param>
/// <param name="ValidTo">End of the validity or null.</param>
public record ClientDataNotification(string Title, DateTime? ValidFrom, DateTime? ValidTo);
