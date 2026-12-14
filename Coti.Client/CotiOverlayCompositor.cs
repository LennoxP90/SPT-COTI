using Coti.Shared;
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Coti.Client
{
  internal static class CotiOverlayCompositor
  {
    private const CameraEvent InjectionPoint = CameraEvent.AfterEverything;

    private static readonly int MainTexId = Shader.PropertyToID( "_MainTex" );
    private static readonly int IntensityId = Shader.PropertyToID( "_Intensity" );
    private static readonly int ThresholdId = Shader.PropertyToID( "_Threshold" );
    private static readonly int OutlineMixId = Shader.PropertyToID( "_OutlineMix" );
    private static readonly int OutlineWidthId = Shader.PropertyToID( "_OutlineWidth" );
    private static readonly int OutlineWorldWidthId = Shader.PropertyToID( "_OutlineWorldWidth" );
    private static readonly int PixelsPerMetreId = Shader.PropertyToID( "_PixelsPerMetre" );
    private static readonly int ThermalRectId = Shader.PropertyToID( "_ThermalRect" );
    private static readonly int OutlineMinTexelsId = Shader.PropertyToID( "_OutlineMinTexels" );
    private static readonly int HotColourId = Shader.PropertyToID( "_HotColour" );
    private static readonly int CoolColourId = Shader.PropertyToID( "_CoolColour" );
    private static readonly int CircleGlowId = Shader.PropertyToID( "_CircleGlow" );
    private static readonly int HeatBrightnessId = Shader.PropertyToID( "_HeatBrightness" );
    private static readonly int CirclesId = Shader.PropertyToID( "_Circles" );
    private static readonly int CircleCountId = Shader.PropertyToID( "_CircleCount" );
    private static readonly int AspectId = Shader.PropertyToID( "_Aspect" );
    private static readonly int CutTexId = Shader.PropertyToID( "_CutTex" );
    /// <summary>The overlay's switch for hiding heat behind the eye's depth; copies of the shared material clear it.</summary>
    internal static readonly int EyeDepthTestId = Shader.PropertyToID( "_EyeDepthTest" );

    /// <summary>
    /// The message's brightness. 1 renders the letters at exactly HotColour, the tube's own
    /// near-white phosphor tint.
    /// </summary>
    private const float TextIntensity = 1f;

    private static CommandBuffer _commandBuffer;
    private static Camera _attachedTo;
    private static Material _material;

    private static Texture _setMainTex;
    private static Texture _setCutTex;

    /// <summary>
    /// This frame cuts the scope's silhouette and the riser's window out of the image (CotiScopeCut), so the buffer is
    /// recorded at every pre-cull instead of once per source.
    /// </summary>
    private static bool _cutting;
    private static Texture _source;
    private static bool _recordsPerFrame;

    // All four entries on every write: Unity fixes a material array's length at its first SetVectorArray.
    private static readonly Vector4[] CircleValues = new Vector4[CotiState.MaxTubes];
    private static readonly Vector4[] WrittenCircles = new Vector4[CotiState.MaxTubes];
    private static bool _circlesSet;
    private static float _setCircleCount = float.NaN;
    private static float _setAspect = float.NaN;
    private static float _setThreshold = float.NaN;
    private static float _setOutlineMix = float.NaN;
    private static float _setOutlineWidth = float.NaN;
    private static float _setOutlineWorldWidth = float.NaN;
    private static float _setPixelsPerMetre = float.NaN;
    private static Vector4? _setThermalRect;
    private static float _setOutlineMinTexels = float.NaN;
    private static float _setIntensity = float.NaN;
    private static float _setCircleGlow = float.NaN;
    private static float _setEyeDepthTest = float.NaN;
    private static float _setHeatBrightness = float.NaN;
    private static float _defaultCircleGlow = float.NaN;
    private static Color? _setHotColour;
    private static Color? _setCoolColour;
    private static Texture _recordedSource;

    private static bool _broken;
    private static bool _loggedAttached;

    // Phosphor tint state. The NightVision component is cached per camera rather than fetched
    // every frame; the camera only changes between raids.
    private static bool _loggedTint;
    private static Camera _nightVisionCamera;

    /// <summary>
    /// The tint last written to the material, published so the magnified path can match it.
    ///
    /// Initialised to the shader's own defaults and only reassigned where the material is written,
    /// so it describes what the material holds even when ApplyPhosphorTint declines to touch it.
    /// </summary>
    internal static Color HotColour { get; private set; } = new Color( 1.0f, 0.95f, 0.85f, 1f );

    /// <inheritdoc cref="HotColour"/>
    internal static Color CoolColour { get; private set; } = new Color( 0.9f, 0.45f, 0.15f, 1f );

    internal static void Sync()
    {
      try
      {
        // Switching the overlay off is the retry: nothing else clears the latch.
        if( !( Plugin.Config?.Enabled ?? true ) )
        {
          _broken = false;
          Detach();
          return;
        }

        if( _broken )
        {
          Detach();
          return;
        }

        var camera = CotiFrame.Main;

        if( SightOwnsTheView() )
        {
          Detach();
          return;
        }

        // Attached only while there is something to draw.
        var source = CurrentSource();
        var wanted = source != null
                     && CotiState.Host != null
                     && CotiState.OpenCount > 0
                     && CotiShaderBundle.OverlayMaterial != null;

        if( !wanted || camera == null )
        {
          Detach();
          return;
        }

        // A message keeps its whole circle, so the text stays readable over the scope, as it always has.
        _cutting = CotiState.Showing == CotiShowing.Thermal && CotiScopeCut.Wanted && CotiScopeCut.Ensure( camera );
        _source = source;

        EnsureBuffer( camera, source );

        ApplyMaterialValues( source );
        if( !_cutting )
          CotiScopeCut.Drop();
      }
      catch( Exception ex )
      {
        Detach();
        _broken = true;
        Plugin.Log.LogError(
            $"[COTI] Overlay composite disabled - switch the overlay off and on to retry: {ex}" );
      }
    }

    /// <summary>
    /// Whether an aimed sight owns the picture, so the 1x overlay stands down entirely: a thermal sight, whose own picture
    /// is the thermal. Behind a magnified sight the 1x keeps drawing everywhere the scope does not cover; CotiScopeCut
    /// takes the scope's own silhouette out, so the 1x heat never shows over the scope or its lens. The silhouette has
    /// no inner rim, unlike a hole cut for the lens disc alone, so nothing reads as a second circle inside the scope.
    /// </summary>
    private static bool SightOwnsTheView()
    {
      return CotiOpticCamera.ThermalSightAimed;
    }

    /// <summary>
    /// The thermal while it runs, the device's own message while it boots or shuts down. Both go
    /// through the same material, so the message glows in the phosphor tint inside the circle.
    /// </summary>
    private static Texture CurrentSource()
    {
      if( !CotiThermalCamera.ModeEnabled )
        return null;

      switch( CotiState.Showing )
      {
        case CotiShowing.Thermal:
          return CotiState.Active && CotiThermalCamera.HasOutput ? CotiThermalCamera.Output : null;
        case CotiShowing.Message:
          return CotiDisplayText.Output;
        default:
          return null;
      }
    }

    private static void EnsureBuffer( Camera camera, Texture source )
    {
      // The material from the bundle, not one built from the shader: a material built from a shader whose programs were
      // stripped renders nothing while reporting isSupported=true. Its values outlive a detach, so the cache is dropped
      // only for a different material.
      var material = CotiShaderBundle.OverlayMaterial;
      if( !ReferenceEquals( _material, material ) )
      {
        _material = material;
        _recordedSource = null;
        ForgetMaterialValues();
      }

      if( _commandBuffer == null )
        _commandBuffer = new CommandBuffer { name = "COTI overlay" };

      // The whole composite: the shader blends additively, so the frame is only written to. Re-recorded in place, even
      // while attached, since the camera reads the buffer when it renders. With a cut it is recorded at every pre-cull.
      if( _cutting )
        _recordedSource = null;
      else if( !ReferenceEquals( _recordedSource, source ) )
      {
        _commandBuffer.Clear();
        _commandBuffer.Blit( source, BuiltinRenderTextureType.CameraTarget, _material, 0 );
        _recordedSource = source;
      }

      if( _attachedTo != camera )
      {
        Detach();
        camera.AddCommandBuffer( InjectionPoint, _commandBuffer );
        _attachedTo = camera;
      }

      if( _cutting != _recordsPerFrame )
      {
        CotiUnityInterop.RemovePreRender( PreRenderCallback );
        if( _cutting )
          CotiUnityInterop.AddPreRender( PreRenderCallback );
        _recordsPerFrame = _cutting;
      }

      if( !_loggedAttached )
      {
        _loggedAttached = true;
        Plugin.Log.LogInfo(
            $"[COTI] Overlay attached at {InjectionPoint} using additive blit " +
            $"(thermal {source.width}x{source.height}, no frame read-back)" );
      }
    }

    /// <summary>One instance, so the unsubscribe removes what the subscribe added (CotiUnityInterop.RemovePreRender).</summary>
    private static readonly Action<Camera> PreRenderCallback = RecordCutBeforeRendering;

    /// <summary>
    /// The cut and the composite, at the main camera's pre-render, when its matrices are final for the frame, so the mask
    /// lands on the scope as drawn (PiP-Disabler moves the eye in its own pre-cull; see CotiCollimatorCompositor.Record).
    /// A failure empties the buffer and latches like Sync's.
    /// </summary>
    private static void RecordCutBeforeRendering( Camera rendering )
    {
      // ==, not ReferenceEquals: see CotiOpticOverlayCompositor.RecordBeforeCulling.
      if( _broken || !_cutting || _commandBuffer == null || _source == null || rendering != _attachedTo )
        return;

      try
      {
        _commandBuffer.Clear();
        CotiScopeCut.Record( _commandBuffer, rendering );
        _commandBuffer.Blit( _source, BuiltinRenderTextureType.CameraTarget, _material, 0 );
      }
      catch( Exception ex )
      {
        _commandBuffer.Clear();
        _broken = true;
        Plugin.Log.LogError( $"[COTI] Overlay composite disabled - switch the overlay off and on to retry: {ex}" );
      }
    }

    /// <summary>
    /// Pushes the overlay's inputs onto the material, writing only what changed.
    ///
    /// A message pins threshold, outline and intensity, so a player's outline or high-threshold
    /// preset cannot hollow out or hide the letters. The change-gated setters put the player's
    /// values back on the first thermal frame.
    /// </summary>
    private static void ApplyMaterialValues( Texture source )
    {
      var image = Plugin.Config.Image;

      SetTextureIfChanged( MainTexId, source, ref _setMainTex );
      SetTextureIfChanged( CutTexId, _cutting ? (Texture)CotiScopeCut.Mask : Texture2D.blackTexture, ref _setCutTex );
      SetCircles();

      ApplyPhosphorTint();
      _material.SetVector( CotiHeatColour.OverrideId, CotiHeatColour.Goggle() );

      // The circle's faint glow is the display being lit. Behind a magnified sight it would light a disc over the scope,
      // so there a message is its text alone.
      if( float.IsNaN( _defaultCircleGlow ) )
        _defaultCircleGlow = _material.GetFloat( CircleGlowId );
      var textOnly = CotiState.Showing == CotiShowing.Message && CotiOpticCamera.MagnifiedSightAimed;
      SetFloatIfChanged( CircleGlowId, textOnly ? 0f : _defaultCircleGlow, ref _setCircleGlow );

      // Heat behind the eye's depth is hidden, so a wall the thermal camera skipped still hides what is behind it. Needs
      // the heat-only thermal, whose alpha is each surface's eye depth; the display text has no depth and is never hidden.
      var eyeDepthTest = CotiShaderBundle.HeatOnly != null && CotiState.Showing != CotiShowing.Message;
      SetFloatIfChanged( EyeDepthTestId, eyeDepthTest ? 1f : 0f, ref _setEyeDepthTest );

      if( CotiState.Showing == CotiShowing.Message )
      {
        // The display text is drawn screen-sized, not in the thermal's box.
        SetThermalRect( CotiCropBox.Whole );
        SetFloatIfChanged( ThresholdId, 0f, ref _setThreshold );
        SetFloatIfChanged( OutlineMixId, 0f, ref _setOutlineMix );
        SetFloatIfChanged( IntensityId, TextIntensity * PhosphorFade, ref _setIntensity );
        SetFloatIfChanged( HeatBrightnessId, 1f, ref _setHeatBrightness );
        return;
      }

      // The thermal renders only a box around the circle; the full frame's rows are its rows over the box's height,
      // which is what the outline's sizes are worked out per.
      var box = CotiThermalCamera.Box;
      SetThermalRect( box );
      var fullRows = CotiThermalCamera.Output == null ? 0 : Mathf.RoundToInt( CotiThermalCamera.Output.height / box.Height );

      SetFloatIfChanged( ThresholdId, Mathf.Clamp01( image.HeatThreshold ), ref _setThreshold );
      SetFloatIfChanged( OutlineMixId, Mathf.Clamp01( image.OutlineMix ), ref _setOutlineMix );
      SetFloatIfChanged( HeatBrightnessId, Mathf.Clamp( image.HeatBrightness, 0.25f, 2f ), ref _setHeatBrightness );
      SetOutlineRange( image, fullRows, _attachedTo != null ? _attachedTo.pixelHeight : Screen.height, 1f );

      // Perspective outline, only with the heat-only thermal: it is what puts each surface's distance in alpha.
      var thickness = CotiShaderBundle.HeatOnly != null ? Mathf.Max( 0f, image.OutlineThicknessCm ) / 100f : 0f;
      SetFloatIfChanged( OutlineWorldWidthId, thickness, ref _setOutlineWorldWidth );
      SetFloatIfChanged( PixelsPerMetreId, CotiOverlayScale.PixelsPerMetre( fullRows, CotiThermalCamera.FieldOfView ),
          ref _setPixelsPerMetre );
      SetFloatIfChanged( IntensityId,
          Mathf.Max( 0f, image.OverlayIntensity ) * PhosphorFade * CotiPowerToggle.Frame.GainBoost,
          ref _setIntensity );
    }

    /// <summary>
    /// The outline's floor and cap for a target of <paramref name="rows"/> shown <paramref name="screenRows"/> pixels
    /// tall at <paramref name="zoom"/>; see <see cref="CotiOverlayScale.OutlineRange"/>.
    /// </summary>
    private static void SetOutlineRange( CotiImageConfig image, int rows, float screenRows, float zoom )
    {
      float min, max;
      CotiOverlayScale.OutlineRange( Mathf.Max( 0.5f, image.OutlineWidth ), screenRows, zoom,
          CotiOverlayScale.TexelsPerPixel( rows, screenRows ), out min, out max );
      SetFloatIfChanged( OutlineMinTexelsId, min, ref _setOutlineMinTexels );
      SetFloatIfChanged( OutlineWidthId, max, ref _setOutlineWidth );
    }

    private static void SetThermalRect( CotiCropBox box )
    {
      var value = new Vector4( box.X, box.Y, box.Width, box.Height );
      if( _setThermalRect.HasValue && _setThermalRect.Value == value )
        return;

      _material.SetVector( ThermalRectId, value );
      _setThermalRect = value;
    }

    /// <summary>
    /// The open tubes' circles, the only places the shader lets anything through. Unused entries are zero; the shader
    /// reads only the first _CircleCount.
    /// </summary>
    private static void SetCircles()
    {
      var changed = !_circlesSet;
      for( var i = 0; i < CircleValues.Length; i++ )
      {
        var circle = i < CotiState.OpenCount ? CotiState.OpenCircles[i] : default( CotiCircle );
        CircleValues[i] = new Vector4( circle.U, circle.V, circle.Radius, circle.Feather );
        changed |= CircleValues[i] != WrittenCircles[i];
      }

      if( changed )
      {
        _material.SetVectorArray( CirclesId, CircleValues );
        Array.Copy( CircleValues, WrittenCircles, CircleValues.Length );
        _circlesSet = true;
      }

      SetFloatIfChanged( CircleCountId, CotiState.OpenCount, ref _setCircleCount );
      SetFloatIfChanged( AspectId, CotiState.Aspect, ref _setAspect );
    }

    private static void SetFloatIfChanged( int id, float value, ref float last )
    {
      if( last == value )
        return;

      _material.SetFloat( id, value );
      last = value;
    }

    private static void SetColorIfChanged( int id, Color value, ref Color? last )
    {
      if( last.HasValue && last.Value == value )
        return;

      _material.SetColor( id, value );
      last = value;
    }

    private static void SetTextureIfChanged( int id, Texture value, ref Texture last )
    {
      if( ReferenceEquals( last, value ) )
        return;

      _material.SetTexture( id, value );
      last = value;
    }

    /// <summary>
    /// Drops what this compositor believes the material holds. Called when _material becomes a different object.
    /// </summary>
    private static void ForgetMaterialValues()
    {
      _setMainTex = null;
      _setCutTex = null;
      _circlesSet = false;
      _setCircleCount = float.NaN;
      _setAspect = float.NaN;
      _setThreshold = float.NaN;
      _setHeatBrightness = float.NaN;
      _setOutlineMix = float.NaN;
      _setOutlineWidth = float.NaN;
      _setOutlineWorldWidth = float.NaN;
      _setPixelsPerMetre = float.NaN;
      _setThermalRect = null;
      _setOutlineMinTexels = float.NaN;
      _setIntensity = float.NaN;
      _setCircleGlow = float.NaN;
      _setEyeDepthTest = float.NaN;
      _setHotColour = null;
      _setCoolColour = null;
    }

    /// <summary>
    /// Tints the heat to the tube's phosphor colour, read at runtime so it follows the player's
    /// own settings rather than a per-host value that would go stale.
    ///
    /// Hot trends toward white: it is brightness that reads as heat, and a green blob on a green
    /// image would not.
    ///
    /// The phosphor comes from whichever mod owns the tube - see CotiTubeBridge. NightVision.Color
    /// is only the fallback, since Borkel 3.0 does not write it.
    /// </summary>
    private static void ApplyPhosphorTint()
    {
      var read = ResolveNightVision();
      if( read == null )
      {
        PhosphorFade = 1f;
        return;
      }

      var tube = read.Value;
      PhosphorFade = ComputeFade( tube );

      var phosphor = tube.Color;
      var fromBridge = false;
      if( tube.Mono != null && CotiTubeBridge.TryPhosphor( tube.Mono, out var bridged ) )
      {
        phosphor = bridged;
        fromBridge = true;
      }

      // Leave the shader's own defaults in place rather than tint the heat to nothing, which an
      // unwritten NightVision.Color would do under Borkel 3.0.
      float hueR, hueG, hueB;
      if( !CotiPhosphorTint.TryHue( phosphor.r, phosphor.g, phosphor.b, out hueR, out hueG, out hueB ) )
        return;

      float hotR, hotG, hotB;
      CotiPhosphorTint.Hot( hueR, hueG, hueB, out hotR, out hotG, out hotB );

      HotColour = new Color( hotR, hotG, hotB, 1f );
      CoolColour = new Color( hueR, hueG, hueB, 1f );

      SetColorIfChanged( HotColourId, HotColour, ref _setHotColour );
      SetColorIfChanged( CoolColourId, CoolColour, ref _setCoolColour );

      if( !_loggedTint )
      {
        _loggedTint = true;

        // "NightVision.Color" with Borkel 3.0 installed means the bridge failed to bind.
        Plugin.Log.LogInfo(
            $"[COTI] Heat tinted from the tube's phosphor: " +
            $"({hueR:F2}, {hueG:F2}, {hueB:F2}) " +
            $"via {( fromBridge ? "the tube's own renderer" : tube.Source + " colour" )}" );
      }
    }

    internal static float PhosphorFade { get; private set; } = 1f;

    /// <summary>
    /// The main camera's NightVision, for the timing trace. Exposed rather than resolved a second
    /// time so the trace reports the same component the tint and fade were computed from.
    /// </summary>
    internal static CotiTubeRead? Tube
    {
      get { return ResolveNightVision(); }
    }

    /// <summary>
    /// Rides vanilla's switch flash - a ~100 ms dip in CurrentColor as the tube lights, not a fade
    /// across the whole switch. A replacement renderer does not draw that flash, so following it
    /// there would blink the overlay out with nothing on screen to explain it.
    /// </summary>
    private static float ComputeFade( CotiTubeRead tube )
    {
      if( CotiTubeBridge.Present )
        return 1f;

      var full = tube.Color;
      var current = tube.Current;

      return CotiPhosphorTint.Fade(
          current.r + current.g + current.b,
          full.r + full.g + full.b );
    }

    /// <summary>
    /// The main camera's NightVision component, cached per camera. GetComponent every frame would
    /// be wasteful, and the camera only changes between raids.
    /// </summary>
    private static CotiTubeRead? ResolveNightVision()
    {
      var camera = CotiFrame.Main;
      if( camera == null )
        return null;

      if( !ReferenceEquals( _nightVisionCamera, camera ) )
      {
        _nightVisionCamera = camera;
        _loggedTint = false;
      }

      return CotiTubeRead.Read( camera );
    }

    /// <summary>
    /// What this material is actually set to. While a thermal sight is up this compositor is detached, so
    /// ApplyMaterialValues does not run and these hold whatever was last set before the sight came up.
    /// </summary>
    internal static string DescribeMaterial()
    {
      if( _material == null )
        return "(no material)";

      return $"threshold={_material.GetFloat( ThresholdId ):F2} " +
             $"intensity={_material.GetFloat( IntensityId ):F2} " +
             $"outlineMix={_material.GetFloat( OutlineMixId ):F2} " +
             $"outlineWidth={_material.GetFloat( OutlineWidthId ):F2} " +
             $"attached={( _commandBuffer != null && _attachedTo != null )}";
    }

    internal static RenderTexture RenderOverlayForDiagnostics( int width, int height )
    {
      if( _material == null || CotiThermalCamera.Output == null )
        return null;

      var target = new RenderTexture( width, height, 0, RenderTextureFormat.ARGB32 )
      {
        name = "CotiOverlayDiagnostic",
      };
      target.Create();

      var previous = RenderTexture.active;
      RenderTexture.active = target;
      GL.Clear( false, true, Color.black );
      RenderTexture.active = previous;

      // No eye depth is bound outside the camera's own render.
      var eyeDepthTest = _material.GetFloat( EyeDepthTestId );
      _material.SetFloat( EyeDepthTestId, 0f );
      Graphics.Blit( CotiThermalCamera.Output, target, _material, 0 );
      _material.SetFloat( EyeDepthTestId, eyeDepthTest );
      return target;
    }

    // The buffer lives for the session; Plugin.OnDestroy only calls Detach, so the buffer is freed at process
    // exit. Add a Release there if the plugin ever unloads mid-session.
    internal static void Detach()
    {
      CotiUnityInterop.RemovePreRender( PreRenderCallback );
      _recordsPerFrame = false;

      // Unity's null: a destroyed camera has no buffer list left to remove from.
      if( _attachedTo != null )
      {
        try
        {
          _attachedTo.RemoveCommandBuffer( InjectionPoint, _commandBuffer );
        }
        catch( Exception ex )
        {
          Plugin.Log.LogWarning( $"[COTI] Removing overlay command buffer failed: {ex.Message}" );
        }
      }
      _attachedTo = null;
    }
  }
}
