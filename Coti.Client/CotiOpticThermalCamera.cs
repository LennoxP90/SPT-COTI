using Coti.Shared;
using System;
using System.IO;
using Coti.Client.Dev;
using UnityEngine;
using UnityEngine.Rendering;

namespace Coti.Client
{
  /// <summary>
  /// A second thermal camera, matched to a magnified optic instead of to the player's eye.
  ///
  /// A magnified scope disagrees with the 1x thermal by 1.3x to 7.9x, so heat inside the lens lands
  /// nowhere near what the lens shows. This renders the scene again from the optic's own position
  /// and field of view; <see cref="CotiOpticOverlayCompositor"/> puts the result into the optic's
  /// own target, so the scope's position, size and angle stay the game's problem.
  ///
  /// Opt in - the COTI is an offset sensor, so a 1x thermal is the default. Build details
  /// come from <see cref="CotiThermalRig"/> so a fix cannot land in one camera and miss the other.
  /// </summary>
  internal static class CotiOpticThermalCamera
  {
    private static GameObject _go;

    /// <summary>
    /// One instance, reused for both the subscribe and the unsubscribe. A method group converts to
    /// a NEW delegate at each call site under net472, so passing the method group directly would
    /// hand the unsubscribe a different instance from the one the subscribe used, and remove
    /// nothing. The il2cpp side pairs its native delegate against this instance too.
    /// </summary>
    private static readonly Action<Camera> PreCullCallback = MatchOpticBeforeCulling;
    private static Camera _cam;
    private static readonly CotiSensorPacer Pacer = new CotiSensorPacer();

    /// <summary>Whether the replacement shader is set on this clone. Cleared with the camera in Teardown.</summary>
    private static bool _replacing;
    private static ThermalVision _tv;
    private static RenderTexture _rt;

    private static int _rtWidth;
    private static int _rtHeight;

    // What Configure last wrote onto _cam and _tv. Cleared with the camera in Teardown - a fresh
    // clone carries the prefab's values, and a cache that outlived it would leave them unwritten.
    private static bool _mirrored;
    private static RenderingPath _mirroredPath;
    private static int _mirroredCullingMask;
    private static CameraClearFlags _mirroredClearFlags;
    private static Color _mirroredBackground;
    private static bool _mirroredHdr;
    private static bool _mirroredOcclusion;
    private static float _mirroredNearClip = float.NaN;
    private static float _mirroredFarClip = float.NaN;
    private static float _mirroredDepth = float.NaN;
    private static float _mirroredFov = float.NaN;
    private static readonly CotiCullMirror Cull = new CotiCullMirror();
    private static float _mirroredAspect = float.NaN;

    private static bool _tuned;
    private static int _tunedHz;

    /// <summary>
    /// BSG's own mask for a scope camera, before Configure narrows it.
    /// </summary>
    private static int _prefabCullingMask;

    /// <summary>
    /// Latches on failure so the camera stays down and logs once, rather than throwing every frame.
    /// Cleared by Teardown, so switching the setting off and on retries.
    /// </summary>
    private static bool _broken;

    private static bool _loggedCreated;

#if COTI_DEV
    private static CotiFrameDump.Countdown _dumps;
#endif

    internal static RenderTexture Output => _rt;

    /// <summary>The vertical field of view this camera renders with, for projecting the outline.</summary>
    internal static float FieldOfView => _cam != null ? _cam.fieldOfView : 0f;

    internal static bool HasOutput => !_broken && _cam != null && _rt != null;

    internal static bool Broken => _broken;

    /// <summary>
    /// The optic this camera is matched to, or an absent view. Published rather than re-read, so the
    /// compositor attaches to the same camera this was configured against.
    /// </summary>
    internal static CotiOpticView Optic { get; private set; }

    /// <summary>
    /// Whether a magnified image is on the optic's target this frame. A false positive
    /// costs the player a hole in the 1x overlay with nothing behind it.
    ///
    /// CotiState.Active is re-tested rather than trusted from <see cref="Optic"/>, because
    /// Plugin.Update composites in a finally block and Optic may describe the frame before.
    /// </summary>
    internal static bool Magnifying =>
        DeviceOn && Optic.Present && HasOutput && _go != null && _go.activeSelf;

