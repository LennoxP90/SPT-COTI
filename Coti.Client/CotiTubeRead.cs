using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// The main camera's night vision as COTI reads it: whether the tube is lit, its phosphor colour, and the colour it
  /// draws this frame, which dips during the switch flash. Mono is BSG's NightVision component when that is what
  /// renders, for the tube bridge; on EFT 1.3.5's RenderStack path it is null.
  /// </summary>
  internal readonly struct CotiTubeRead
  {
    internal readonly bool On;
    internal readonly Color Color;
    internal readonly Color Current;
    internal readonly BSG.CameraEffects.NightVision Mono;
    internal readonly string Source;

    private CotiTubeRead( bool on, Color color, Color current, BSG.CameraEffects.NightVision mono, string source )
    {
      On = on;
      Color = color;
      Current = current;
      Mono = mono;
      Source = source;
    }

    private static Camera _camera;
#if SPT50
    private static bool _logged;
#else
    private static BSG.CameraEffects.NightVision _component;
#endif

    /// <summary>
    /// The camera's night vision, or null when it has none. Looked up once per camera, read every frame. On 1.3.5 the
    /// EffectsController hands it out as INightVision, backed by BSG's component or by RenderStack's
    /// NightVisionController, and either is read the same way so the image follows the night vision the game draws.
    /// </summary>
    internal static CotiTubeRead? Read( Camera camera )
    {
      if( camera == null )
        return null;

      if( !ReferenceEquals( _camera, camera ) )
      {
        _camera = camera;
#if SPT50
        _logged = false;
#else
        _component = camera.GetComponent<BSG.CameraEffects.NightVision>();
#endif
      }

#if SPT50
      // The game's own camera manager hands out the effects; on 1.3.5 they are not a component of the camera.
      var effects = EFT.CameraControl.CameraManager.Exist ? EFT.CameraControl.CameraManager.Instance?.EffectsController : null;
      var nightVision = effects != null ? effects.NightVision : null;
      var native = nightVision as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase;
      var mono = native?.TryCast<BSG.CameraEffects.NightVision>();
      var controller = mono == null ? native?.TryCast<NightVisionController>() : null;
      if( !_logged )
      {
        _logged = true;
        Plugin.Log.LogInfo( $"[COTI] Night vision read from {( mono != null ? "NightVision" : controller != null ? "NightVisionController (RenderStack)" : effects == null ? "nothing: no EffectsController" : "nothing: unknown INightVision" )}" );
      }

      if( mono != null )
        return new CotiTubeRead( mono.On, mono.Color, mono.CurrentColor, mono, "NightVision" );

      if( controller == null )
        return null;

      var effect = controller._nightVisionEffect;
      var color = controller._color;
      return new CotiTubeRead( controller.On, color, effect != null ? effect.CurrentColor : color, null, "NightVisionController" );
#else
      var component = _component;
      return component == null
        ? (CotiTubeRead?)null
        : new CotiTubeRead( component.On, component.Color, EftCompat.NightVisionCurrentColor( component ), component, "NightVision" );
#endif
    }
  }
}
