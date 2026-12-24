namespace Coti.Shared
{
  /// The mod's version, declared once for both halves - bumping one side and not the other ships a
  /// client and server that disagree, which no build or test can catch.
  ///
  /// Each SPT generation has its own line, and the major encodes the generation: 2.x.y is SPT 4.0,
  /// 3.x.y is 4.1, 4.x.y is 5.0.
  public static class CotiVersion
  {
    /// <summary>
    /// SPT 4.0 line. Frozen: 2.0.2 is its last release, and nothing builds this target by default.
    /// </summary>
    public const string Spt40 = "2.1.0";

    /// <summary>
    /// SPT 4.1 line. Bump here and the 4.1 client and server both follow.
    /// </summary>
    public const string Spt41 = "3.7.1";

    /// <summary>
    /// SPT 5.0 line, the first against retail EFT and the first on il2cpp. Bump here and the 5.0
    /// client and server both follow.
    /// </summary>
    public const string Spt50 = "4.0.2";

    /// <summary>
    /// Whichever line this build belongs to. A const, so it is usable in the BepInPlugin attribute.
    /// Consumers use this rather than picking a line by hand, since the compiled branch already
    /// made that choice.
    /// </summary>
#if SPT40
    public const string Current = Spt40;
#elif SPT50
    public const string Current = Spt50;
#else
    public const string Current = Spt41;
#endif
  }
}
