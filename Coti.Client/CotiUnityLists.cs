using System.Collections.Generic;
using UnityEngine;
#if SPT50
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Coti.Client
{
  /// <summary>
  /// Unity's non-allocating list and array overloads, for both BepInEx generations.
  ///
  /// Under Mono they take a System.Collections.Generic.List or a managed array, and that is what every caller passes.
  /// Under il2cpp the interop exposes them only for Il2CppSystem lists and arrays, so on 5.0 these fill the caller's
  /// managed list from the allocating overload instead (one array per call on 5.0; reuse an Il2CppSystem
  /// list per caller if a profile ever shows it).
  /// </summary>
  internal static class CotiUnityLists
  {
    internal static void ChildrenInto<T>( this Component root, bool includeInactive, List<T> into ) where T : Component
    {
#if SPT50
      into.Clear();
      foreach( var found in root.GetComponentsInChildren<T>( includeInactive ) )
        into.Add( found );
#else
      root.GetComponentsInChildren( includeInactive, into );
#endif
    }

    internal static void ChildrenInto<T>( this GameObject root, bool includeInactive, List<T> into ) where T : Component
    {
      root.transform.ChildrenInto( includeInactive, into );
    }

    /// <summary>
    /// Component.GetComponentInParent&lt;T&gt;(bool). SPT's Il2CppInterop 1.6.7 generates that overload with T unconstrained
    /// while its body casts to T, so the JIT rejects every call (Il2CppLint IL013); 5.0 looks the type up by its il2cpp
    /// type instead.
    /// </summary>
    internal static T InParent<T>( this Component child, bool includeInactive ) where T : Component
    {
#if SPT50
      var found = child.GetComponentInParent( Il2CppInterop.Runtime.Il2CppType.Of<T>(), includeInactive );
      return found == null ? null : found.TryCast<T>();
#else
      return child.GetComponentInParent<T>( includeInactive );
#endif
    }

    internal static void ComponentsInto<T>( this Component root, List<T> into ) where T : Component
    {
#if SPT50
      into.Clear();
      foreach( var found in root.GetComponents<T>() )
        into.Add( found );
#else
      root.GetComponents( into );
#endif
    }

    internal static void SharedMaterialsInto( this Renderer renderer, List<Material> into )
    {
#if SPT50
      into.Clear();
      foreach( var material in renderer.sharedMaterials )
        into.Add( material );
#else
      renderer.GetSharedMaterials( into );
#endif
    }

    internal static void ActiveTerrainsInto( List<Terrain> into )
    {
#if SPT50
      into.Clear();
      foreach( var terrain in Terrain.activeTerrains )
        into.Add( terrain );
#else
      Terrain.GetActiveTerrains( into );
#endif
    }

#if SPT50
    // One native mirror per managed source array, so a per-frame upload allocates nothing after the first.
    // SetData takes Il2CppSystem.Array, so the wrapper over the same native array is kept beside it.
    private static readonly Dictionary<Vector4[], (Il2CppStructArray<Vector4> Values, Il2CppSystem.Array Array)> Mirrors =
        new Dictionary<Vector4[], (Il2CppStructArray<Vector4>, Il2CppSystem.Array)>();
#endif

    /// <summary>ComputeBuffer.SetData of the first count elements.</summary>
    internal static void Upload( this ComputeBuffer buffer, Vector4[] data, int count )
    {
#if SPT50
      var mirror = MirrorOf( data );
      for( var i = 0; i < count; i++ )
        mirror.Values[i] = data[i];
      buffer.SetData( mirror.Array, 0, 0, count );
#else
      buffer.SetData( data, 0, 0, count );
#endif
    }

    /// <summary>ComputeBuffer.GetData of the first data.Length elements. Waits for the GPU to finish writing them.</summary>
    internal static void Download( this ComputeBuffer buffer, Vector4[] data )
    {
#if SPT50
      var mirror = MirrorOf( data );
      buffer.GetData( mirror.Array, 0, 0, data.Length );
      for( var i = 0; i < data.Length; i++ )
        data[i] = mirror.Values[i];
#else
      buffer.GetData( data, 0, 0, data.Length );
#endif
    }

#if SPT50
    private static (Il2CppStructArray<Vector4> Values, Il2CppSystem.Array Array) MirrorOf( Vector4[] data )
    {
      if( !Mirrors.TryGetValue( data, out var mirror ) )
      {
        var values = new Il2CppStructArray<Vector4>( data.Length );
        Mirrors[data] = mirror = ( values, new Il2CppSystem.Array( values.Pointer ) );
      }
      return mirror;
    }
#endif
  }
}
