using System;
using System.Collections.Generic;

namespace Media.Application.Models.ClientAccess;

/// <summary>
/// What the identity service allows a client.
/// </summary>
/// <param name="IsApproved">Whether an admin approved the client. Until then it receives no data.</param>
/// <param name="IsConfirmed">Whether no code of the device has to be confirmed anymore.</param>
/// <param name="Groups">Ids of the groups of the client, empty until it is approved.</param>
public record ClientAccessState(bool IsApproved, bool IsConfirmed, List<Guid> Groups);
