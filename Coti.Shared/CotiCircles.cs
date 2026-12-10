using System;

namespace Coti.Shared
{
  /// <summary>One thermal circle on screen: centre in viewport space (v up), radius and feather in screen heights.</summary>
  public readonly struct CotiCircle
  {
    public CotiCircle( float u, float v, float radius, float feather )
    {
      U = u;
      V = v;
      Radius = radius;
      Feather = feather;
    }

    public float U { get; }
    public float V { get; }
    public float Radius { get; }
    public float Feather { get; }
  }

  public static class CotiCircles
  {
    /// <summary>
    /// Layout offsets are screen heights, so dividing the horizontal one by the aspect keeps the circle in Borkel's hole
    /// on any screen shape.
    /// </summary>
    public static CotiCircle FromLayout( CotiLayoutTube tube, float aspect, CotiCircleBlock? offset = null )
    {
      if( offset == null )
        return new CotiCircle( 0.5f + tube.Dx / aspect, 0.5f + tube.Dy, tube.Radius, CotiLayouts.Feather );

      var dx = Clamp( offset.Dx, -MaxOffset, MaxOffset );
      var dy = Clamp( offset.Dy, -MaxOffset, MaxOffset );
      return new CotiCircle( Clamp( 0.5f + ( tube.Dx + dx ) / aspect, 0f, 1f ), Clamp( 0.5f + tube.Dy + dy, 0f, 1f ),
          tube.Radius * Clamp( offset.Scale, MinScale, MaxScale ), CotiLayouts.Feather );
    }

    /// <summary>The furthest a circle may be moved on either axis, in screen heights. The centre also stays on screen.</summary>
    public const float MaxOffset = 0.5f;

    /// <summary>The radius multiplier's range: half to one and a half times the layout's, which keeps the circle on the screen.</summary>
    public const float MinScale = 0.5f;
    public const float MaxScale = 1.5f;

    /// <summary>
    /// The block as a device file should carry it: clamped to MaxOffset and the scale range, rounded to 4 decimals, or null when it changes
    /// nothing. A value that is not a finite number counts as no move.
    /// </summary>
    public static CotiCircleBlock? TrimOffset( CotiCircleBlock? block )
    {
      if( block == null )
        return null;

      var dx = Round( Clamp( Finite( block.Dx ) ? block.Dx : 0f, -MaxOffset, MaxOffset ), 4 );
      var dy = Round( Clamp( Finite( block.Dy ) ? block.Dy : 0f, -MaxOffset, MaxOffset ), 4 );
      var scale = Round( Clamp( Finite( block.Scale ) ? block.Scale : 1f, MinScale, MaxScale ), 4 );
      return dx == 0f && dy == 0f && scale == 1f ? null : new CotiCircleBlock { Dx = dx, Dy = dy, Scale = scale };
    }

    public static bool Finite( float v ) => !float.IsNaN( v ) && !float.IsInfinity( v );

    private static float Clamp( float v, float lo, float hi ) => v < lo ? lo : v > hi ? hi : v;

    /// <summary>A v1 device's mask block, straight through, as 3.2.0 builds its mask.</summary>
    public static CotiCircle FromMask( CotiMaskBlock mask )
    {
      return new CotiCircle( mask.CenterX, mask.CenterY, mask.Radius, mask.Feather );
    }

    /// <summary>
    /// The tube's 16:9 circle as the device files carry it, centre to 4 decimals and radius to 5: the mask a release
    /// before 3.3.0 reads from a multi-tube file.
    /// </summary>
    public static CotiMaskBlock LegacyMask( CotiLayoutTube tube )
    {
      var circle = FromLayout( tube, 16f / 9f );
      return new CotiMaskBlock
      {
        CenterX = Round( circle.U, 4 ),
        CenterY = Round( circle.V, 4 ),
        Radius = Round( circle.Radius, 5 ),
        Feather = CotiLayouts.Feather,
      };
    }

    // On the double, as CotiMountRounding does: rounding the float decides the halfway case in binary.
    private static float Round( float value, int decimals )
    {
      return (float)Math.Round( (double)value, decimals );
    }
  }
}
