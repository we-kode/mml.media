namespace Media.API.Contracts.ClientAccess;

/// <summary>
/// State of the favorites of the requesting client.
/// </summary>
/// <param name="TransferRevision">Revision, which is increased whenever favorites are transferred to the client.</param>
/// <param name="LimitReached">True, if new lists or entries were ignored, because the client reached the limit of its favorites.</param>
public record FavoriteStateResponse(long TransferRevision, bool LimitReached = false);
