using System;
using System.Collections.Generic;
using Coti.Shared;
using EFT;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.Rendering;

namespace Coti.Client
{
  /// <summary>
  /// Cold surfaces the thermal cameras draw themselves where a material's RenderType cannot be overridden: EFT 1.3.5
  /// strips Material.SetOverrideTag, so a wall whose shader declares no RenderType, an alpha-tested one, and glass are
  /// skipped by the heat-only replacement and heat behind them shows through. Every world mesh renderer drawing such a
  /// material is drawn with Coti/Occluder through a command buffer on each thermal camera, black with its depth, which
  /// is what Coti/HeatOnly writes for a surface at air temperature. Renderers are grouped in cells; each camera records
  /// only the cells inside its view, right before it renders, as CotiThermalTerrain does with its patches. On 4.1 the tag
  /// is set and nothing is ever wanted here.
  /// </summary>
  internal static class CotiThermalOccluders
  {
    private const float CellMetres = 32f;
    private const float LiveSeconds = 0.5f;
    // The renderer walk's share of a frame after the raid's first: a material that arrives mid-raid costs no hitch.
    private const float WalkSecondsPerFrame = 0.002f;

    private static readonly int MainTexId = Shader.PropertyToID( "_MainTex" );
    private static readonly int ColorId = Shader.PropertyToID( "_Color" );
    private static readonly int CutoffId = Shader.PropertyToID( "_Cutoff" );
    private static readonly int CullId = Shader.PropertyToID( "_Cull" );

    private sealed class Entry
    {
      public Renderer Renderer;
      public int Submesh;
      public Material Proxy;
      public bool Live;
    }

    private sealed class Cell
    {
      public Bounds Box;
      public readonly List<Entry> Entries = new List<Entry>();
    }

    private sealed class View
    {
      public Camera Camera;
      public CommandBuffer Buffer;
      public int Version = -1;
      public bool[] Visible = new bool[0];
    }

    // The materials COTI would have tagged, by instance id, with the stand-in each needs.
    private static readonly Dictionary<int, CotiOccluderKind> Wanted = new Dictionary<int, CotiOccluderKind>();
    private static readonly Dictionary<int, Material> Proxies = new Dictionary<int, Material>();
    private static readonly List<Cell> Cells = new List<Cell>();
    private static readonly List<View> Views = new List<View>();
    private static readonly Plane[] Planes = new Plane[6];
    private static readonly List<Material> Slots = new List<Material>();
    private static bool _dirty;
    // A walk under way: the renderers it walks, how far it has got, and the cells it is building.
    private static IList<MeshRenderer> _walk;
    private static int _walkAt, _walkEntries;
    private static float _walkSeconds;
    private static readonly List<Cell> Building = new List<Cell>();
    private static readonly Dictionary<Vector3Int, Cell> BuildingByKey = new Dictionary<Vector3Int, Cell>();
    private static int _version;
    private static float _nextLive;
    private static bool _subscribed;
    private static bool _broken;

    /// <summary>A new raid: what the last one wanted is let go.</summary>
    internal static void Begin()
    {
      Wanted.Clear();
      foreach( var proxy in Proxies.Values )
        if( proxy != null )
          UnityEngine.Object.Destroy( proxy );
      Proxies.Clear();
      Cells.Clear();
      _walk = null;
      _dirty = false;
      _version++;
    }

    /// <summary>
    /// Finds every wanted surface now, in one go: called as the raid's thermal world is set up, which a COTI host does
    /// during deploy, so the walk (290 ms on Customs) never lands on the frame the goggles come down.
    /// </summary>
    internal static void Prepare()
    {
      if( !_dirty || _walk != null || CotiShaderBundle.Occluder == null )
        return;
      _dirty = false;
      StartWalk();
      Walk( float.MaxValue );
    }

    /// <summary>A material that could not be given tag. Its renderers are found on the next thermal frame.</summary>
    internal static void Want( Material material, string tag )
    {
      var kind = CotiOccluder.For( tag );
      if( kind == CotiOccluderKind.None )
        return;
      var id = material.GetInstanceID();
      if( Wanted.TryGetValue( id, out var had ) && had == kind )
        return;
      Wanted[id] = kind;
      if( Proxies.TryGetValue( id, out var stale ) && stale != null )
        UnityEngine.Object.Destroy( stale );
      Proxies.Remove( id );
      _dirty = true;
    }

