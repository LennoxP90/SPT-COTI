namespace Coti.Shared
{
  /// <summary>
  /// The inventory footprint modifier a scope ring inherits from the ring mount it clones. The grid's ExtraSize
  /// properties (Up, Down, Left, Right) add cells to what the item is fitted to; the TSR-1 and TSR-2 donors carry
  /// ExtraSizeUp 1, and the TSR-3 donor none. The setting `riser.rings.dropExtraSize` removes the modifier from every
  /// ring whose donor has it, at load.
  /// </summary>
  public static class CotiRingFootprint
  {
    /// <summary>
    /// The value to set on a ring's property, or null to leave the donor's alone: 0 when dropping and the donor has a
    /// modifier on that side. Nothing for a side the donor has none on, so a ring's other properties are not touched.
    /// </summary>
    public static int? Override( bool drop, int? donorExtra )
    {
      return drop && donorExtra.GetValueOrDefault() > 0 ? 0 : (int?)null;
    }

    /// <summary>Cells a ring adds to what it is fitted to, in height: its Up and Down modifiers.</summary>
    public static int ExtraHeight( int? up, int? down )
    {
      return up.GetValueOrDefault() + down.GetValueOrDefault();
    }
  }
}
