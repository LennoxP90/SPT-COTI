#if !SPT40
using System;
using System.Net;
using System.Net.Security;

namespace Coti.Client
{
  /// <summary>
  /// The net472 half of CotiSocketTrust. A ClientWebSocket offers no per-socket certificate hook
  /// here, so the only lever is ServicePointManager's process-wide callback. Scoped to the SPT
  /// backend's host and port, and chained to whatever was already installed.
  ///
  /// Unchanged from what the 4.1 line has always done; it is in its own file only because net6
  /// needs a different answer.
  /// </summary>
  internal static class CotiSocketTrustBep5
  {
    internal static void Install()
    {
      CotiSocketTrust.InstallProcessWide = TrustSptCertificate;
    }

    private static void TrustSptCertificate( Uri url )
    {
      var previous = ServicePointManager.ServerCertificateValidationCallback;

      ServicePointManager.ServerCertificateValidationCallback =
          ( sender, certificate, chain, errors ) =>
          {
            var request = sender as WebRequest;
            var host = request?.RequestUri?.Host ?? ( sender as string );
            var port = request?.RequestUri?.Port ?? -1;

            if( string.Equals( host, url.Host, StringComparison.OrdinalIgnoreCase )
                && ( port == -1 || port == url.Port ) )
            {
              return true;
            }

            return previous == null
                ? errors == SslPolicyErrors.None
                : previous( sender, certificate, chain, errors );
          };
    }
  }
}
#endif