    /// <summary>Gives the camera its buffer and keeps the renderers current. Both thermal cameras call it every frame.</summary>
    internal static void Update( Camera camera )
    {
      if( Wanted.Count == 0 || CotiShaderBundle.Occluder == null )
        return;

      if( Find( camera ) == null )
        Add( camera );

      if( _walk == null && _dirty )
      {
        _dirty = false;
        // The first walk of a raid runs whole, in the frame that already sets the raid's thermal world up.
        StartWalk();
        Walk( Cells.Count == 0 ? float.MaxValue : WalkSecondsPerFrame );
        return;
      }
      if( _walk != null )
      {
        Walk( WalkSecondsPerFrame );
        return;
      }

      var now = Time.realtimeSinceStartup;
      if( now < _nextLive )
        return;
      _nextLive = now + LiveSeconds;
      RefreshLive();
    }

    // Every world mesh renderer drawing a wanted material, one entry per submesh, in cells by where it stands. Carried
    // items and loot are left out, as glass leaves them out: a player's own gear never blacks out the image. The cells
    // being built replace the drawn ones only when the walk ends.
    /// <summary>Whether the renderer is drawn at all: enabled, active, and not switched off with forceRenderingOff,
  /// which a map variant, a seasonal prop or a test range uses to hide an object without disabling it. A stand-in
  /// for a hidden surface would keep occluding heat behind a wall nobody can see.</summary>
  private static bool IsDrawn( Renderer renderer ) =>
      renderer.enabled && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;

  private static void StartWalk()
    {
      _walk = UnityEngine.Object.FindObjectsByType<MeshRenderer>( FindObjectsSortMode.None );
      _walkAt = 0;
      _walkEntries = 0;
      _walkSeconds = 0f;
      Building.Clear();
      BuildingByKey.Clear();
    }

    private static void Walk( float budget )
    {
      var started = Time.realtimeSinceStartup;
      var count = _walk.Count;
      while( _walkAt < count )
      {
        Take( _walk[_walkAt++] );
        if( ( _walkAt & 63 ) == 0 && Time.realtimeSinceStartup - started > budget )
          break;
      }
      _walkSeconds += Time.realtimeSinceStartup - started;
      if( _walkAt < count )
        return;

      _walk = null;
      Cells.Clear();
      Cells.AddRange( Building );
      Building.Clear();
      BuildingByKey.Clear();
      _version++;
      Plugin.Log.LogInfo( $"Thermal: {_walkEntries} surface(s) of {Wanted.Count} untaggable material(s) drawn cold in {Cells.Count} cell(s), found in {_walkSeconds * 1000f:0} ms" );
    }

    private static void Take( MeshRenderer renderer )
    {
      if( renderer == null )
        return;
      renderer.SharedMaterialsInto( Slots );
      var any = false;
      foreach( var material in Slots )
        any |= material != null && Wanted.ContainsKey( material.GetInstanceID() );
      if( !any || renderer.GetComponentInParent<Player>( true ) != null || renderer.GetComponentInParent<LootItem>( true ) != null )
        return;

      var bounds = renderer.bounds;
      var c = bounds.center / CellMetres;
      var key = new Vector3Int( Mathf.FloorToInt( c.x ), Mathf.FloorToInt( c.y ), Mathf.FloorToInt( c.z ) );
      if( !BuildingByKey.TryGetValue( key, out var cell ) )
      {
        cell = new Cell { Box = bounds };
        BuildingByKey[key] = cell;
        Building.Add( cell );
      }
      else
        cell.Box.Encapsulate( bounds );

      var live = IsDrawn( renderer );
      for( var i = 0; i < Slots.Count; i++ )
      {
        var material = Slots[i];
        if( material == null || !Wanted.TryGetValue( material.GetInstanceID(), out var kind ) )
          continue;
        cell.Entries.Add( new Entry { Renderer = renderer, Submesh = i, Proxy = ProxyFor( material, kind ), Live = live } );
        _walkEntries++;
      }
    }

