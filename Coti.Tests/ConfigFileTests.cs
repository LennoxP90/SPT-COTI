using System.IO;
using Coti.Server;
using Xunit;

namespace Coti.Tests
{
  public class ConfigFileTests
  {
    private static string Folder() => Path.Combine( Directory.CreateTempSubdirectory( "coti-config" ).FullName, "config" );

    [Theory]
    [InlineData( "config.json", "\"trader\"" )]
    [InlineData( "riser-sights.json", "f849f458cb4ad62c5d8b96e1" )]
    [InlineData( "scope-rings.json", "\"deny\"" )]
    public void AMissingFileIsMadeWithTheDefaults( string name, string holds )
    {
      var path = Path.Combine( Folder(), name );
      Assert.Contains( holds, ConfigFile.Read( path ) );
      Assert.Contains( holds, File.ReadAllText( path ) );
    }

    [Fact]
    public void AFileThatIsThereIsLeftAlone()
    {
      var path = Path.Combine( Folder(), "config.json" );
      Directory.CreateDirectory( Path.GetDirectoryName( path )! );
      File.WriteAllText( path, "mine" );
      Assert.Equal( "mine", ConfigFile.Read( path ) );
      Assert.Equal( "mine", File.ReadAllText( path ) );
    }

    // Without its list, the sights that failed the fit check go back on the riser.
    [Fact]
    public void AFolderThatCannotBeWrittenStillGivesTheDefaults()
    {
      var blocked = Folder();
      File.WriteAllText( blocked, "a file where the folder should be" );
      Assert.Contains( "f849f458cb4ad62c5d8b96e1", ConfigFile.Read( Path.Combine( blocked, "riser-sights.json" ) ) );
    }
  }
}
