using Media.Application.Models.ClientAccess;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Repositories.ClientAccess;

/// <summary>
/// Stores the personal settings of clients, which mirror the settings chosen on their devices.
/// </summary>
public interface IClientSettingsRepository
{
  /// <summary>
  /// Loads the settings of a client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  ClientSettings Load(string clientId);

  /// <summary>
  /// Replaces the settings of a client, if no settings were transferred to the client in the meantime.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="payload">The settings.</param>
  /// <param name="transferRevision">Transfer revision known by the client.</param>
  /// <returns>True, if the settings were saved, false if the transfer revision is outdated.</returns>
  Task<bool> Save(string clientId, ClientSettingsPayload payload, long transferRevision);

  /// <summary>
  /// Deletes the settings of a client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  Task Delete(string clientId);

  /// <summary>
  /// Replaces the settings of one client with the settings of another client and increases the transfer revision of the target.
  /// </summary>
  /// <param name="sourceClientId">Id of the client, whose settings are copied.</param>
  /// <param name="targetClientId">Id of the client, who receives the settings.</param>
  /// <returns>True, if the source had settings to copy.</returns>
  Task<bool> Transfer(string sourceClientId, string targetClientId);
}
