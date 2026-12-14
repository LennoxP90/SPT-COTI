#if !SPT40
using System;
using System.Net.WebSockets;

namespace Coti.Client
{
  /// <summary>
  /// How the host-update socket is told to trust SPT's self-signed certificate, which has no
  /// answer that works on both runtimes.
  ///
  /// Under net472 a ClientWebSocket offers no per-socket hook, so the only lever is
  /// ServicePointManager's process-wide callback. Under net6 that callback is a shim that
  /// ClientWebSocket does not consult, and there is a real per-socket
  /// ClientWebSocketOptions.RemoteCertificateValidationCallback instead.
  ///
  /// Getting this wrong is quiet rather than loud: the connect throws, the loop logs once and
  /// retries every five seconds forever, and the only visible symptom is that an edit made in the
  /// server's web editor never reaches a running game.
  /// </summary>
  internal static class CotiSocketTrust
  {
    /// <summary>Installed once before the connect loop starts.</summary>
    internal static Action<Uri> InstallProcessWide = _ => { };

    /// <summary>Applied to each socket before it connects.</summary>
    internal static Action<ClientWebSocket, Uri> ApplyToSocket = ( socket, url ) => { };
  }
}
#endif
