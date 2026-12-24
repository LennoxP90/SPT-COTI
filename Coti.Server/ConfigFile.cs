using System;
using System.IO;

namespace Coti.Server;

/// <summary>
/// The settings files are not in the release: extracting an update over the old version would replace the player's own.
/// The server DLL carries the defaults and writes a file that is missing.
/// </summary>
public static class ConfigFile
{
  public static string Read( string path )
  {
    if( File.Exists( path ) )
      return File.ReadAllText( path );

    using var reader = new StreamReader( typeof( ConfigFile ).Assembly.GetManifestResourceStream( Path.GetFileName( path ) )! );
    var defaults = reader.ReadToEnd();
    try
    {
      Directory.CreateDirectory( Path.GetDirectoryName( path )! );
      File.WriteAllText( path, defaults );
    }
    catch( Exception e ) when( e is IOException or UnauthorizedAccessException )
    {
      // The defaults still apply; the next start tries again.
    }

    return defaults;
  }
}
