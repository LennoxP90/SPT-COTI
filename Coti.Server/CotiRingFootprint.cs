namespace Coti.Server
{
  /// <summary>
  /// Scope ring footprint override. TSR-1 and TSR-2 clone donors that carry ExtraSizeUp 1,
  /// which adds one row to the height of whatever the rings are fitted to. This class
  /// strips that modifier when the config sets dropExtraSize.
  ///
  /// TSR-3's donor does not carry ExtraSizeUp so it is unaffected either way.
  /// </summary>
  public static class CotiRingFootprint
  {
    /// <summary>
    /// Returns the Effective ExtraSizeUp for a scope ring. When <paramref name="dropExtraSize"/>
    /// is true the result is always 0; otherwise the donor's value passes through unchanged.
    /// </summary>
    public static int? Override( bool dropExtraSize, int? donorValue )
    {
      if( dropExtraSize )
        return 0;

      return donorValue;
    }
  }
}