    /// <summary>
    /// The device that owns the magnified view (CotiOpticCamera.MagnifiedOwner) is drawing heat. Only the owner counts,
    /// so with both on there is one magnified camera, and while a riser's message shows the goggle COTI does not take
    /// the lens.
    /// </summary>
    internal static bool DeviceOn
    {
      get
      {
        switch( CotiOpticCamera.MagnifiedOwner )
        {
          case CotiMagnifiedOwner.Riser: return ThermalRiserState.Active;
          case CotiMagnifiedOwner.Goggle: return CotiState.Active;
          default: return false;
        }
      }
    }

    /// <summary>
    /// Whether a ThermalVision belongs to this camera. Patches run for every instance in the game,
    /// so they have to ask.
    /// </summary>
    internal static bool Owns( ThermalVision candidate )
    {
      return candidate != null && ReferenceEquals( candidate, _tv );
    }

    internal static void Tick()
    {
      var cfg = Plugin.Config?.ThermalCamera;

      // Rides on the 1x camera's switch too, and shares its config: with the core off there is
      // nothing to magnify, and a second set of values would drift.
      if( cfg == null || !cfg.Enabled || !CotiOpticCamera.MagnifyEnabled )
      {
        Teardown();
        return;
      }

      // Idle before returning: MarkBroken is reachable after the object is already active, and a
      // bare return would leave it drawing a scene pass that HasOutput refuses to let anyone read.
      if( _broken )
      {
        Idle();
        return;
      }

      try
      {
        Optic = default( CotiOpticView );

        if( !CotiCameraDuty.Magnified( DeviceOn, CotiOpticCamera.ThermalSightAimed, CotiOpticCamera.MagnifiedSightAimed ) )
        {
          Idle();
          if( _go == null && CotiThermalRig.ClaimWarmUp() )
            EnsureCamera();
          return;
        }

        var main = CotiFrame.Main;
        if( main == null )
          return; // not in raid yet - retry next frame

        var optic = CotiOpticCamera.Read();
        if( !optic.Present )
        {
          Idle();
          return;
        }

        if( !EnsureCamera() )
          return;

        if( Pacer.Due( Time.realtimeSinceStartupAsDouble, cfg.Hz ) )
        {
          Configure( main, optic, cfg );
          if( !ActivateIfReady() )
            return;
          _cam.enabled = true;
        }
        else
        {
          // The held picture is still composited into the lens, which the game redraws every frame.
          _cam.enabled = false;
          if( !_go.activeSelf )
            return;
          KeepWorldPace();
        }

        // Only once the camera has rendered into a bound target, or the compositor would blit a texture nothing has written.
        Optic = optic;

#if COTI_DEV
        DumpIfRequested( cfg, optic );
#endif
      }
      catch( Exception ex )
      {
        MarkBroken( "per-frame update", ex );
      }
    }

    /// <summary>
    /// The world's sweeps and lamp bakes run every frame, so they land off the frames that carry the scene pass. Never before
    /// the clone's first ApplyRenderMode, which strips its command buffers and would take the terrain's with it.
    /// </summary>
    private static void KeepWorldPace()
    {
      if( _replacing )
        CotiThermalWorld.Update( _cam );
    }

