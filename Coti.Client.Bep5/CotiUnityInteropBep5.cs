using System;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// The Mono half of CotiUnityInterop, where both delegate types are ordinary C# delegates and
  /// there is nothing to convert. Kept beside the il2cpp version so the two are read together.
  /// </summary>
  internal static class CotiUnityInteropBep5
  {
    internal static void Install()
    {
      CotiUnityInterop.AddPreCull = callback => Camera.onPreCull += new Camera.CameraCallback( callback );
      CotiUnityInterop.RemovePreCull = callback => Camera.onPreCull -= new Camera.CameraCallback( callback );
      CotiUnityInterop.AddPreRender = callback => Camera.onPreRender += new Camera.CameraCallback( callback );
      CotiUnityInterop.RemovePreRender = callback => Camera.onPreRender -= new Camera.CameraCallback( callback );

      CotiUnityInterop.Window = ( id, rect, draw, title ) =>
          GUI.Window( id, rect, new GUI.WindowFunction( draw ), title );

      CotiUnityInterop.LoadMaterials = bundle => bundle.LoadAllAssets<Material>();
      CotiUnityInterop.LoadShaders = bundle => bundle.LoadAllAssets<Shader>();
      CotiUnityInterop.LoadFonts = bundle => bundle.LoadAllAssets<Font>();
    }
  }
}
