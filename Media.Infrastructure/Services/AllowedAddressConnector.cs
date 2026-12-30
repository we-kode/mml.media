using Media.Application.Constants.Livestreaming;
using Media.Infrastructure.Exceptions;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.Services;

/// <summary>
/// Connects http clients only to allowed addresses. The addresses are checked when connecting, so a changed name resolution can not reach a forbidden address.
/// </summary>
public static class AllowedAddressConnector
{
  /// <summary>
  /// Connects to the first resolved address of the requested host, which is allowed.
  /// </summary>
  /// <param name="context">The connection context of the request.</param>
  /// <param name="isAllowed">Returns whether an address may be connected.</param>
  /// <param name="cancellationToken">Cancels the connection.</param>
  /// <returns>The stream of the connection.</returns>
  /// <exception cref="HttpRequestException">If no address of the host is allowed.</exception>
  public static async ValueTask<System.IO.Stream> Connect(SocketsHttpConnectionContext context, Func<IPAddress, bool> isAllowed, CancellationToken cancellationToken)
  {
    var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
    var allowed = addresses.Where(isAllowed).ToArray();
    if (allowed.Length == 0)
    {
      throw new SourceRequestException(LivestreamTestReasons.ForbiddenTarget, $"Connections to '{context.DnsEndPoint.Host}' are not allowed.");
    }

    var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
    try
    {
      await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
      return new NetworkStream(socket, ownsSocket: true);
    }
    catch
    {
      socket.Dispose();
      throw;
    }
  }
}
