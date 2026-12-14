using System;
using System.Globalization;

namespace Coti.Shared
{
  /// <summary>
  /// A colour as BepInEx 5 writes it to a config file: RRGGBBAA hex, each channel rounded as
  /// ColorUtility.ToHtmlStringRGBA does. BepInEx 6 on SPT 5.0 has no Color converter, so the 5.0
  /// client registers one built on this, and a config file reads the same on both lines.
  /// </summary>
  public static class CotiColourHex
  {
    public static string Format( float r, float g, float b, float a )
    {
      return Byte( r ).ToString( "X2" ) + Byte( g ).ToString( "X2" ) + Byte( b ).ToString( "X2" ) + Byte( a ).ToString( "X2" );
    }

    /// <summary>RRGGBB or RRGGBBAA, with or without a leading #; alpha is 1 when absent.</summary>
    public static bool TryParse( string text, out float r, out float g, out float b, out float a )
    {
      r = g = b = 0f;
      a = 1f;
      var hex = ( text ?? "" ).Trim().TrimStart( '#' );
      if( ( hex.Length != 6 && hex.Length != 8 )
          || !uint.TryParse( hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value ) )
        return false;

      if( hex.Length == 6 )
        value = ( value << 8 ) | 0xFF;
      r = ( ( value >> 24 ) & 0xFF ) / 255f;
      g = ( ( value >> 16 ) & 0xFF ) / 255f;
      b = ( ( value >> 8 ) & 0xFF ) / 255f;
      a = ( value & 0xFF ) / 255f;
      return true;
    }

    // Mathf.RoundToInt is Math.Round, which rounds halves to even.
    private static int Byte( float channel ) => (int)Math.Round( Math.Max( 0f, Math.Min( 1f, channel ) ) * 255f );
  }
}
