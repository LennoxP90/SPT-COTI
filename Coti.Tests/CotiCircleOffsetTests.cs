using System.Collections.Generic;
using Coti.Shared;
using Xunit;

// A tube's circle offset: the layout's position moved by a block in the device file, zero when the block is missing.
public class CotiCircleOffsetTests
{
    private static readonly CotiLayoutTube Tube = new CotiLayoutTube( "tube_1", -0.3f, 0.1f, 0.2f );

    private static CotiDeviceFile Dual( CotiCircleBlock? circle ) => new CotiDeviceFile
    {
        Schema = 1, Device = "d", Hosts = { new CotiHostRef { Id = "1" } },
        Mask = new CotiMaskBlock { CenterX = 0.5f, CenterY = 0.5f, Radius = 0.27f, Feather = 0.01f },
        Mount = new CotiMountBlock { AnchorBone = "axis" },
        Layout = "dual",
        Tubes = new Dictionary<string, CotiTube>
        {
            [CotiTubes.Tube1] = new CotiTube { Mount = new CotiMountBlock { AnchorBone = "axis" }, Circle = circle },
            [CotiTubes.Tube2] = new CotiTube { Mount = new CotiMountBlock { AnchorBone = "axis" } },
        },
    };

    [Fact]
    public void NoBlockIsTheLayoutsCircle()
    {
        var plain = CotiCircles.FromLayout( Tube, 16f / 9f );
        var none = CotiCircles.FromLayout( Tube, 16f / 9f, null );
        var zero = CotiCircles.FromLayout( Tube, 16f / 9f, new CotiCircleBlock() );

        Assert.Equal( plain.U, none.U );
        Assert.Equal( plain.U, zero.U );
        Assert.Equal( plain.V, zero.V );
    }

    [Fact]
    public void AnOffsetMovesTheCircleInScreenHeights()
    {
        var c = CotiCircles.FromLayout( Tube, 2f, new CotiCircleBlock { Dx = 0.1f, Dy = -0.05f } );

        Assert.Equal( 0.5f + ( -0.3f + 0.1f ) / 2f, c.U, 5 );
        Assert.Equal( 0.5f + 0.1f - 0.05f, c.V, 5 );
        Assert.Equal( 0.2f, c.Radius );
    }

    [Fact]
    public void AScaleMultipliesTheRadiusAndKeepsTheCentre()
    {
        var plain = CotiCircles.FromLayout( Tube, 16f / 9f );
        var big = CotiCircles.FromLayout( Tube, 16f / 9f, new CotiCircleBlock { Scale = 1.25f } );

        Assert.Equal( plain.Radius * 1.25f, big.Radius, 5 );
        Assert.Equal( plain.U, big.U );
        Assert.Equal( plain.V, big.V );
        Assert.Equal( plain.Feather, big.Feather );
    }

    [Theory]
    [InlineData( 0f )]
    [InlineData( -3f )]
    [InlineData( 99f )]
    public void AScaleOutsideTheRangeIsClampedSoTheCircleIsNeverZeroOrHuge( float scale )
    {
        var r = CotiCircles.FromLayout( Tube, 16f / 9f, new CotiCircleBlock { Scale = scale } ).Radius;

        Assert.InRange( r, Tube.Radius * CotiCircles.MinScale - 1e-6f, Tube.Radius * CotiCircles.MaxScale + 1e-6f );
        Assert.True( r > 0f );
    }

    [Fact]
    public void AScaleAloneIsAChangeAndAMissingScaleIsOne()
    {
        Assert.NotNull( CotiCircles.TrimOffset( new CotiCircleBlock { Scale = 1.2f } ) );
        Assert.Equal( 1f, new CotiCircleBlock().Scale );
        Assert.Null( CotiCircles.TrimOffset( new CotiCircleBlock { Scale = 1.00001f } ) );
    }

    [Fact]
    public void ANonFiniteScaleIsDropped()
    {
        var d = Dual( new CotiCircleBlock { Scale = float.NaN } );
        var warnings = new List<string>();
        CotiTubeValidation.Normalise( d, "d.json", warnings );

        Assert.Null( d.Tubes![CotiTubes.Tube1].Circle );
        Assert.Single( warnings );
    }

    [Fact]
    public void TheSameOffsetIsTheSameDistanceOnEveryAspect()
    {
        var wide = CotiCircles.FromLayout( Tube, 21f / 9f, new CotiCircleBlock { Dx = 0.2f } );
        var narrow = CotiCircles.FromLayout( Tube, 16f / 10f, new CotiCircleBlock { Dx = 0.2f } );

        Assert.Equal( 0.2f, ( wide.U - 0.5f ) * 21f / 9f + 0.3f, 4 );
        Assert.Equal( 0.2f, ( narrow.U - 0.5f ) * 16f / 10f + 0.3f, 4 );
    }

