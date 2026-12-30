using Media.Application.Models.Livestreaming;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Livestreaming;

/// <summary>
/// Configures the paths of MediaMTX and loads their state with its internal control api.
/// </summary>
public interface IMediaMtxClient
{
  /// <summary>
  /// Loads the state of all paths, which have a source or readers.
  /// </summary>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The paths.</returns>
  Task<IList<MediaMtxPath>> ListPaths(CancellationToken cancellationToken = default);

  /// <summary>
  /// Loads the names of all configured paths.
  /// </summary>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The names of the configured paths.</returns>
  Task<IList<string>> ListConfiguredPaths(CancellationToken cancellationToken = default);

  /// <summary>
  /// Loads the ports, at which encoders send with RTMP or SRT.
  /// </summary>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The ports, null for switched off ways.</returns>
  Task<MediaMtxIngestPorts> IngestPorts(CancellationToken cancellationToken = default);

  /// <summary>
  /// Loads the configuration of a path.
  /// </summary>
  /// <param name="name">The name of the path.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The configuration with all values or null, if the path is not configured.</returns>
  Task<JsonObject?> GetPath(string name, CancellationToken cancellationToken = default);

  /// <summary>
  /// Adds a path or replaces its configuration.
  /// </summary>
  /// <param name="name">Name of the path.</param>
  /// <param name="configuration">Configuration of the path, which may contain credentials of the source.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  Task SetPath(string name, JsonObject configuration, CancellationToken cancellationToken = default);

  /// <summary>
  /// Removes a path and disconnects its source and readers.
  /// </summary>
  /// <param name="name">Name of the path.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  Task DeletePath(string name, CancellationToken cancellationToken = default);

  /// <summary>
  /// Disconnects a listener. A session, which already ended, is ignored.
  /// </summary>
  /// <param name="type">Type of the session, <see cref="MediaMtxReader.WebRtc"/> or <see cref="MediaMtxReader.Hls"/>.</param>
  /// <param name="id">Id of the session.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  Task Kick(string type, string id, CancellationToken cancellationToken = default);
}
