using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Coti.Shared
{
  /// <summary>
  /// The rules both halves of the icon sync share: the client uploads the game's own cached PNG of an item the ECOTI
  /// pages list, only when the server has none or a different one. See
  /// the design notes.
  /// </summary>
  public static class CotiIconSync
  {
    /// <summary>Above the largest icon in a 5,521 file cache (252 KB, a long gun); a ring scope is far smaller.</summary>
    public const int MaxPngBytes = 512 * 1024;

    public static bool IsPng( byte[]? bytes ) =>
        bytes is { Length: >= 8 } && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
        bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    /// <summary>
    /// True when every pixel is fully transparent: the picture the game saves when it renders an item before its model
    /// draws. Reads the one format the game writes (8-bit RGBA, not interlaced); anything else, or a broken file, is
    /// not called blank.
    /// </summary>
    public static bool IsBlank( byte[]? png )
    {
      if( !IsPng( png ) || png!.Length < 33 || png[24] != 8 || png[25] != 6 || png[28] != 0 )
        return false;

      var width = Int( png, 16 );
      var height = Int( png, 20 );
      if( width < 1 || width > 4096 || height < 1 || height > 4096 )
        return false;

      try
      {
        using( var data = new MemoryStream() )
        {
          for( var at = 8; at + 12 <= png.Length; )
          {
            var length = Int( png, at );
            if( length < 0 || length > png.Length - at - 12 )
              return false;
            if( png[at + 4] == 'I' && png[at + 5] == 'D' && png[at + 6] == 'A' && png[at + 7] == 'T' )
              data.Write( png, at + 8, length );
            at += length + 12;
          }

          // Past the two zlib header bytes.
          data.Position = 2;
          using( var pixels = new DeflateStream( data, CompressionMode.Decompress ) )
            return AllTransparent( pixels, width * 4, height );
        }
      }
      catch( InvalidDataException )
      {
        return false;
      }
    }

    // While every alpha so far is zero, the filters add nothing to it (each one adds a mix of earlier alphas), so a row
    // stays transparent exactly when its stored alpha bytes are zero too.
    private static bool AllTransparent( Stream pixels, int rowBytes, int height )
    {
      var row = new byte[rowBytes + 1];
      for( var y = 0; y < height; y++ )
      {
        for( int got = 0, read; got < row.Length; got += read )
          if( ( read = pixels.Read( row, got, row.Length - got ) ) == 0 )
            return false;

        for( var x = 4; x < row.Length; x += 4 )
          if( row[x] != 0 )
            return false;
      }
      return true;
    }

    private static int Int( byte[] bytes, int at ) =>
        bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3];

    public static string Sha256Hex( byte[] bytes )
    {
      using( var sha = SHA256.Create() )
      {
        var hash = sha.ComputeHash( bytes );
        var text = new StringBuilder( hash.Length * 2 );
        foreach( var b in hash )
          text.Append( b.ToString( "x2" ) );
        return text.ToString();
      }
    }

    /// <summary>
    /// Render the icon when the server has none: rendering costs the client a frame or two per item, so an icon the
    /// server already holds is never rendered just to compare it.
    /// </summary>
    public static bool ShouldRender( string? serverSha ) => string.IsNullOrEmpty( serverSha );

    /// <summary>Send a local icon that the server lacks or holds with different bytes.</summary>
    public static bool ShouldSend( string? serverSha, string? localSha ) =>
        !string.IsNullOrEmpty( localSha ) && !string.Equals( serverSha, localSha, StringComparison.OrdinalIgnoreCase );
  }

  /// <summary>
  /// One upload at a time: the first client to claim gets a token, every other gets none until the holder is done or
  /// its lease runs out, so a client that crashes mid-upload blocks nobody for long. Not thread safe; the server locks.
  /// </summary>
  public sealed class CotiIconLease
  {
    public static readonly TimeSpan Length = TimeSpan.FromMinutes( 2 );

    private string? token;
    private DateTime expiresUtc;

    /// <summary>A new token, or null while another client holds an unexpired lease.</summary>
    public string? TryClaim( DateTime nowUtc )
    {
      if( token != null && nowUtc < expiresUtc )
        return null;

      token = Guid.NewGuid().ToString( "N" );
      expiresUtc = nowUtc + Length;
      return token;
    }

    /// <summary>True for the current, unexpired token; each accepted upload extends the lease.</summary>
    public bool Accepts( string? candidate, DateTime nowUtc )
    {
      if( token == null || candidate != token || nowUtc >= expiresUtc )
        return false;

      expiresUtc = nowUtc + Length;
      return true;
    }

    public void Release( string? candidate )
    {
      if( candidate != null && candidate == token )
        token = null;
    }
  }
}