    private static Material ProxyFor( Material material, CotiOccluderKind kind )
    {
      var id = material.GetInstanceID();
      if( Proxies.TryGetValue( id, out var proxy ) && proxy != null )
        return proxy;

      // Mirror glass needs its own shader; a bundle without it draws the glass plain.
      var mirror = kind == CotiOccluderKind.GlassMirror && CotiShaderBundle.GlassMirror != null;
      proxy = new Material( mirror ? CotiShaderBundle.GlassMirror : CotiShaderBundle.Occluder ) { name = "COTI occluder" };
      if( kind == CotiOccluderKind.Cutout )
      {
        if( material.HasProperty( MainTexId ) )
        {
          proxy.SetTexture( MainTexId, material.GetTexture( MainTexId ) );
          proxy.SetTextureScale( MainTexId, material.GetTextureScale( MainTexId ) );
          proxy.SetTextureOffset( MainTexId, material.GetTextureOffset( MainTexId ) );
        }
        if( material.HasProperty( ColorId ) )
          proxy.SetColor( ColorId, material.GetColor( ColorId ) );
        // Unity's default for an alpha-tested material that names no cutoff.
        proxy.SetFloat( CutoffId, material.HasProperty( CutoffId ) ? material.GetFloat( CutoffId ) : 0.5f );
      }
      if( kind == CotiOccluderKind.Glass || kind == CotiOccluderKind.GlassMirror && !mirror )
        proxy.SetFloat( CullId, (float)CullMode.Off );
      Proxies[id] = proxy;
      return proxy;
    }

    // A broken window or a switched-off part stops hiding the heat behind it within LiveSeconds. Only cells some camera
    // sees are read.
    private static void RefreshLive()
    {
      var changed = false;
      for( var i = 0; i < Cells.Count; i++ )
      {
        if( !SeenByAny( i ) )
          continue;
        foreach( var entry in Cells[i].Entries )
        {
          var renderer = entry.Renderer;
          var live = renderer != null && IsDrawn( renderer );
          changed |= live != entry.Live;
          entry.Live = live;
        }
      }
      if( changed )
        _version++;
    }

    private static bool SeenByAny( int cell )
    {
      foreach( var view in Views )
        if( cell < view.Visible.Length && view.Visible[cell] )
          return true;
      return false;
    }

    // The view for camera, if it is a thermal camera. Views whose camera has been destroyed are dropped on the way.
    private static View Find( Camera camera )
    {
      View found = null;
      for( var i = Views.Count - 1; i >= 0; i-- )
      {
        var view = Views[i];
        if( view.Camera == null )
        {
          view.Buffer.Release();
          Views.RemoveAt( i );
        }
        // ==, not ReferenceEquals: on il2cpp each callback hands over a fresh wrapper for the native camera.
        else if( view.Camera == camera )
          found = view;
      }
      return found;
    }

    private static void Add( Camera camera )
    {
      var view = new View { Camera = camera, Buffer = new CommandBuffer { name = "COTI thermal occluders" } };
      camera.AddCommandBuffer( CameraEvent.BeforeForwardOpaque, view.Buffer );
      Views.Add( view );

      if( !_subscribed )
      {
        CotiUnityInterop.AddPreRender( PreRenderCallback );
        _subscribed = true;
      }
    }

    // One instance, so the il2cpp seam converts it once.
    private static readonly Action<Camera> PreRenderCallback = OnPreRender;

    private static void OnPreRender( Camera camera )
    {
      if( _broken || Views.Count == 0 )
        return;
      var view = Find( camera );
      if( view == null )
        return;

      try
      {
        Cull( camera, view );
      }
      catch( Exception ex )
      {
        // Latched: this runs for every camera every frame, and an unguarded throw at that rate floods the log.
        _broken = true;
        Plugin.Log.LogError( $"Thermal: occluder culling stopped; its buffers keep their last surfaces. {ex}" );
      }
    }

    private static void Cull( Camera camera, View view )
    {
      GeometryUtility.CalculateFrustumPlanes( camera, Planes );

      var count = Cells.Count;
      var changed = view.Version != _version;
      if( view.Visible.Length < count )
        view.Visible = new bool[count];
      for( var i = 0; i < count; i++ )
      {
        var visible = GeometryUtility.TestPlanesAABB( Planes, Cells[i].Box );
        changed |= visible != view.Visible[i];
        view.Visible[i] = visible;
      }

      if( !changed )
        return;
      view.Version = _version;
      view.Buffer.Clear();
      for( var i = 0; i < count; i++ )
      {
        if( !view.Visible[i] )
          continue;
        foreach( var entry in Cells[i].Entries )
          if( entry.Live && entry.Renderer != null )
            view.Buffer.DrawRenderer( entry.Renderer, entry.Proxy, entry.Submesh, 0 );
      }
    }
  }
}
