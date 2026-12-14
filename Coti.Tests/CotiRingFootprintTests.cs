using Coti.Shared;
using Xunit;

// The footprint modifier the scope rings inherit from their donor ring mounts (2026-12-11 decision record).
public class CotiRingFootprintTests
{
    [Theory]
    [InlineData( 1 )]
    [InlineData( 2 )]
    public void DroppingZeroesAModifierTheDonorHas( int donor )
    {
        Assert.Equal( 0, CotiRingFootprint.Override( true, donor ) );
    }

    [Theory]
    [InlineData( null )]
    [InlineData( 0 )]
    public void DroppingLeavesASideTheDonorHasNoModifierOnAlone( int? donor )
    {
        Assert.Null( CotiRingFootprint.Override( true, donor ) );
    }

    [Theory]
    [InlineData( null )]
    [InlineData( 0 )]
    [InlineData( 1 )]
    [InlineData( 3 )]
    public void WithTheSettingOffNothingIsOverridden( int? donor )
    {
        Assert.Null( CotiRingFootprint.Override( false, donor ) );
    }

    [Fact]
    public void TheTwoRecknagelDonorsLoseTheirExtraRowAndTheLeupoldOneIsUnchanged()
    {
        // 30 mm and 34 mm donors: ExtraSizeUp 1. 35 mm donor: none.
        Assert.Equal( 1, CotiRingFootprint.ExtraHeight( 1, 0 ) );
        Assert.Equal( 0, CotiRingFootprint.ExtraHeight( CotiRingFootprint.Override( true, 1 ) ?? 1, 0 ) );
        Assert.Equal( 0, CotiRingFootprint.ExtraHeight( 0, 0 ) );
        Assert.Null( CotiRingFootprint.Override( true, 0 ) );
    }

    [Fact]
    public void AMissingModifierCountsAsNone()
    {
        Assert.Equal( 0, CotiRingFootprint.ExtraHeight( null, null ) );
        Assert.Equal( 2, CotiRingFootprint.ExtraHeight( 1, 1 ) );
    }
}
