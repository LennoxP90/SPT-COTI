using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// The il2cpp half of CotiUnityInterop.
  ///
  /// Camera.CameraCallback and GUI.WindowFunction are Il2CppSystem.MulticastDelegate subclasses
  /// here, not C# delegates, so every managed callback has to be converted before Unity will take
  /// it. ConvertDelegate mints a fresh native delegate on each call, which matters twice: an
  /// unsubscribe handed a fresh one removes nothing, and GUI.Window is called several times a
  /// frame. Both are solved by converting once per managed delegate and remembering the pairing.
  /// </summary>
  internal static class CotiUnityInteropBep6
  {
    /// <summary>One native delegate per managed callback, shared by onPreCull and onPreRender, so a remove finds it.</summary>
    private static readonly Dictionary<Action<Camera>, Camera.CameraCallback> CameraCallbacks =
        new Dictionary<Action<Camera>, Camera.CameraCallback>();

    private static readonly Dictionary<Action<int>, GUI.WindowFunction> WindowFunctions =
        new Dictionary<Action<int>, GUI.WindowFunction>();

    internal static void Install()
    {
      CotiUnityInterop.AddPreCull = callback => Camera.onPreCull += NativeCameraCallback( callback );
      CotiUnityInterop.RemovePreCull = callback =>
      {
        // Nothing was ever subscribed, so there is nothing to remove and no delegate to mint.
        if( CameraCallbacks.TryGetValue( callback, out var native ) )
          Camera.onPreCull -= native;
      };

      CotiUnityInterop.AddPreRender = callback => Camera.onPreRender += NativeCameraCallback( callback );
      CotiUnityInterop.RemovePreRender = callback =>
      {
        if( CameraCallbacks.TryGetValue( callback, out var native ) )
          Camera.onPreRender -= native;
      };

      CotiUnityInterop.Window = ( id, rect, draw, title ) =>
          GUI.Window( id, rect, NativeWindowFunction( draw ), title );

      CotiUnityInterop.LoadMaterials = bundle => LoadAll<Material>( bundle );
      CotiUnityInterop.LoadShaders = bundle => LoadAll<Shader>( bundle );
      CotiUnityInterop.LoadFonts = bundle => LoadAll<Font>( bundle );
    }

    /// <summary>
    /// The il2cpp LoadAllAssets is not generic and returns every asset in the bundle as Object.
    /// TryCast returns null for an element of the wrong type rather than throwing, which is what
    /// makes filtering by type possible at all here.
    /// </summary>
    private static T[] LoadAll<T>( AssetBundle bundle ) where T : UnityEngine.Object
    {
      var all = bundle.LoadAllAssets();
      if( all == null )
        return new T[0];

      var matched = new List<T>();
      foreach( var asset in all )
      {
        var typed = asset?.TryCast<T>();
        if( typed != null )
          matched.Add( typed );
      }

      return matched.ToArray();
    }

    private static Camera.CameraCallback NativeCameraCallback( Action<Camera> callback )
    {
      if( !CameraCallbacks.TryGetValue( callback, out var native ) )
      {
        native = DelegateSupport.ConvertDelegate<Camera.CameraCallback>( callback );
        CameraCallbacks[callback] = native;
      }

      return native;
    }

    private static GUI.WindowFunction NativeWindowFunction( Action<int> draw )
    {
      if( !WindowFunctions.TryGetValue( draw, out var native ) )
      {
        native = DelegateSupport.ConvertDelegate<GUI.WindowFunction>( draw );
        WindowFunctions[draw] = native;
      }

      return native;
    }
  }
}