    private static bool EnsureCamera()
    {
      if( _go != null && _cam != null && _tv != null )
        return true;

      // As CotiThermalCamera: a clone destroyed with its raid's scene leaves static state describing it. Start each
      // clone from nothing.
      Teardown();

      var prefab = CotiThermalRig.LoadPrefab();
      if( prefab == null )
      {
        MarkBroken( $"Resources.Load<GameObject>(\"{CotiThermalRig.PrefabName}\") returned null", null );
        return false;
      }

      // Comes back inactive and stripped. Everything below configures a dead object; it is only
      // activated once a render target is proven bound. See ActivateIfReady.
      _go = CotiThermalRig.Clone( prefab, "CotiOpticThermalCamera" );

      _cam = _go.GetComponent<Camera>();
      _tv = _go.GetComponent<ThermalVision>();

      if( _cam == null || _tv == null )
      {
        // Teardown before MarkBroken: Teardown clears the latch, so marking first leaves it false
        // and retries this whole load-strip-destroy cycle every frame.
        Teardown();
        MarkBroken(
            $"\"{CotiThermalRig.PrefabName}\" clone has camera={_cam != null} thermalVision={_tv != null}",
            null );
        return false;
      }

      _prefabCullingMask = _cam.cullingMask;

      CotiThermalRig.EnsureVolumetricLightRenderer( _go, _tv );

      // ThermalVision gates its own Update on _camera.enabled, so this must stay true: a disabled
      // camera still renders when driven by hand, but silently produces an ordinary lit image.
      _cam.enabled = true;
      _tv.On = true;

      CotiUnityInterop.RemovePreCull( PreCullCallback );
      CotiUnityInterop.AddPreCull( PreCullCallback );

      if( !_loggedCreated && Plugin.Config != null && Plugin.Config.VerboseLogging )
      {
        _loggedCreated = true;
        Plugin.Log.LogInfo(
            $"[COTI] Magnified thermal camera created from \"{CotiThermalRig.PrefabName}\" prefab " +
            $"(inactive) in scene '{_go.scene.name}'; components remaining: {CotiThermalRig.DescribeComponents( _go )}" );
      }

      return true;
    }

    /// <summary>
    /// Matches the optic camera, read fresh each frame. Not parented to it: that object is
    /// destroyed between raids and would take its children with it.
    /// </summary>
    private static void Configure( Camera main, CotiOpticView optic, CotiCameraConfig cfg )
    {
      var source = optic.Camera;

      // Posed by MatchOpticBeforeCulling, just before each render.
      _go.transform.localScale = Vector3.one;

      MirrorSettings( main, source );

      EnsureRenderTexture( source, cfg );

      // aspect AFTER targetTexture: assigning a target recomputes aspect and would squash this.
      if( _mirroredFov != source.fieldOfView )
      {
        _cam.fieldOfView = source.fieldOfView;
        _mirroredFov = source.fieldOfView;
      }

      if( _mirroredAspect != source.aspect )
      {
        _cam.aspect = source.aspect;
        _mirroredAspect = source.aspect;
      }

      CotiThermalRig.ApplyRenderMode( _cam, _tv, ref _replacing );

      ApplyTuning( cfg );
    }

    /// <summary>
    /// Copies the settings this camera takes from the eye and from the optic, writing only what
    /// changed. Each is a native write, and the values rarely move.
    /// </summary>
    private static void MirrorSettings( Camera main, Camera source )
    {
      var first = !_mirrored;
      _mirrored = true;

      // Taken from the main camera, not the optic. Forward breaks the thermal image outright: ThermalVision reads
      // G-buffer data that only exists in deferred, so a warm object renders cold.
      if( first || _mirroredPath != main.renderingPath )
      {
        _cam.renderingPath = main.renderingPath;
        _mirroredPath = main.renderingPath;
      }

      // Intersected with BSG's scope mask. A zero prefab mask would render nothing, so it defers.
      if( first || _mirroredCullingMask != main.cullingMask )
      {
        _cam.cullingMask = _prefabCullingMask == 0
            ? main.cullingMask
            : main.cullingMask & _prefabCullingMask;
        _mirroredCullingMask = main.cullingMask;
      }

      if( first || _mirroredClearFlags != main.clearFlags )
      {
        _cam.clearFlags = main.clearFlags;
        _mirroredClearFlags = main.clearFlags;
      }

      if( first || _mirroredBackground != main.backgroundColor )
      {
        _cam.backgroundColor = main.backgroundColor;
        _mirroredBackground = main.backgroundColor;
      }

      if( first || _mirroredHdr != main.allowHDR )
      {
        _cam.allowHDR = main.allowHDR;
        _mirroredHdr = main.allowHDR;
      }

      if( first || _mirroredOcclusion != main.useOcclusionCulling )
      {
        _cam.useOcclusionCulling = main.useOcclusionCulling;
        _mirroredOcclusion = main.useOcclusionCulling;
      }

      // Clip planes come from the optic: a near plane taken from the eye would clip the barrel out of a
      // frame the scope renders.
      if( first || _mirroredNearClip != source.nearClipPlane )
      {
        _cam.nearClipPlane = source.nearClipPlane;
        _mirroredNearClip = source.nearClipPlane;
      }

      if( first || _mirroredFarClip != source.farClipPlane )
      {
        _cam.farClipPlane = source.farClipPlane;
        _mirroredFarClip = source.farClipPlane;
      }

      // The scope camera's own cull distances, capped at the thermal's range times the zoom: a target that far
      // through the scope looks as near as the range does at 1x.
      var range = Plugin.Config?.ThermalCamera?.RangeMetres ?? 0f;
      Cull.Apply( _cam, source, range > 0f ? range * CotiOpticFusion.Magnification( main.fieldOfView, source.fieldOfView ) : 0f );

      // Before the optic camera, whose AfterEverything composites this - otherwise the composite
      // takes the previous frame's heat, which reads as lag when the player turns.
      if( first || _mirroredDepth != source.depth )
      {
        _cam.depth = source.depth - 1f;
        _mirroredDepth = source.depth;
      }
    }

