using System;
using System.IO;
using System.IO.Compression;
using Coti.Shared;
using Xunit;

namespace Coti.Tests
{
  public class CotiIconSyncTests
  {
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };

    [Fact]
    public void PngIsRecognisedByItsSignatureOnly()
    {
      Assert.True( CotiIconSync.IsPng( Png ) );
      Assert.False( CotiIconSync.IsPng( new byte[] { 0x89, 0x50, 0x4E, 0x47 } ) );
      Assert.False( CotiIconSync.IsPng( new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 } ) );
      Assert.False( CotiIconSync.IsPng( null ) );
    }

    // The two blank pictures found in server icon folders, by their hashes' first digits.
    [Theory]
    [InlineData( "3cd5e3e8", "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAAAiklEQVR4Ae3VwQ0AIAwDMeDZ/QeumOPMBo1icmfmlN8rH/9vF4AGxBNAIF4AnyACCMQTQCBeACuAAALxBBCIF8AKIIBAPAEE4gWwAgggEE8AgXgBrAACCMQTQCBeACuAAALxBBCIF8AKIIBAPAEE4gWwAgggEE8AgXgBrAACCMQTQCBeACuAQJ3AAtjdAJ6QxukgAAAAAElFTkSuQmCC" )]
    [InlineData( "628e7019", "iVBORw0KGgoAAAANSUhEUgAAAH8AAABACAYAAAAzkahrAAAA80lEQVR4Ae3TQREAMAjEwLZP/AtmqmODgyTcnZnTmQaeiR31N1B8+A+KX3zYAIze8osPG4DRW37xYQMwessvPmwARm/5xYcNwOgtv/iwARi95RcfNgCjt/ziwwZg9JZffNgAjN7yiw8bgNFbfvFhAzB6yy8+bABGb/nFhw3A6C2/+LABGL3lFx82AKO3/OLDBmD0ll982ACM3vKLDxuA0Vt+8WEDMHrLLz5sAEZv+cWHDcDoLb/4sAEYveUXHzYAo7f84sMGYPSWX3zYAIze8osPG4DRW37xYQMwessvPmwARm/5xYcNwOgtv/iwARi95cPxFztFAJ63wa4BAAAAAElFTkSuQmCC" )]
    public void TheTwoKnownBlankPicturesAreBlank( string sha, string base64 )
    {
      var png = Convert.FromBase64String( base64 );
      Assert.StartsWith( sha, CotiIconSync.Sha256Hex( png ) );
      Assert.True( CotiIconSync.IsBlank( png ) );
    }

    [Theory]
    [InlineData( 0, true )]
    [InlineData( 1, false )]
    public void OneVisiblePixelIsNotBlank( byte lastAlpha, bool blank )
    {
      var pixels = new byte[2 * ( 1 + 3 * 4 )];
      pixels[1] = 200;                          // a colour under a zero alpha still shows nothing
      pixels[pixels.Length - 1] = lastAlpha;
      Assert.Equal( blank, CotiIconSync.IsBlank( Encode( 3, 2, pixels ) ) );
    }

    [Fact]
    public void ABrokenOrForeignPictureIsNotCalledBlank()
    {
      Assert.False( CotiIconSync.IsBlank( null ) );
      Assert.False( CotiIconSync.IsBlank( Png ) );
      Assert.False( CotiIconSync.IsBlank( Encode( 3, 9, new byte[13] ) ) );
      Assert.False( CotiIconSync.IsBlank( Encode( 1 << 30, 1, new byte[13] ) ) );
      var otherFormat = Encode( 3, 1, new byte[13] );
      otherFormat[25] = 2;
      Assert.False( CotiIconSync.IsBlank( otherFormat ) );
    }

    // Checksums are left zero: the reader does not look at them.
    private static byte[] Encode( int width, int height, byte[] pixels )
    {
      using var idat = new MemoryStream();
      idat.Write( new byte[] { 0x78, 0x9C } );
      using( var deflate = new DeflateStream( idat, CompressionMode.Compress, leaveOpen: true ) )
        deflate.Write( pixels );

      using var png = new MemoryStream();
      png.Write( Png, 0, 8 );
      Chunk( png, "IHDR", new byte[] { (byte)( width >> 24 ), (byte)( width >> 16 ), (byte)( width >> 8 ), (byte)width,
          (byte)( height >> 24 ), (byte)( height >> 16 ), (byte)( height >> 8 ), (byte)height, 8, 6, 0, 0, 0 } );
      Chunk( png, "IDAT", idat.ToArray() );
      return png.ToArray();
    }

    private static void Chunk( Stream png, string type, byte[] data )
    {
      png.Write( new byte[] { 0, 0, (byte)( data.Length >> 8 ), (byte)data.Length } );
      png.Write( System.Text.Encoding.ASCII.GetBytes( type ) );
      png.Write( data );
      png.Write( new byte[4] );
    }

    [Fact]
    public void ShaIsLowerHex()
    {
      Assert.Equal( "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", CotiIconSync.Sha256Hex( Array.Empty<byte>() ) );
    }

    [Fact]
    public void RendersOnlyWhatTheServerLacks()
    {
      Assert.True( CotiIconSync.ShouldRender( null ) );
      Assert.True( CotiIconSync.ShouldRender( "" ) );
      Assert.False( CotiIconSync.ShouldRender( "ab" ) );
    }

    [Fact]
    public void SendsOnlyMissingOrChangedIcons()
    {
      Assert.True( CotiIconSync.ShouldSend( null, "ab" ) );
      Assert.True( CotiIconSync.ShouldSend( "ab", "cd" ) );
      Assert.False( CotiIconSync.ShouldSend( "AB", "ab" ) );
      Assert.False( CotiIconSync.ShouldSend( null, null ) );
    }

    [Fact]
    public void OneClientHoldsTheLeaseUntilDoneOrExpired()
    {
      var lease = new CotiIconLease();
      var now = new DateTime( 2026, 10, 20, 12, 0, 0, DateTimeKind.Utc );

      var first = lease.TryClaim( now );
      Assert.NotNull( first );
      Assert.Null( lease.TryClaim( now.AddSeconds( 30 ) ) );
      Assert.True( lease.Accepts( first, now.AddSeconds( 60 ) ) );
      Assert.False( lease.Accepts( "other", now.AddSeconds( 60 ) ) );

      // An accepted upload extends the lease, so the holder keeps it past the first two minutes.
      Assert.Null( lease.TryClaim( now.AddSeconds( 150 ) ) );

      lease.Release( first );
      var second = lease.TryClaim( now.AddSeconds( 151 ) );
      Assert.NotNull( second );
      Assert.False( lease.Accepts( first, now.AddSeconds( 152 ) ) );

      // A holder that goes silent loses it.
      Assert.NotNull( lease.TryClaim( now.AddSeconds( 151 ) + CotiIconLease.Length ) );
    }
  }
}
