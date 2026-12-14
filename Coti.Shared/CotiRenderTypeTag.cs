namespace Coti.Shared
{
  /// <summary>
  /// The RenderType a material is given so the heat-only replacement shader draws it. Replacement reads the tag off
  /// the material's own shader, never a Fallback's, and draws nothing where it has no matching sub-shader. A solid
  /// surface whose shader declares no RenderType (a vertex-paint wall, say) would write no depth in the thermal image,
  /// and heat behind it would show through.
  /// </summary>
  public static class CotiRenderTypeTag
  {
    /// <summary>Unity's Geometry queue, where solid surfaces start.</summary>
    public const int Geometry = 2000;

    /// <summary>Unity's AlphaTest queue, for surfaces cut by their texture's alpha.</summary>
    public const int AlphaTest = 2450;

    /// <summary>
    /// The float property Coti/HeatOnly reads on a material to clip an Opaque surface by its alpha. 5.0 cannot retag a
    /// material (SetOverrideTag is stripped), so the sweep sets this to 1 on what <see cref="IsCutOutOfDrawn"/> names.
    /// </summary>
    public const string ClipProperty = "_CotiClip";

    /// <summary>Unity's last opaque queue. Above it everything is see-through and must not hide heat.</summary>
    public const int GeometryLast = 2500;

    /// <summary>The RenderTypes Coti/HeatOnly has a sub-shader for, beside COTI's own (all named Coti...).</summary>
    private static readonly string[] Drawn =
      { "Opaque", "TransparentCutout", "TreeOpaque", "TreeBark", "TreeLeaf", "TreeTransparentCutout", "Grass" };

    /// <summary>
    /// Whether <see cref="For"/> changes a tag the shader already draws (Opaque in the AlphaTest queue, to cut out). Where a
    /// build cannot set a material's RenderType (5.0 strips SetOverrideTag) such a change has no effect, and must not be handed
    /// to the occluder stand-ins, which draw every renderer of the material again each frame.
    /// </summary>
    public static bool IsCutOutOfDrawn( string ownTag, int renderQueue )
    {
      return ownTag == "Opaque" && renderQueue >= AlphaTest && renderQueue <= GeometryLast;
    }

    /// <summary>
    /// The tag to give a material, or null to leave it alone. A material in the opaque queues with no tag draws as a
    /// solid surface. One whose tag the heat-only shader has no sub-shader for (Transparent on a road decal that is the
    /// ground on a bridge) does too when a world renderer using it stands on a solid collider: collision says it is
    /// solid, where a flashlight's beam mesh, in the same queue with the same tag, has none. A tag already drawn is left alone, except Opaque in the AlphaTest queue, which is cut out. Left alone: a tag already
    /// drawn, COTI's own tags, and anything outside the opaque queues (sky, transparents, effects).
    /// </summary>
    public static string For( string ownTag, int renderQueue, bool onSolidCollider = false )
    {
      // A shader that declares Opaque but queues its material in AlphaTest is cut by its texture's alpha (EFT's SpeedTree
      // leaves and fronds): drawn as a solid card it would hide the heat behind every gap the eye sees through.
      if( IsCutOutOfDrawn( ownTag, renderQueue ) )
        return "TransparentCutout";
      if( !string.IsNullOrEmpty( ownTag ) && ( System.Array.IndexOf( Drawn, ownTag ) >= 0 || ownTag.StartsWith( "Coti" ) || !onSolidCollider ) )
        return null;
      if( renderQueue < Geometry || renderQueue > GeometryLast )
        return null;
      return renderQueue >= AlphaTest ? "TransparentCutout" : "Opaque";
    }

    /// <summary>
    /// Whether a see-through material is glass to the thermal image, which draws it as a solid surface. Glass stops
    /// bullets, so it stands on a solid collider; smoke, sparks and dust are particle systems, and rain, tracers and
    /// muzzle flashes have no collider. Anything a player carries or that lies as loot is left see-through, so a
    /// player's own sight lens and a dropped item never black out the image.
    /// </summary>
    public static bool IsGlass( int renderQueue, bool particles, bool onSolidCollider, bool carriedOrLoot )
    {
      return renderQueue > GeometryLast && !particles && onSolidCollider && !carriedOrLoot;
    }

    /// <summary>
    /// The RenderType for a terrain's own material: Coti/HeatOnly has no sub-shader for it, so the replacement skips it,
    /// and COTI draws that terrain itself from its heightmap (CotiThermalTerrain).
    /// </summary>
    public const string DrawnByCoti = "CotiDrawnByCoti";

    /// <summary>
    /// The RenderType for materials only particle systems draw. Coti/HeatOnly has no sub-shader for it, so they are never
    /// drawn: smoke, sparks and heat haze are not surfaces, whatever their shaders declare. EFT's heat haze declares
    /// Opaque, and drawn as solid it would black out a hot barrel exactly while it shimmers.
    /// </summary>
    public const string ParticleOnly = "CotiParticle";

    /// <summary>
    /// Whether a material is drawn only by particle systems. One a mesh also uses (a rock material on flying debris)
    /// keeps its own tag, so the mesh still hides what is behind it.
    /// </summary>
    public static bool IsParticleOnly( bool usedByParticles, bool usedByMesh )
    {
      return usedByParticles && !usedByMesh;
    }

    /// <summary>
    /// The RenderType of the aimed scope's own glass while PiP-Disabler makes its picture the zoomed screen: Coti/HeatOnly
    /// has no sub-shader for it, so the 1x heat drawn through that lens is not stopped by the scope's glass. Named Coti...,
    /// so <see cref="For"/> and the glass sweeps leave it alone.
    /// </summary>
    public const string SeenThrough = "CotiSeenThrough";

    /// <summary>The RenderType glass is given for each mode, one sub-shader of Coti/HeatOnly each.</summary>
    public static string GlassTag( CotiGlassMode mode )
    {
      return mode == CotiGlassMode.Reflections ? "CotiGlassMirror" : "CotiGlass";
    }

    /// <summary>Whether a RenderType is one COTI gives glass, in either mode.</summary>
    public static bool IsGlassTag( string tag )
    {
      return tag == GlassTag( CotiGlassMode.Plain ) || tag == GlassTag( CotiGlassMode.Reflections );
    }
  }

  /// <summary>How a cold stand-in draws a surface whose RenderType cannot be overridden (EFT 1.3.5).</summary>
  public enum CotiOccluderKind
  {
    None,
    Opaque,
    Cutout,
    Glass,
    GlassMirror,
  }

  public static class CotiOccluder
  {
    /// <summary>
    /// The stand-in for the tag COTI would have given a material: a solid surface, one cut by its texture's alpha, plain
    /// glass, or glass mirroring the bodies in front of it, both seen from both sides. Any other tag (particle-only, terrain drawn by COTI, scope glass) gets none.
    /// </summary>
    public static CotiOccluderKind For( string tag )
    {
      if( tag == "Opaque" )
        return CotiOccluderKind.Opaque;
      if( tag == "TransparentCutout" )
        return CotiOccluderKind.Cutout;
      if( tag == CotiRenderTypeTag.GlassTag( CotiGlassMode.Reflections ) )
        return CotiOccluderKind.GlassMirror;
      return tag == CotiRenderTypeTag.GlassTag( CotiGlassMode.Plain ) ? CotiOccluderKind.Glass : CotiOccluderKind.None;
    }
  }

  /// <summary>
  /// How glass draws in the thermal image. Plain: a cold surface that hides what is behind it. Reflections: the same,
  /// plus the heat in front of it mirrored in it, strongest at grazing angles, as glass does in long-wave infrared.
  /// </summary>
  public enum CotiGlassMode
  {
    Plain,
    Reflections,
  }
}