    /// <summary>
    /// Refresh rate comes from config alone, so it is re-applied only when it
    /// moves.
    /// </summary>
    private static void ApplyTuning( CotiCameraConfig cfg )
    {
      if( _tuned
          && _tunedHz == cfg.Hz )
      {
        return;
      }

      CotiThermalRig.SetRefreshRate( _tv, cfg.Hz );
      CotiThermalRig.ApplyImageTuning( _tv );

      _tuned = true;
      _tunedHz = cfg.Hz;
    }

    /// <summary>
    /// Allocates the render target, reallocating only on a real size change.
    ///
    /// Aspect comes from the optic's own target, not from config: the composite is a full-target
    /// blit, so the two must describe the same frustum or the heat lands stretched.
    /// </summary>
    private static void EnsureRenderTexture( Camera source, CotiCameraConfig cfg )
    {
      var sourceTarget = source.targetTexture;

      // Capped by the optic's own 1024-square target. Rendering more texels than the destination
      // holds is waste, and raising the 1x sensor would otherwise drag this camera up with it.
      var width = Mathf.Clamp( cfg.Width, 16, 4096 );
      if( sourceTarget != null && sourceTarget.width > 0 )
        width = Mathf.Min( width, sourceTarget.width );

      var aspect = sourceTarget != null && sourceTarget.height > 0
          ? (float)sourceTarget.width / sourceTarget.height
          : 1f;

      var height = Mathf.Clamp( Mathf.RoundToInt( width / Mathf.Max( 0.01f, aspect ) ), 16, 4096 );

      if( _rt != null && _rtWidth == width && _rtHeight == height )
      {
        if( _cam.targetTexture != _rt )
          _cam.targetTexture = _rt;
        return;
      }

      ReleaseRenderTexture();

      var format = CotiThermalRig.TargetFormat;

      _rt = new RenderTexture( width, height, 24, format, RenderTextureReadWrite.Default )
      {
        name = "CotiOpticThermalRT",
        autoGenerateMips = false,
        useMipMap = false,
        filterMode = FilterMode.Bilinear,
      };
      _rt.Create();

      _rtWidth = width;
      _rtHeight = height;
      _cam.targetTexture = _rt;

      if( Plugin.Config != null && Plugin.Config.VerboseLogging )
        Plugin.Log.LogInfo( $"[COTI] Magnified thermal target {width}x{height} ({format})" );
    }

    /// <summary>
    /// Parks the camera without destroying it - rebuilding it per weapon lower costs more than
    /// leaving it asleep, and leaving it awake draws a scene pass nothing reads.
    /// </summary>
    private static void Idle()
    {
      Pacer.Reset();
      if( _go != null && _go.activeSelf )
        _go.SetActive( false );
    }

