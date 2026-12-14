using System;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// The two places this mod hands a delegate to Unity, which cannot be written once for both
  /// BepInEx generations.
  ///
  /// Under Mono, Camera.CameraCallback and GUI.WindowFunction are ordinary C# delegate types and a
  /// method group converts to them implicitly. Under il2cpp they are generated classes deriving
  /// from Il2CppSystem.MulticastDelegate, which no method group converts to at all: the managed
  /// delegate has to go through DelegateSupport.ConvertDelegate first.
  ///
  /// That conversion also produces a NEW native delegate each time it is called, so an
  /// unsubscribe has to be handed the same converted instance the subscribe used or it silently
  /// removes nothing. Keeping the pairing inside the per-generation implementation is the whole
  /// reason this is a seam rather than a cast at each call site.
  ///
  /// The defaults are inert rather than throwing: a build whose bootstrap forgot to install them
  /// loses the optic camera sync and the tuner window, and leaves everything else working.
  /// </summary>
  internal static class CotiUnityInterop
  {
    /// <summary>Subscribe to Camera.onPreCull.</summary>
    internal static Action<Action<Camera>> AddPreCull = _ => { };

    /// <summary>
    /// Unsubscribe from Camera.onPreCull. Must be given the same Action instance AddPreCull
    /// received, which for a static method group it always is.
    /// </summary>
    internal static Action<Action<Camera>> RemovePreCull = _ => { };

    /// <summary>Subscribe to Camera.onPreRender. Same pairing rule as AddPreCull.</summary>
    internal static Action<Action<Camera>> AddPreRender = _ => { };

    /// <summary>Unsubscribe from Camera.onPreRender. Same pairing rule as RemovePreCull.</summary>
    internal static Action<Action<Camera>> RemovePreRender = _ => { };

    /// <summary>
    /// GUI.Window. Returns the window's rect after the user has dragged it, which is what the
    /// callers persist, so the inert default returns the rect it was given unchanged.
    /// </summary>
    internal static Func<int, Rect, Action<int>, string, Rect> Window = ( id, rect, draw, title ) => rect;

    /// <summary>
    /// AssetBundle.LoadAllAssets&lt;T&gt; is generic under Mono and non-generic under il2cpp, where
    /// it hands back an Il2CppReferenceArray of Object that each element has to be cast out of.
    /// Only these asset types are ever loaded, so the seam names them rather than being
    /// generic over something neither generation agrees on.
    /// </summary>
    internal static Func<AssetBundle, Material[]> LoadMaterials = _ => new Material[0];

    internal static Func<AssetBundle, Shader[]> LoadShaders = _ => new Shader[0];

    internal static Func<AssetBundle, Font[]> LoadFonts = _ => new Font[0];
  }
}
