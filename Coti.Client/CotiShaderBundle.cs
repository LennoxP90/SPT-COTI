using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// Loads the mod's shader bundle and hands out Coti/Overlay.
  /// </summary>
  internal static class CotiShaderBundle
  {
    /// <summary>
    /// Protects an asset from Resources.UnloadUnusedAssets, which the game runs mid-raid (spawning a bot is enough).
    /// On the il2cpp line a plugin field is not an engine reference, so without this the overlay material is destroyed
    /// under the compositor and the circle stops drawing.
    /// </summary>
    internal static void KeepLoaded( UnityEngine.Object asset )
    {
      if( asset != null )
        asset.hideFlags |= HideFlags.DontUnloadUnusedAsset;
    }

    private const string BundleFileName = "coti_shaders";
    private const string OverlayShaderName = "Coti/Overlay";
    private const string HeatOnlyShaderName = "Coti/HeatOnly";
    private const string TerrainGridShaderName = "Coti/TerrainGrid";
    private const string GlowBakeShaderName = "Coti/GlowBake";
    private const string ScopeHoleShaderName = "Coti/ScopeHole";
    private const string ScopeVignetteShaderName = "Coti/ScopeVignette";
    private const string OccluderShaderName = "Coti/Occluder";
    private const string GlassMirrorShaderName = "Coti/GlassMirror";

    private static AssetBundle _bundle;
    private static Shader _overlay;
    private static Material _material;
    private static Shader _heatOnly;
    private static Shader _terrainGrid;
    private static Shader _glowBake;
    private static Shader _scopeHole;
    private static Shader _scopeVignette;
    private static Shader _occluder;
    private static Shader _glassMirror;
    private static Font _sightFont;
    private static bool _attempted;

    private static string _loadedPath;

    /// <summary>
    /// The overlay shader, or null when the bundle is absent or does not contain it. Null stops the
    /// compositor rather than triggering a fallback, because the fallbacks are the broken
    /// behaviours this bundle replaces.
    /// </summary>
    internal static Shader Overlay
    {
      get
      {
        if( !_attempted )
          Load();
        return _overlay;
      }
    }

    /// <summary>The thermal camera's replacement shader, or null with a bundle that predates it.</summary>
    internal static Shader HeatOnly
    {
      get
      {
        if( !_attempted )
          Load();
        return _heatOnly;
      }
    }

    /// <summary>The thermal camera's terrain, drawn from each terrain's heightmap, or null with a bundle that predates it.</summary>
    internal static Shader TerrainGrid
    {
      get
      {
        if( !_attempted )
          Load();
        return _terrainGrid;
      }
    }

    /// <summary>Lays a lamp's glowing parts out in texture space to find where its glow is, or null with a bundle that predates it.</summary>
    internal static Shader GlowBake
    {
      get
      {
        if( !_attempted )
          Load();
        return _glowBake;
      }
    }

    /// <summary>The eyepiece disc drawn into depth around the player's rifle (CotiScopeHole), or null with a bundle that predates it.</summary>
    internal static Shader ScopeHole
    {
      get
      {
        if( !_attempted )
          Load();
        return _scopeHole;
      }
    }

    /// <summary>PiP-Disabler's vignette multiplied into the riser's heat window (CotiPipVignette), or null with a bundle that predates it.</summary>
    internal static Shader ScopeVignette
    {
      get
      {
        if( !_attempted )
          Load();
        return _scopeVignette;
      }
    }

    /// <summary>A cold surface drawn where a RenderType cannot be overridden (CotiThermalOccluders), or null with a bundle that predates it.</summary>
    internal static Shader Occluder
    {
      get
      {
        if( !_attempted )
          Load();
        return _occluder;
      }
    }

    /// <summary>Glass mirroring bodies, drawn where a RenderType cannot be overridden, or null with a bundle that predates it.</summary>
    internal static Shader GlassMirror
    {
      get
      {
        if( !_attempted )
          Load();
        return _glassMirror;
      }
    }

    /// <summary>The riser's sight text font (CotiSightFont), a dynamic font with its own material, or null with a bundle that predates it.</summary>
    internal static Font SightFont
    {
      get
      {
        if( !_attempted )
          Load();
        return _sightFont;
      }
    }

    internal static Material OverlayMaterial
    {
      get
      {
        if( !_attempted )
          Load();
        return _material;
      }
    }

    /// <summary>
    /// Loads the bundle from beside this assembly. Logs which step failed: a missing bundle, a
    /// bundle that will not open, and a bundle without the expected shader have different fixes.
    /// </summary>
    private static void Load()
    {
      _attempted = true;

      try
      {
        var assemblyPath = Assembly.GetExecutingAssembly().Location;
        var directory = Path.GetDirectoryName( assemblyPath );

        if( string.IsNullOrEmpty( directory ) )
        {
          Plugin.Log.LogError( "[COTI] Cannot resolve the plugin directory - shader bundle not loaded" );
          return;
        }

        var path = Path.Combine( directory, BundleFileName );

        if( !File.Exists( path ) )
        {
          Plugin.Log.LogError(
              $"[COTI] Shader bundle missing at {path}. The COTI overlay cannot render " +
              $"without it. Reinstall the mod so that {BundleFileName} sits beside this plugin." );
          return;
        }

        _loadedPath = path;

        _bundle = AssetBundle.LoadFromFile( path );

        if( _bundle == null )
        {
          Plugin.Log.LogError(
              $"[COTI] AssetBundle.LoadFromFile returned null for {path}. Most likely the " +
              "bundle was built with a different Unity version than this game build." );
          return;
        }

        var materials = CotiUnityInterop.LoadMaterials( _bundle );
        var verbose = Plugin.Config != null && Plugin.Config.VerboseLogging;
        // By shader name: the bundle carries one material per shader, in no guaranteed order.
        for( var i = 0; i < materials.Length; i++ )
        {
          var shader = materials[i] == null ? null : materials[i].shader;
          if( shader == null )
            continue;

          if( shader.name == GlowBakeShaderName )
          {
            _glowBake = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded glow bake shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == ScopeHoleShaderName )
          {
            _scopeHole = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded scope hole shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == GlassMirrorShaderName )
          {
            _glassMirror = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded glass mirror shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == OccluderShaderName )
          {
            _occluder = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded occluder shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == ScopeVignetteShaderName )
          {
            _scopeVignette = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded scope vignette shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == TerrainGridShaderName )
          {
            _terrainGrid = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded terrain shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          if( shader.name == HeatOnlyShaderName )
          {
            _heatOnly = shader;
            if( verbose )
              Plugin.Log.LogInfo( $"[COTI] Loaded replacement shader '{shader.name}' (isSupported={shader.isSupported})" );
            continue;
          }

          // By name too: the sight font brings its own material on the game's text shader.
          if( _material != null || shader.name != OverlayShaderName )
            continue;

          _material = materials[i];
          _overlay = shader;

          if( verbose )
          {
            Plugin.Log.LogInfo(
                $"[COTI] Loaded material '{_material.name}' with shader '{_overlay.name}' " +
                $"(isSupported={_overlay.isSupported}, passes={_material.passCount})" );
          }
        }

        var fonts = CotiUnityInterop.LoadFonts( _bundle );
        _sightFont = fonts.Length > 0 ? fonts[0] : null;
        KeepLoaded( _sightFont );
        KeepLoaded( _sightFont != null ? _sightFont.material : null );

        var shaders = _overlay != null ? new Shader[0] : CotiUnityInterop.LoadShaders( _bundle );

        for( var i = 0; i < shaders.Length; i++ )
        {
          if( shaders[i] != null && shaders[i].name == OverlayShaderName )
          {
            _overlay = shaders[i];
            break;
          }
        }

        if( _overlay == null && shaders.Length == 1 && shaders[0] != null )
        {
          _overlay = shaders[0];
          Plugin.Log.LogWarning(
              $"[COTI] No shader named '{OverlayShaderName}' in the bundle; using the only " +
              $"one present: '{_overlay.name}'" );
        }

        if( _overlay == null )
        {
          Plugin.Log.LogError(
              $"[COTI] Bundle loaded but contains no usable shader. Shaders found: " +
              $"{shaders.Length}. Asset names: {string.Join( ", ", _bundle.GetAllAssetNames() )}" );
          return;
        }

        if( !_overlay.isSupported )
        {
          Plugin.Log.LogError(
              $"[COTI] Shader '{OverlayShaderName}' loaded but reports isSupported=false - " +
              "it will not render. Check the bundle's build target is StandaloneWindows64." );
          _overlay = null;
          return;
        }

        KeepLoaded( _material );
        KeepLoaded( _overlay );
        KeepLoaded( _heatOnly );
        KeepLoaded( _glowBake );

        Plugin.Log.LogInfo(
            $"[COTI] Loaded shader bundle from {path}; '{OverlayShaderName}' ready" );
      }
      catch( Exception ex )
      {
        Plugin.Log.LogError( $"[COTI] Shader bundle load failed: {ex}" );
        _overlay = null;
      }
    }
  }
}
