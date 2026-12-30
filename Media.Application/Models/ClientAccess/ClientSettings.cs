namespace Media.Application.Models.ClientAccess;

/// <summary>
/// Personal settings of a client backed up on the server.
/// </summary>
/// <param name="Payload">The settings or null, if the client has no settings on the server.</param>
/// <param name="TransferRevision">Revision, which is increased whenever settings are transferred to the client.</param>
public record ClientSettings(ClientSettingsPayload? Payload, long TransferRevision);
