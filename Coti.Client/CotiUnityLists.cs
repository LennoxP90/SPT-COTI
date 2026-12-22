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

#if SPT50
    private static readonly System.IntPtr IsEmptyCall =
        Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall( "UnityEngine.MaterialPropertyBlock::get_isEmpty_Injected" );
#endif

    /// <summary>
    /// MaterialPropertyBlock.isEmpty. On 5.0 the interop's own reads true for a full block: the engine answers in one byte
    /// and the interop reads four.
    /// </summary>
    internal static unsafe bool Empty( this MaterialPropertyBlock block )
    {
#if SPT50
      return IsEmptyCall == System.IntPtr.Zero || ( (delegate* unmanaged<System.IntPtr, byte>)IsEmptyCall )( block.m_Ptr ) != 0;
#else
      return block.isEmpty;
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
