using Media.Application.Models.Federation;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Federation;

/// <summary>
/// Sends records to partner instances.
/// </summary>
public interface IFederationRecordSender
{
  /// <summary>
  /// Executes a queued record operation against a partner.
  /// </summary>
  /// <param name="job">The operation.</param>
  /// <param name="peer">The partner.</param>
  /// <returns><see cref="FederationJobResult"/></returns>
  Task<FederationJobResult> Execute(FederationJob job, Peer peer);
}