    /// <summary>
    /// Activates only once the render target is proven bound. An unbound target renders to the
    /// backbuffer, which is the player's whole screen replaced by a thermal view.
    /// </summary>
    private static bool ActivateIfReady()
    {
      if( _rt == null || _cam.targetTexture != _rt )
      {
        MarkBroken(
            $"render target not bound (rt={( _rt == null ? "null" : _rt.name )}, " +
            $"camera.targetTexture={( _cam.targetTexture == null ? "null" : _cam.targetTexture.name )}) - " +
            "refusing to activate, since a camera with no target renders to the screen",
            null );
        return false;
      }

      if( !_go.activeSelf )
      {
        // No Render() of our own: activation only happens on a frame the pacer made due, so the camera renders this frame
        // in Unity's own loop, before the composite.
        _go.SetActive( true );

        if( Plugin.Config != null && Plugin.Config.VerboseLogging )
        {
          Plugin.Log.LogInfo(
              $"[COTI] Magnified thermal camera activated into {_rt.name} {_rt.width}x{_rt.height}, " +
              $"fov={_cam.fieldOfView:F2} requestedPath={_cam.renderingPath} " +
              $"actualPath={_cam.actualRenderingPath}, thermalOn={_tv.On}, tvEnabled={_tv.enabled}" );
        }
      }

      return true;
    }

#if COTI_DEV
    /// <summary>
    /// Dumps both halves, because they fail differently. <c>magnified</c> is this camera's output -
    /// neutral channel means say it is thermal, a colour cast says it rendered lit.
    /// <c>optic-target</c> is BSG's own SSAAOpticCurrent after the composite, so heat there means
    /// the buffer reached the lens texture.
    ///
    /// The optic target is read during Update, so it shows the previous frame's composite and the
    /// first dump of a batch can legitimately be empty.
    /// </summary>
    private static void DumpIfRequested( CotiCameraConfig cfg, CotiOpticView optic )
    {
      int index;
      if( !_dumps.Take( cfg.DumpFrames, out index ) )
        return;

      var mine = CotiFrameDump.Dump( _rt, "magnified", index );
      if( mine == null )
      {
        _dumps.Stop();
        return;
      }

      var target = optic.Camera == null ? null : optic.Camera.targetTexture;
      var composited = CotiFrameDump.Dump( target, "optic-target", index );

      var beforeAlpha = _cam.GetCommandBuffers( CameraEvent.BeforeForwardAlpha ).Length;
      var afterAlpha = _cam.GetCommandBuffers( CameraEvent.AfterForwardAlpha ).Length;

      Plugin.Log.LogInfo(
          $"[COTI] magnified dump -> {mine} " +
          $"fov={_cam.fieldOfView:F2} opticFov={optic.FieldOfView:F2} " +
          $"magnification={CotiOpticFusion.Magnification( CotiFrame.Main == null ? 0f : CotiFrame.Main.fieldOfView, optic.FieldOfView ):F2}x " +
          $"renderingPath={_cam.actualRenderingPath} " +
          $"camEnabled={_cam.enabled} tvEnabled={_tv.enabled} tvOn={_tv.On} " +
          $"cbBeforeAlpha={beforeAlpha} cbAfterAlpha={afterAlpha}" );

      Plugin.Log.LogInfo(
          composited == null
              ? "[COTI] optic target dump unavailable - the optic camera has no target texture"
              : $"[COTI] optic target (one frame stale) -> {composited}" );

      DumpMagnifiedOverlay( CotiFrameDump.Directory, index );
    }

