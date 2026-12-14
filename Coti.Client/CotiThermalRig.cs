using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// What every thermal camera this mod builds has in common: which prefab to clone, what must come
  /// off it, and the one component it must never be missing.
  ///
  /// Shared rather than copied because a fix landing in one camera and not the other is hard to
  /// detect, since both would still render. Each camera owns its own clone, target and failure latch; only the target
  /// format and the warm-up stagger are kept here.
  /// </summary>
  internal static class CotiThermalRig
  {
    /// <summary>
    /// BSG's optic-camera prefab. Cloned rather than hand-built: ThermalVision carries serialized
    /// material and ramp-texture references, so AddComponent yields null guts.
    /// </summary>
    internal const string PrefabName = "BaseOpticCamera";

    /// <summary>
    /// Components stripped off the clone. Matched by name, so an upstream rename degrades to "not
    /// stripped" rather than "does not compile".
    ///
    /// Kept: ChromaticAberration and VolumetricLightRenderer, which ThermalVision.Awake
    /// dereferences without a null check. The volumetric renderer is kept inert (CloneVolumetricPatches): its own
    /// Awake, OnDestroy and render would reach the game's shared volumetric state.
    /// </summary>
    private static readonly string[] StripComponentNames =
    {
      "OpticComponentUpdater",
      "OpticRetrice",
      "NightVision",

      // SSAA resolves through its own targets, a route for this camera's output to reach the
      // backbuffer instead of ours.
      "SSAA",
      "PostProcessLayer",
      "PostProcessVolume",

      // Scope-lens cosmetics: a bright radial halo and rounded distortion on a heat image.
      "Fisheye",
      "CC_FastVignette",
      "UltimateBloom",
      "BloomOptimized",
      "Tonemapping",
      "Undithering",

      // Overrides cullingMask, fighting the value each camera copies from its own source.
      "OpticCullingMask",

      // Atmospheric scattering for the visible-light sky.
      "TOD_Scattering",
      "MBOIT_Scattering",

      // Lit-scene upkeep with nothing on a thermal target to manage.
      "AreaLightManager",
      "StreamingController",
      "CameraLodBiasController",
    };

    /// <summary>
    /// Draws the camera with Coti/HeatOnly, so only what is warmer than the air reaches the thermal image and everything
    /// else draws black. See that shader for the rule, and CotiThermalWorld for what it is fed. Forward, because the replacement has no deferred pass,
    /// and with ThermalVision off, since its passes post-process a G-buffer this camera no longer fills.
    ///
    /// Run every frame after the camera copies its settings from the one it follows, which writes the rendering
    /// path and clear flags back. With a bundle that lacks the shader, ThermalVision renders the image itself.
    /// </summary>
    internal static void ApplyRenderMode( Camera camera, ThermalVision thermal, ref bool replacing )
    {
      var heatOnly = CotiShaderBundle.HeatOnly;
      if( heatOnly == null )
      {
        thermal.enabled = true;
        thermal.On = true;
        return;
      }

      thermal.enabled = false;

      if( !replacing )
      {
        camera.SetReplacementShader( heatOnly, "RenderType" );

        // ThermalVision's buffers: in a forward camera with no G-buffer they can draw over the finished frame. The
        // volumetric renderer is already off from Clone.
        EftCompat.RemoveAllCommandBuffers( camera );

        // Kept on the clone for ThermalVision.Awake (see StripComponentNames), but it resamples the finished image,
        // alpha included, and alpha is each surface's distance: at a scope's zoom it shortens distances and the
        // perspective outline draws bodies too thick.
        if( camera.GetComponent( "ChromaticAberration" ) is Behaviour aberration )
          aberration.enabled = false;

        replacing = true;
      }

      // After the camera's own buffers are cleared on its first frame, so the terrain buffer it adds survives.
      CotiThermalWorld.Update( camera );

      if( camera.renderingPath != RenderingPath.Forward )
        camera.renderingPath = RenderingPath.Forward;
      if( camera.clearFlags != CameraClearFlags.SolidColor )
        camera.clearFlags = CameraClearFlags.SolidColor;
      if( camera.backgroundColor != Color.black )
        camera.backgroundColor = Color.black;

      // Straight into the half-float target: with HDR off an image effect's intermediate would be 8-bit and clamp the distance alpha.
      if( !camera.allowHDR )
        camera.allowHDR = true;
    }

    private static RenderTextureFormat? _targetFormat;

    /// <summary>
    /// The thermal targets' format: half float whatever the eye's HDR setting, since alpha carries each surface's distance
    /// in metres and an 8-bit target clamps it to 1. Every DX11 card has it; the fallbacks only keep a missing format loud.
    /// </summary>
    internal static RenderTextureFormat TargetFormat
    {
      get
      {
        if( _targetFormat == null )
        {
          _targetFormat = SystemInfo.SupportsRenderTextureFormat( RenderTextureFormat.ARGBHalf ) ? RenderTextureFormat.ARGBHalf
              : SystemInfo.SupportsRenderTextureFormat( RenderTextureFormat.ARGBFloat ) ? RenderTextureFormat.ARGBFloat
              : RenderTextureFormat.ARGB32;
          if( _targetFormat != RenderTextureFormat.ARGBHalf )
            Plugin.Log.LogWarning( $"[COTI] ARGBHalf render textures unsupported, thermal targets use {_targetFormat}" );
        }
        return _targetFormat.Value;
      }
    }

    private static int _warmFrame = -1;
    private static bool _bundleWarm;

    /// <summary>
    /// Whether an idle camera may build its clone now, ahead of use: a COTI is fitted in a loaded raid, and no other warm-up
    /// work ran this frame. The shader bundle loads on a frame of its own, the raid's world setup on another and each clone
    /// on another, so the first flip-down pays for none of them and no single frame pays for more than one. Builds only;
    /// nothing renders until the COTI is on.
    /// </summary>
    internal static bool ClaimWarmUp()
    {
      var frame = Time.frameCount;
      if( _warmFrame == frame || !CotiState.CotiAttached || CotiFrame.Main == null
          || !Comfort.Common.Singleton<EFT.GameWorld>.Instantiated )
        return false;

      _warmFrame = frame;
      if( !_bundleWarm )
      {
        _bundleWarm = true;
        _ = CotiShaderBundle.HeatOnly; // AssetBundle.LoadFromFile and LoadAllAssets, once a session
        return false;
      }
      return !CotiThermalWorld.WarmUp();
    }

    internal static GameObject LoadPrefab()
    {
      return Resources.Load<GameObject>( PrefabName );
    }

    /// <summary>
    /// Clones the prefab into an inactive, stripped, untagged object. Activation is the caller's
    /// job and must wait until a render target is proven bound.
    ///
    /// Deactivated first, before anything else, as BSG does in OpticCameraManager.Init: a live
    /// camera with no targetTexture renders to the backbuffer, which is the player's whole screen.
    /// </summary>
    internal static GameObject Clone( GameObject prefab, string name )
    {
      GameObject go;
      Patches.CloneVolumetric.Building = true;
      try
      {
        go = Object.Instantiate( prefab );
      }
      finally
      {
        Patches.CloneVolumetric.Building = false;
      }
      go.SetActive( false );
      DisableVolumetric( go );
      go.name = name;

      // The clone inherits BSG's "OpticCamera" tag, and PiP-Disabler disables cameras by it.
      go.tag = "Untagged";

      Strip( go );
      return go;
    }

    /// <summary>
    /// The clone's volumetric renderer never draws: its OnPreRender would rebuild the optic buffers it shares with the
    /// game's scope camera. ThermalVision only flips its IsOn. See CloneVolumetricPatches.
    /// </summary>
    private static void DisableVolumetric( GameObject go )
    {
      var volumetric = go.GetComponent<VolumetricLightRenderer>();
      if( volumetric != null )
        volumetric.enabled = false;
    }

    private static void Strip( GameObject go )
    {
      var components = go.GetComponents<Component>();
      for( var i = 0; i < components.Length; i++ )
      {
        var component = components[i];
        if( component == null )
          continue;

        var name = component.GetType().Name;
        for( var j = 0; j < StripComponentNames.Length; j++ )
        {
          if( name != StripComponentNames[j] )
            continue;

          // DestroyImmediate: Destroy is deferred to end of frame, so a "stripped" component would
          // still be alive while the camera is configured.
          Object.DestroyImmediate( component );
          break;
        }
      }
    }

    /// <summary>
    /// Prevents an unguarded NRE inside BSG's own OnPreCull on every rendered frame. The field is
    /// named differently on each build, so it comes from <see cref="EftCompat"/> by type.
    /// </summary>
    internal static void EnsureVolumetricLightRenderer( GameObject go, ThermalVision thermal )
    {
      var member = EftCompat.VolumetricLightRendererAccess();

      if( member.Get( thermal ) != null )
        return;

      var renderer = go.GetComponent<VolumetricLightRenderer>();
      if( renderer == null )
      {
        Patches.CloneVolumetric.Building = true;
        try
        {
          renderer = go.AddComponent<VolumetricLightRenderer>();
        }
        finally
        {
          Patches.CloneVolumetric.Building = false;
        }
        renderer.enabled = false;
      }

      member.Set( thermal, renderer );

      Plugin.Log.LogWarning(
          $"[COTI] {go.name} had no VolumetricLightRenderer - added one, since " +
          "ThermalVision.OnPreCull dereferences it without a null check" );
    }

    internal static string DescribeComponents( GameObject go )
    {
      var components = go.GetComponents<Component>();
      var names = new string[components.Length];
      for( var i = 0; i < components.Length; i++ )
      {
        names[i] = components[i] == null ? "<null>" : components[i].GetType().Name;
      }
      return string.Join( ", ", names );
    }

    /// <summary>
    /// Turns off BSG's failing-scope dropout on a ThermalVision. Only matters with a bundle that lacks
    /// Coti/HeatOnly, the one case where ThermalVision draws the image (see ApplyRenderMode).
    /// </summary>
    internal static void ApplyImageTuning( ThermalVision thermal )
    {
      // Dropout is BSG's artefact for a failing scope, not a characteristic of this device.
      thermal.IsGlitch = false;
    }

    /// <summary>
    /// The sensor's refresh, via ThermalVision's own frame hold - it captures at this rate and
    /// re-blits the held copy in between.
    ///
    /// Not a render cap: skipping renders means disabling the camera, and ThermalVision gates its
    /// Update on camera.enabled, so a disabled camera driven by hand produces an ordinary lit image.
    /// </summary>
    internal static void SetRefreshRate( ThermalVision thermal, int hz )
    {
      var stuck = thermal.StuckFpsUtilities;
      if( stuck == null )
        return;

      thermal.IsFpsStuck = hz > 0;
      stuck.MinFramerate = hz;
      stuck.MaxFramerate = hz;
    }
  }
}
