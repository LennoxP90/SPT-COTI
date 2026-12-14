#if !SPT40
using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace Coti.Client
{
  /// <summary>
  /// Listens for the server's "host table changed" push and re-fetches, so an edit made in the
  /// server's web editor reaches a running game. The frame carries no payload; /coti/hosts stays
  /// the one source of the table.
  /// </summary>
  public static class CotiHostSocketClient
  {
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds( 5 );

    private static bool _started;

    /// <summary>
    /// Fire and forget from Awake. Reconnects for the life of the process.
    /// </summary>
    public static void Start()
    {
      if( _started )
        return;

      _started = true;
      Task.Run( ListenForeverAsync );
    }

    private static async Task ListenForeverAsync()
    {
      var url = SocketUrl();
      if( url == null )
      {
        Plugin.Log?.LogWarning( "[COTI] No backend url on the command line - live host updates are off" );
        return;
      }

      CotiSocketTrust.InstallProcessWide( url );

      var loggedFailure = false;

      while( true )
      {
        try
        {
          using( var socket = new ClientWebSocket() )
          {
            CotiSocketTrust.ApplyToSocket( socket, url );

            await socket.ConnectAsync( url, CancellationToken.None );
            loggedFailure = false;
            Plugin.Log?.LogInfo( "[COTI] listening for host table updates" );

            await ReceiveUntilClosedAsync( socket );
          }
        }
        catch( Exception ex )
        {
          // Once per outage, not once per retry.
          if( !loggedFailure )
          {
            loggedFailure = true;
            Plugin.Log?.LogWarning( $"[COTI] host update socket unavailable, retrying: {ex.Message}" );
          }
        }

        await Task.Delay( RetryDelay );
      }
    }

    private static async Task ReceiveUntilClosedAsync( ClientWebSocket socket )
    {
      var buffer = new byte[256];

      while( socket.State == WebSocketState.Open )
      {
        var result = await socket.ReceiveAsync( new ArraySegment<byte>( buffer ), CancellationToken.None );

        if( result.MessageType == WebSocketMessageType.Close )
          return;

        // Any frame means the same thing; the payload is never parsed.
        if( Plugin.Config != null && Plugin.Config.VerboseLogging )
          Plugin.Log?.LogInfo( "[COTI] host table changed on the server - re-fetching" );
        CotiHostTableClient.BeginFetch();
      }
    }

    /// <summary>
    /// wss when the backend is https. The session id names the connection in the server's log;
    /// the server does not authenticate on it.
    /// </summary>
    private static Uri SocketUrl()
    {
      var host = CotiRequestHandler.Host;
      if( string.IsNullOrEmpty( host ) )
        return null;

      var scheme = host.StartsWith( "https", StringComparison.OrdinalIgnoreCase ) ? "wss" : "ws";
      var authority = host.Substring( host.IndexOf( "://", StringComparison.Ordinal ) + 3 );

      return new Uri( $"{scheme}://{authority}/coti/ws/{CotiRequestHandler.SessionId}" );
    }
  }
}
#endif
