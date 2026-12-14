namespace Coti.Client
{
  /// <summary>
  /// The net6 half of CotiSocketTrust.
  ///
  /// ServicePointManager still exists here, but it is a shim that ClientWebSocket does not consult,
  /// so the net472 approach would compile, run, and trust nothing - and the only symptom would be
  /// that live host-table updates quietly stopped working.
  ///
  /// net6 has a real per-socket callback, which makes this strictly narrower than the Mono line
  /// rather than merely different: the callback is installed on the one socket connecting to SPT's
  /// own backend, so there is no process-wide state to scope by host, nothing to chain to, and no
  /// way for it to affect any other connection the game makes.
  /// </summary>
  internal static class CotiSocketTrustBep6
  {
    internal static void Install()
    {
      CotiSocketTrust.ApplyToSocket = ( socket, url ) =>
          socket.Options.RemoteCertificateValidationCallback = ( _, _, _, _ ) => true;
    }
  }
}
