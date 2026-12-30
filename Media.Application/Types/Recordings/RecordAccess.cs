namespace Media.Application.Types.Recordings;

/// <summary>
/// Whether a requester may access a record.
/// </summary>
public enum RecordAccess
{
  Granted,
  NotFound,
  Denied,
}