    /// <summary>
    /// The magnified overlay on its own, matching the 1x overlay dump. Without it the only
    /// magnified picture is the optic target, which carries the scope image too - so a blowout
    /// there cannot be attributed to either.
    /// </summary>
    private static void DumpMagnifiedOverlay( string directory, int index )
    {
      RenderTexture rendered = null;
      Texture2D readback = null;
      var previous = RenderTexture.active;

      try
      {
        rendered = CotiOpticOverlayCompositor.RenderOverlayForDiagnostics( _rt.width, _rt.height );
        if( rendered == null )
        {
          Plugin.Log.LogWarning(
              "[COTI] magnified overlay dump skipped - no material or no magnified output" );
          return;
        }

        readback = new Texture2D( rendered.width, rendered.height, TextureFormat.RGBA32, false );
        RenderTexture.active = rendered;
        readback.ReadPixels( new Rect( 0f, 0f, rendered.width, rendered.height ), 0, 0 );
        readback.Apply( false, false );
        RenderTexture.active = previous;

        var pixels = readback.GetPixels32();
        double sum = 0;
        int max = 0, nonBlack = 0, clipped = 0;

        for( var i = 0; i < pixels.Length; i++ )
        {
          var value = Mathf.Max( pixels[i].r, Mathf.Max( pixels[i].g, pixels[i].b ) );
          sum += value;
          if( value > max )
            max = value;
          if( value > 8 )
            nonBlack++;
          if( value >= 250 )
            clipped++;
        }

        var path = Path.Combine( directory, $"magnified-overlay-{index:d3}.png" );
        File.WriteAllBytes( path, readback.EncodeToPNG() );

        // clipped% is the blob measured directly: solid fill reads high, a contour reads near zero.
        Plugin.Log.LogInfo(
            $"[COTI] magnified overlay -> {path} mean={sum / pixels.Length:F1} max={max} " +
            $"nonBlack={100.0 * nonBlack / pixels.Length:F1}% " +
            $"clipped={100.0 * clipped / pixels.Length:F1}% " +
            $"material[{CotiOpticOverlayCompositor.DescribeMaterial()}]" );
      }
      catch( Exception ex )
      {
        RenderTexture.active = previous;
        Plugin.Log.LogWarning( $"[COTI] magnified overlay dump failed: {ex.Message}" );
      }
      finally
      {
        if( readback != null )
          UnityEngine.Object.Destroy( readback );
        if( rendered != null )
          UnityEngine.Object.Destroy( rendered );
      }
    }
#endif

    /// <summary>
    /// Copies the optic's pose immediately before this camera culls.
    ///
    /// The weapon animates after Update and the optic camera is posed from the weapon, so a copy
    /// taken in Update is one frame behind, which shows while turning. LateUpdate would race BSG's
    /// own updater, since the order of two LateUpdates is undefined without an explicit script
    /// execution order.
    /// </summary>
    private static void MatchOpticBeforeCulling( Camera rendering )
    {
      // ==, not ReferenceEquals: on il2cpp each callback hands over a fresh wrapper for the native camera, so reference
      // identity never matches there; Unity's == compares the native objects.
      if( _broken || rendering != _cam )
        return;

      try
      {
        var optic = Optic.Camera;
        if( optic == null || _go == null )
          return;

        var t = optic.transform;
        _go.transform.SetPositionAndRotation( t.position, t.rotation );

        // Field of view too: read a frame early it shows the zoom the player has just left.
        _cam.fieldOfView = optic.fieldOfView;
      }
      catch( Exception ex )
      {
        // Latched: this runs once per camera per frame, and an unguarded throw at that rate floods
        // the log.
        MarkBroken( "matching the optic transform before culling", ex );
      }
    }

    private static void MarkBroken( string what, Exception ex )
    {
      if( _broken )
        return;
      _broken = true;

      var detail = ex == null ? string.Empty : $": {ex}";
      Plugin.Log.LogError(
          $"[COTI] Magnified thermal camera disabled for this session - {what} failed{detail}" );
    }

    internal static void Teardown()
    {
      CotiUnityInterop.RemovePreCull( PreCullCallback );

      if( _go != null )
        UnityEngine.Object.Destroy( _go );

      _go = null;
      _cam = null;
      _replacing = false;
      _tv = null;
      _broken = false;
      _loggedCreated = false;
      Optic = default( CotiOpticView );

      _mirrored = false;
      _mirroredNearClip = float.NaN;
      _mirroredFarClip = float.NaN;
      _mirroredDepth = float.NaN;
      _mirroredFov = float.NaN;
      Cull.Reset();
      _mirroredAspect = float.NaN;
      _tuned = false;
      Pacer.Reset();

      ReleaseRenderTexture();
    }

    private static void ReleaseRenderTexture()
    {
      if( _rt == null )
        return;

      _rt.Release();
      UnityEngine.Object.Destroy( _rt );
      _rt = null;
      _rtWidth = 0;
      _rtHeight = 0;
    }
  }
}
