using Coti.Shared;
using Xunit;

// The 5.0 client's Color config converter: a file written by either BepInEx line must read back the same colour.
public class CotiColourHexTests
{
    [Fact]
    public void FormatsAsBepInEx5Does()
    {
        Assert.Equal( "FF000080", CotiColourHex.Format( 1f, 0f, 0f, 0.5f ) );
        Assert.Equal( "00FF00FF", CotiColourHex.Format( -1f, 2f, 0f, 1f ) );
    }

    [Theory]
    [InlineData( "FF8000FF" )]
    [InlineData( "#FF8000FF" )]
    [InlineData( "ff8000" )]
    public void ParsesWithOrWithoutHashAndAlpha( string text )
    {
        Assert.True( CotiColourHex.TryParse( text, out var r, out var g, out var b, out var a ) );
        Assert.Equal( 1f, r );
        Assert.Equal( 128 / 255f, g );
        Assert.Equal( 0f, b );
        Assert.Equal( 1f, a );
    }

    [Theory]
    [InlineData( "" )]
    [InlineData( null )]
    [InlineData( "FF80" )]
    [InlineData( "GG8000FF" )]
    public void RejectsWhatIsNotHex( string text )
    {
        Assert.False( CotiColourHex.TryParse( text, out _, out _, out _, out _ ) );
    }

    [Fact]
    public void RoundTrips()
    {
        Assert.True( CotiColourHex.TryParse( CotiColourHex.Format( 0.2f, 0.4f, 0.6f, 0.8f ), out var r, out var g, out var b, out var a ) );
        Assert.Equal( "336699CC", CotiColourHex.Format( r, g, b, a ) );
    }
}