    [Fact]
    public void AHugeOffsetIsClampedAndTheCentreStaysOnScreen()
    {
        var c = CotiCircles.FromLayout( Tube, 16f / 9f, new CotiCircleBlock { Dx = 99f, Dy = -99f } );

        Assert.InRange( c.U, 0f, 1f );
        Assert.InRange( c.V, 0f, 1f );
        Assert.Equal( 0.5f + 0.1f - CotiCircles.MaxOffset, c.V, 5 );
    }

    [Fact]
    public void TrimKeepsOnlyAMove()
    {
        Assert.Null( CotiCircles.TrimOffset( null ) );
        Assert.Null( CotiCircles.TrimOffset( new CotiCircleBlock() ) );
        Assert.Null( CotiCircles.TrimOffset( new CotiCircleBlock { Dx = float.NaN, Dy = 0.00001f } ) );

        var t = CotiCircles.TrimOffset( new CotiCircleBlock { Dx = 0.123456f, Dy = 7f } )!;
        Assert.Equal( 0.1235f, t.Dx );
        Assert.Equal( CotiCircles.MaxOffset, t.Dy );
    }

    [Fact]
    public void ALegacyMaskIgnoresTheOffset()
    {
        var before = CotiCircles.LegacyMask( Tube );
        Assert.Equal( before.CenterX, CotiCircles.LegacyMask( Tube ).CenterX );
    }

    [Fact]
    public void AReadableOffsetIsKeptSilently()
    {
        var d = Dual( new CotiCircleBlock { Dx = 0.1f, Dy = -0.1f } );
        var warnings = new List<string>();
        CotiTubeValidation.Normalise( d, "d.json", warnings );

        Assert.Empty( warnings );
        Assert.Equal( 0.1f, d.Tubes![CotiTubes.Tube1].Circle!.Dx );
    }

    [Fact]
    public void ANonFiniteOffsetIsDroppedAndNamed()
    {
        var d = Dual( new CotiCircleBlock { Dx = float.PositiveInfinity } );
        var warnings = new List<string>();
        CotiTubeValidation.Normalise( d, "d.json", warnings );

        Assert.Null( d.Tubes![CotiTubes.Tube1].Circle );
        Assert.Contains( warnings, w => w.Contains( "circle" ) && w.Contains( "dropped" ) );
    }

    [Fact]
    public void AnOutOfRangeOffsetIsClampedAndNamed()
    {
        var d = Dual( new CotiCircleBlock { Dx = 3f, Dy = 0.2f } );
        var warnings = new List<string>();
        CotiTubeValidation.Normalise( d, "d.json", warnings );

        Assert.Equal( CotiCircles.MaxOffset, d.Tubes![CotiTubes.Tube1].Circle!.Dx );
        Assert.Contains( warnings, w => w.Contains( "clamped" ) );
    }

    [Fact]
    public void ACopySharesNoCircleBlock()
    {
        var d = Dual( new CotiCircleBlock { Dx = 0.1f } );
        var copy = d.Copy();

        Assert.NotSame( d.Tubes![CotiTubes.Tube1].Circle, copy.Tubes![CotiTubes.Tube1].Circle );
        Assert.Equal( 0.1f, copy.Tubes[CotiTubes.Tube1].Circle!.Dx );
        Assert.Null( copy.Tubes[CotiTubes.Tube2].Circle );
    }

    [Fact]
    public void TheEditorsSaveWritesItsOffsetsAndKeepsTheFilesWhenItPassesNone()
    {
        CotiLayouts.TryGet( "dual", out var layout );
        var d = Dual( new CotiCircleBlock { Dx = 0.1f } );
        var mounts = new Dictionary<string, CotiMountBlock>
        {
            [CotiTubes.Tube1] = new CotiMountBlock { AnchorBone = "axis" },
            [CotiTubes.Tube2] = new CotiMountBlock { AnchorBone = "axis" },
        };

        var kept = CotiTubeUpgrade.WithLayout( d, layout, mounts );
        var written = CotiTubeUpgrade.WithLayout( d, layout, mounts, null,
            new Dictionary<string, CotiCircleBlock?> { [CotiTubes.Tube1] = null, [CotiTubes.Tube2] = new CotiCircleBlock { Dy = 0.2f } } );

        Assert.Equal( 0.1f, kept.Tubes![CotiTubes.Tube1].Circle!.Dx );
        Assert.Null( written.Tubes![CotiTubes.Tube1].Circle );
        Assert.Equal( 0.2f, written.Tubes[CotiTubes.Tube2].Circle!.Dy );
    }
}
