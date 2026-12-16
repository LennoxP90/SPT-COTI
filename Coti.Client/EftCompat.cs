using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;
#if !SPT40
using EFT;
using EFT.InventoryLogic;
using EFT.Utilities;
#endif

namespace Coti.Client
{
  /// <summary>
  /// Everything that differs between the SPT 4.0 and 4.1 game builds.
  ///
  /// Most types keep their real names on both, but Player.ToggleGoggles becomes method_15 and
  /// NightVision.CurrentColor becomes Color_0, so both are matched by shape - a local-variable type
  /// for the method, a return type for the property. ToggleGoggles is still public on 4.0 despite
  /// the rename, so do not filter on visibility.
  ///
  /// Shape-based binding fails quietly: it returns a plausible member, the patch applies, and
  /// nothing works. Verify a new lookup against the real assembly rather than the compiler's error
  /// list, which stops naming types once an earlier name in the same statement has failed.
  /// </summary>
  internal static class EftCompat
  {
#if SPT40
    private static readonly Assembly Game = typeof( EFT.InventoryLogic.Item ).Assembly;

    /// <summary>
    /// Assembly-CSharp declares types that fail to load: some of its delegate types lack the
    /// sealed flag a delegate must have, which the type loader rejects. GetTypes() throws for the
    /// whole assembly when any one type fails, so lookups use the types that did load.
    /// </summary>
    private static Type[] _gameTypes;

    private static Type[] GameTypes()
    {
      if( _gameTypes != null )
        return _gameTypes;

      try
      {
        return _gameTypes = Game.GetTypes();
      }
      catch( ReflectionTypeLoadException ex )
      {
        return _gameTypes = ex.Types.Where( t => t != null ).ToArray();
      }
    }

    /// <summary>
    /// Declaring type per searched member name, resolved once.
    ///
    /// Scans all types and demands exactly one match: metadata order is not preserved across game
    /// updates, so a second declaring type would otherwise change which one gets patched.
    /// </summary>
    private static readonly Dictionary<string, Type> DeclaringTypes = new Dictionary<string, Type>();

    private static Type TypeDeclaring( string methodName )
    {
      Type cached;
      if( DeclaringTypes.TryGetValue( methodName, out cached ) )
        return cached;

      var found = ScanForTypeDeclaring( methodName );
      DeclaringTypes[methodName] = found;
      return found;
    }

    private static Type ScanForTypeDeclaring( string methodName )
    {
      var hits = new List<Type>();

      foreach( var t in GameTypes() )
      {
        try
        {
          if( t.GetMethod( methodName, AccessTools.all | BindingFlags.DeclaredOnly ) != null )
            hits.Add( t );
        }
        catch( AmbiguousMatchException )
        {
          // Two overloads declared on this type. It is still the declaring type and the caller
          // picks the overload; uncaught, this would take the whole patch down.
          hits.Add( t );
        }
        catch( TypeLoadException )
        {
          // Assembly-CSharp declares types that fail to load; see GameTypes.
        }
      }

      if( hits.Count == 1 )
        return hits[0];

      if( hits.Count == 0 )
        throw new InvalidOperationException( $"[COTI] no type in Assembly-CSharp declares {methodName}" );

      throw new InvalidOperationException(
          $"[COTI] {hits.Count} types in Assembly-CSharp declare {methodName} " +
          $"({string.Join( ", ", hits.Select( t => t.FullName ).ToArray() )}) - cannot tell which one is meant" );
    }

    internal static Type IconCreatorType => TypeDeclaring( "GetItemIcon" );
    private static Type ObjectsFactoryType => TypeDeclaring( "CreateItemAsync" );

    internal static MethodBase GetItemIconMethod()
    {
      return AccessTools.Method( IconCreatorType, "GetItemIcon" );
    }

    internal static MethodBase CreateItemAsyncMethod()
    {
      return AccessTools.Method( ObjectsFactoryType, "CreateItemAsync" );
    }

    /// <summary>
    /// 4.0's AttachMods is a private async method whose own name is a PUA character, so it
    /// is matched on parameter-name shape instead. Parameter names are Param table entries
    /// and survive release builds; the obfuscation map does not.
    /// </summary>
    private static readonly string[] AttachModsParams =
        { "containerCollection", "collectionView", "cameraType", "player", "isAnimated", "ct", "yield" };

    internal static MethodBase AttachModsMethod()
    {
      var hit = ObjectsFactoryType
                .GetMethods( AccessTools.all )
                .FirstOrDefault( m =>
                {
                  var p = m.GetParameters();
                  return p.Length == AttachModsParams.Length
                      && p.Select( x => x.Name ).SequenceEqual( AttachModsParams );
                } );

      if( hit == null )
        throw new InvalidOperationException(
            "[COTI] no method on the objects factory matches the AttachMods parameter shape" );
      return hit;
    }

    /// <summary>
    /// The nested SlotView class that declares InsertItem is PUA-named on 4.0. InsertItem itself
    /// keeps its name.
    /// </summary>
    internal static MethodBase InsertItemMethod()
    {
      return AccessTools.Method( TypeDeclaring( "InsertItem" ), "InsertItem" );
    }

    /// <summary>
    /// _fileCacheIndex and _memoryCacheIndex are private fields on the obfuscated
    /// icon-creator base type on 4.0 (public on 4.1), so their names are wiped along with the
    /// type names and both report an empty Name. They are found
    /// by shape instead: exactly two Dictionary&lt;int, X&gt; fields exist on that base
    /// type, and X is either int (file cache: hash -> file id) or the icon type itself
    /// (memory cache: hash -> icon). Private inherited fields are invisible through the
    /// derived type in reflection, so the base chain is walked one level at a time.
    /// </summary>
    private static Type _iconCacheOwner;
    private static FieldInfo _fileCacheField;
    private static FieldInfo _memoryCacheField;

    /// <summary>
    /// Keyed on the concrete type, and demands exactly one field of each shape.
    ///
    /// The cache is per-type: a FieldInfo resolved from one icon creator is meaningless against an
    /// instance of another, and GetValue would either throw or read the wrong object.
    ///
    /// The fields are identified by shape, so a second match of either shape is an error rather
    /// than an arbitrary pick.
    /// </summary>
    private static void ResolveIconCacheFields( Type concrete )
    {
      if( _iconCacheOwner == concrete )
        return;

      var fileFields = new List<FieldInfo>();
      var memoryFields = new List<FieldInfo>();

      for( var t = concrete; t != null && t != typeof( object ); t = t.BaseType )
      {
        foreach( var field in t.GetFields( AccessTools.all | BindingFlags.DeclaredOnly ) )
        {
          if( !field.FieldType.IsGenericType || field.FieldType.GetGenericTypeDefinition() != typeof( Dictionary<,> ) )
            continue;

          var args = field.FieldType.GetGenericArguments();
          if( args[0] != typeof( int ) )
            continue;

          ( args[1] == typeof( int ) ? fileFields : memoryFields ).Add( field );
        }
      }

      // Both resolved before either is committed, so a failure cannot leave one field from this
      // type sitting beside one from the last.
      var file = ExactlyOne( fileFields, "Dictionary<int,int> icon file-cache index", concrete );
      var memory = ExactlyOne( memoryFields, "Dictionary<int,TIcon> icon memory-cache index", concrete );

      _fileCacheField = file;
      _memoryCacheField = memory;
      _iconCacheOwner = concrete;
    }

    private static FieldInfo ExactlyOne( List<FieldInfo> found, string what, Type owner )
    {
      if( found.Count == 1 )
        return found[0];

      throw new InvalidOperationException(
          $"[COTI] expected exactly one {what} on {owner.FullName}, found {found.Count}" );
    }
#else
    internal static Type IconCreatorType => typeof( ItemIconCreator );

    internal static MethodBase GetItemIconMethod()
    {
      return AccessTools.Method( typeof( ItemIconCreator ), nameof( ItemIconCreator.GetItemIcon ) );
    }

    internal static MethodBase CreateItemAsyncMethod()
    {
      return AccessTools.Method( typeof( ObjectsFactory ), nameof( ObjectsFactory.CreateItemAsync ) );
    }

    internal static MethodBase AttachModsMethod()
    {
      return AccessTools.Method( typeof( ObjectsFactory ), nameof( ObjectsFactory.AttachMods ) );
    }

#if SPT50
    /// <summary>
    /// AttachMods' only caller. On EFT 1.2.0.47888 il2cpp inlined AttachMods' stub into it, so a detour on AttachMods
    /// never runs; this one does.
    /// </summary>
    internal static MethodBase AssembleModsMethod()
    {
      return AccessTools.Method( typeof( ObjectsFactory ), nameof( ObjectsFactory.AssembleMods ) );
    }

    /// <summary>
    /// The GameObject AssembleMods builds its ContainerCollectionView on, and so the one AttachMods searches for slot
    /// bones: the weapon hierarchy for a hands item, the item's own object otherwise. A goggle host never has a weapon
    /// hierarchy, and a weapon has no COTI slot, so the player half of the game's test is left out.
    /// </summary>
    internal static GameObject AssembleModsRoot( GameObject itemGameObject, Transform weaponHierarchy )
    {
      return weaponHierarchy != null ? weaponHierarchy.gameObject : itemGameObject;
    }
#endif

    internal static MethodBase InsertItemMethod()
    {
      // Nested type, so it cannot be named directly - AccessTools.Inner finds SlotView inside
      // ContainerCollectionView.
      var slotView = AccessTools.Inner( typeof( ContainerCollectionView ), "SlotView" );
      return AccessTools.Method( slotView, "InsertItem" );
    }
#endif

#if SPT40
    internal static (bool file, bool memory) RemoveFromIconCaches( object iconCreator, int hash )
    {
      ResolveIconCacheFields( iconCreator.GetType() );

      var file = RemoveFromDictionary( _fileCacheField, iconCreator, hash );
      var memory = RemoveFromDictionary( _memoryCacheField, iconCreator, hash );
      return ( file, memory );
    }

    private static bool RemoveFromDictionary( FieldInfo field, object owner, int hash )
    {
      var dict = field.GetValue( owner );
      if( dict == null )
        return false;

      var remove = AccessTools.Method( dict.GetType(), "Remove", new[] { typeof( int ) } );
      if( remove == null )
        throw new InvalidOperationException( $"[COTI] {dict.GetType()} has no Remove(int) method" );
      return (bool)remove.Invoke( dict, new object[] { hash } );
    }

    /// <summary>
    /// TemplateId is inherited from the unobfuscated Item base class, so it resolves by name.
    /// It is declared as MongoID, which boxes as itself rather than as a string. ToString() is
    /// what MongoID's implicit-to-string operator calls, so this matches the 4.1 branch's value,
    /// which gets that conversion at compile time.
    /// </summary>
    internal static string ContainerTemplateId( object containerCollection )
    {
      var prop = AccessTools.Property( containerCollection.GetType(), "TemplateId" );
      if( prop == null )
        throw new InvalidOperationException(
            $"[COTI] {containerCollection.GetType().FullName} has no TemplateId property" );

      // A null value is data and stays null; only a missing member is a defect. This accessor is on
      // the mount path, where a silent null makes the host lookup miss and the device mount at the
      // host's origin with no diagnostic.
      return prop.GetValue( containerCollection )?.ToString();
    }

    /// <summary>
    /// GameObject is a field on ContainerCollectionView, not a property, on both versions.
    /// </summary>
    internal static GameObject ViewGameObject( object collectionView )
    {
      var field = AccessTools.Field( collectionView.GetType(), "GameObject" );
      if( field == null )
        throw new InvalidOperationException(
            $"[COTI] {collectionView.GetType().FullName} has no GameObject field" );

      return field.GetValue( collectionView ) as GameObject;
    }

    /// <summary>
    /// Containers is a public property on ContainerCollection, same situation as TemplateId -
    /// the declaring type's name is wiped on 4.0 but the member itself keeps its source name.
    /// </summary>
    internal static IEnumerable Containers( object containerCollection )
    {
      var prop = AccessTools.Property( containerCollection.GetType(), "Containers" );
      if( prop == null )
        throw new InvalidOperationException(
            $"[COTI] {containerCollection.GetType().FullName} has no Containers property" );

      return prop.GetValue( containerCollection ) as IEnumerable;
    }

    /// <summary>
    /// IconsHash is a static game utility class (used by CotiIconCacheInvalidator's hash lookups)
    /// whose declaring type is PUA-named on 4.0. GetItemHash keeps its name.
    /// </summary>
    private static MethodBase _getItemHashMethod;

    /// <summary>
    /// Exposed as a zero-arg *Method() so EftResolveProbe covers it by its existing rule, rather
    /// than this resolution being reachable only from a raid.
    /// </summary>
    internal static MethodBase GetItemHashMethod()
    {
      return _getItemHashMethod ??
             ( _getItemHashMethod = AccessTools.Method( TypeDeclaring( "GetItemHash" ), "GetItemHash" ) );
    }

    internal static int GetItemHash( EFT.InventoryLogic.Item item )
    {
      return (int)GetItemHashMethod().Invoke( null, new object[] { item } );
    }

    /// <summary>
    /// TransformTools, like IconsHash, is a static game utility whose declaring type is PUA-named
    /// on 4.0. FindTransformRecursive keeps its name.
    /// </summary>
    private static MethodBase _findTransformRecursiveMethod;

    internal static MethodBase FindTransformRecursiveMethod()
    {
      return _findTransformRecursiveMethod ??
             ( _findTransformRecursiveMethod =
                 AccessTools.Method( TypeDeclaring( "FindTransformRecursive" ), "FindTransformRecursive" ) );
    }

    internal static Transform FindTransformRecursive( Transform root, string name, bool ignoreCase )
    {
      return (Transform)FindTransformRecursiveMethod().Invoke( null, new object[] { root, name, ignoreCase } );
    }

    /// <summary>
    /// ResourcesCache is PUA-obfuscated on 4.0 and found by the type declaring its one
    /// distinctively-named public method, RemoveFromCache. _storage is private on 4.0 (public on
    /// 4.1) and its name is wiped. It is the type's only static Dictionary&lt;string, object&gt;
    /// field, so it is found by that shape, as in ResolveIconCacheFields.
    /// </summary>
    private static Type ResourcesCacheType => TypeDeclaring( "RemoveFromCache" );

    private static FieldInfo _resourcesCacheStorageField;

    private static FieldInfo ResourcesCacheStorageField()
    {
      if( _resourcesCacheStorageField != null )
        return _resourcesCacheStorageField;

      var hit = ResourcesCacheType
                .GetFields( AccessTools.all )
                .Where( f => f.IsStatic && f.FieldType == typeof( Dictionary<string, object> ) )
                .ToList();

      if( hit.Count != 1 )
      {
        throw new InvalidOperationException(
            $"[COTI] expected exactly one static Dictionary<string,object> field on the resources cache type, found {hit.Count}" );
      }

      return _resourcesCacheStorageField = hit[0];
    }

    internal static void CacheSprite( string key, Sprite sprite )
    {
      var storage = (IDictionary)ResourcesCacheStorageField().GetValue( null );
      storage[key] = sprite;
    }

    /// <summary>
    /// NightVision keeps its name on 4.0, but CurrentColor becomes Color_0. It is the type's only
    /// property of type Color, so it is found by that shape. The public Color member is a field,
    /// so it cannot be confused with it (ApplyPhosphorTint reads that field for the base tint).
    /// </summary>
    private static PropertyInfo _nightVisionCurrentColorProperty;

    private static PropertyInfo NightVisionCurrentColorProperty()
    {
      if( _nightVisionCurrentColorProperty != null )
        return _nightVisionCurrentColorProperty;

      var hit = typeof( BSG.CameraEffects.NightVision )
                .GetProperties( AccessTools.all )
                .Where( p => p.PropertyType == typeof( Color ) && p.GetIndexParameters().Length == 0 )
                .ToList();

      if( hit.Count != 1 )
      {
        throw new InvalidOperationException(
            $"[COTI] expected exactly one Color-valued property on NightVision for CurrentColor, found {hit.Count}" );
      }

      return _nightVisionCurrentColorProperty = hit[0];
    }

    internal static Color NightVisionCurrentColor( BSG.CameraEffects.NightVision nightVision )
    {
      return (Color)NightVisionCurrentColorProperty().GetValue( nightVision );
    }

    /// <summary>
    /// ThermalVision's VolumetricLightRenderer field, which OnPreCull dereferences without a null
    /// check. Named _volumetricLightRenderer on 4.1 and volumetricLightRenderer_0 on 4.0, so it is
    /// found by type instead - it is the only field of that type on either build.
    /// </summary>
    private static CotiMemberAccess _volumetricLightRendererAccess;

    internal static CotiMemberAccess VolumetricLightRendererAccess()
    {
        return _volumetricLightRendererAccess ??= CotiMemberAccess.OfType(
            typeof( ThermalVision ), typeof( VolumetricLightRenderer ),
            "ThermalVision", declaredOnly: false );
    }

    private static MethodBase _toggleGogglesMethod;

    internal static MethodBase ToggleGogglesMethod()
    {
      if( _toggleGogglesMethod != null )
        return _toggleGogglesMethod;

      // Renamed to method_15 on 4.0 but still public, so do not filter on visibility. Matched as the
      // only parameterless, void, instance method declared on Player whose body has a
      // TogglableComponent local - the headwear component the toggle flips.
      var hits = typeof( EFT.Player )
                 .GetMethods( AccessTools.all | BindingFlags.DeclaredOnly )
                 .Where( m => !m.IsStatic
                           && m.GetParameters().Length == 0
                           && m.ReturnType == typeof( void ) )
                 .Where( m => m.GetMethodBody()?.LocalVariables
                     .Any( v => v.LocalType == typeof( EFT.InventoryLogic.TogglableComponent ) ) == true )
                 .ToList();

      // Exactly one match is required. This patch suppresses the original method, so binding the
      // wrong one leaves goggles that ignore their keybind, with nothing logged.
      if( hits.Count == 1 )
        return _toggleGogglesMethod = hits[0];

      if( hits.Count == 0 )
      {
        throw new InvalidOperationException(
            "[COTI] no parameterless Player method declares a TogglableComponent local (goggle toggle not found)" );
      }

      throw new InvalidOperationException(
          $"[COTI] {hits.Count} parameterless Player methods declare a TogglableComponent local " +
          $"({string.Join( ", ", hits.Select( m => m.Name ).ToArray() )}) - cannot tell which is the goggle toggle" );
    }
    /// <summary>
    /// The camera manager, which owns the optic camera manager. Renamed to CameraClass on 4.0, so it
    /// is found by the one type declaring the OpticCameraManager property, which is unique on 4.0.
    /// On 4.1 three types carry a member of that name, so the 4.1 branch names the type directly.
    ///
    /// TypeDeclaring searches methods, hence the getter: a property emits get_OpticCameraManager on
    /// its own declaring type.
    /// </summary>
    internal static Type CameraManagerType => TypeDeclaring( "get_OpticCameraManager" );

    /// <summary>
    /// The optic camera manager itself. It has a numbered GClass name on 4.0, which this class never
    /// writes in source, so it is found by CurrentOpticSight's getter, unique on 4.0.
    ///
    /// Its members keep their source names on both builds: Camera, CurrentOpticSight, OnOpticEnabled,
    /// OnOpticDisabled. IsAnyOpticCameraRendering becomes Boolean_0, but it is not needed: the game
    /// defines it as CurrentOpticSight != null. EFT.CameraControl.OpticSight keeps its name and field
    /// layout on both builds, so it is named directly below.
    /// </summary>
    internal static Type OpticCameraManagerType => TypeDeclaring( "get_CurrentOpticSight" );

    /// <summary>
    /// Memoised per owning type and name. TryGetOptic runs on a render path, and AccessTools.Property
    /// is a fresh GetProperty call every time.
    /// </summary>
    private static readonly Dictionary<string, PropertyInfo> OpticProperties = new Dictionary<string, PropertyInfo>();

    private static PropertyInfo RequireProperty( Type owner, string name )
    {
      var key = owner.FullName + "." + name;

      PropertyInfo cached;
      if( OpticProperties.TryGetValue( key, out cached ) )
        return cached;

      var found = AccessTools.Property( owner, name );
      if( found == null )
        throw new InvalidOperationException( $"[COTI] {owner.FullName} has no {name} property" );

      return OpticProperties[key] = found;
    }

    internal static PropertyInfo CameraManagerExistProperty()
    {
      return RequireProperty( CameraManagerType, "Exist" );
    }

    internal static PropertyInfo CameraManagerInstanceProperty()
    {
      return RequireProperty( CameraManagerType, "Instance" );
    }

    internal static PropertyInfo OpticCameraManagerProperty()
    {
#if SPT50
      // 1.3.5 declares OpticCameraManager on the ICameraManager interface, implemented by the Mono or RenderStack manager.
      return RequireProperty( typeof( EFT.CameraControl.ICameraManager ), "OpticCameraManager" );
#else
      return RequireProperty( CameraManagerType, "OpticCameraManager" );
#endif
    }

    internal static PropertyInfo OpticCameraProperty()
    {
      return RequireProperty( OpticCameraManagerType, "Camera" );
    }

    internal static PropertyInfo CurrentOpticSightProperty()
    {
      return RequireProperty( OpticCameraManagerType, "CurrentOpticSight" );
    }

    internal static bool TryGetOptic( out Camera camera, out OpticSight sight )
    {
      camera = null;
      sight = null;

      if( !(bool)CameraManagerExistProperty().GetValue( null ) )
        return false;

      var optic = OpticCameraManagerProperty().GetValue( CameraManagerInstanceProperty().GetValue( null ) );
      if( optic == null )
        return false;

      sight = CurrentOpticSightProperty().GetValue( optic ) as OpticSight;
      camera = OpticCameraProperty().GetValue( optic ) as Camera;
      return sight != null && camera != null;
    }
#else
    /// <summary>
    /// Drops a hash from both icon caches and deletes its old PNG. The game saves a re-render under a new file id and
    /// never deletes the file the index pointed at, so without the delete every invalidation leaves one orphan behind.
    /// A file still open (a load in flight) is left for the game.
    /// </summary>
    internal static (bool file, bool memory) RemoveFromIconCaches( object iconCreator, int hash )
    {
      var creator = (ItemIconCreator)iconCreator;
      var hadPng = creator.TryGetIconPath( hash, out var png );
      var file = creator._fileCacheIndex.Remove( hash );
      if( hadPng )
      {
        try
        {
          System.IO.File.Delete( png );
        }
        catch( System.IO.IOException ) { }
        catch( UnauthorizedAccessException ) { }
      }
      return ( file, creator._memoryCacheIndex.Remove( hash ) );
    }

    internal static string ContainerTemplateId( object containerCollection )
    {
      return ( (ContainerCollection)containerCollection ).TemplateId;
    }

    internal static GameObject ViewGameObject( object collectionView )
    {
      var view = (ContainerCollectionView)collectionView;
      return view.GameObject;
    }

#if SPT50
    /// <summary>
    /// il2cpp hands back Il2CppSystem.Collections.Generic.IEnumerable, which is unrelated to the
    /// BCL interface of the same name. foreach works over it, but it cannot BE one, so it is
    /// copied into a plain list and the caller stays identical on every build.
    /// </summary>
    internal static IEnumerable Containers( object containerCollection )
    {
      var containers = ( (ContainerCollection)containerCollection ).Containers;
      var materialised = new List<IContainer>();
      if( containers == null )
        return materialised;

      foreach( var container in containers )
      {
        if( container != null )
          materialised.Add( container );
      }

      return materialised;
    }
#else
    internal static IEnumerable Containers( object containerCollection )
    {
      return ( (ContainerCollection)containerCollection ).Containers;
    }
#endif

    // Bound at compile time here, so these exist only to keep the probe's resolver list the same
    // shape on both builds - a resolver covered on 4.0 and invisible on 4.1 is how a coverage gap
    // hides.
    internal static MethodBase GetItemHashMethod()
    {
      return AccessTools.Method( typeof( IconsHash ), nameof( IconsHash.GetItemHash ) );
    }

    internal static MethodBase FindTransformRecursiveMethod()
    {
      return AccessTools.Method( typeof( TransformTools ), nameof( TransformTools.FindTransformRecursive ) );
    }

    internal static int GetItemHash( EFT.InventoryLogic.Item item )
    {
      return IconsHash.GetItemHash( item );
    }

    internal static Transform FindTransformRecursive( Transform root, string name, bool ignoreCase )
    {
      return TransformTools.FindTransformRecursive( root, name, ignoreCase );
    }

    internal static void CacheSprite( string key, Sprite sprite )
    {
      ResourcesCache._storage[key] = sprite;
    }

    internal static Color NightVisionCurrentColor( BSG.CameraEffects.NightVision nightVision )
    {
      return nightVision.CurrentColor;
    }

    internal static MethodBase ToggleGogglesMethod()
    {
      return AccessTools.Method( typeof( EFT.Player ), nameof( EFT.Player.ToggleGoggles ) );
    }

    internal static CotiMemberAccess VolumetricLightRendererAccess()
    {
      return CotiMemberAccess.Named(
          typeof( ThermalVision ), "_volumetricLightRenderer", "ThermalVision" );
    }
    internal static Type CameraManagerType => typeof( CameraManager );
#if SPT50
    // 1.3.5 serves both managers through interfaces, each backed by a Mono or a RenderStack class.
    internal static Type OpticCameraManagerType => typeof( IOpticCameraManager );
#else
    internal static Type OpticCameraManagerType => typeof( OpticCameraManager );
#endif

    // Bound at compile time here, so these exist only to keep the probe's resolver list the same
    // shape on both builds - see the note on GetItemHashMethod above.
    internal static PropertyInfo CameraManagerExistProperty()
    {
      return AccessTools.Property( typeof( CameraManager ), nameof( CameraManager.Exist ) );
    }

    internal static PropertyInfo CameraManagerInstanceProperty()
    {
      return AccessTools.Property( typeof( CameraManager ), nameof( CameraManager.Instance ) );
    }

    internal static PropertyInfo OpticCameraManagerProperty()
    {
#if SPT50
      return AccessTools.Property( typeof( ICameraManager ), nameof( ICameraManager.OpticCameraManager ) );
#else
      return AccessTools.Property( typeof( CameraManager ), nameof( CameraManager.OpticCameraManager ) );
#endif
    }

    internal static PropertyInfo OpticCameraProperty()
    {
      return AccessTools.Property( OpticCameraManagerType, "Camera" );
    }

    internal static PropertyInfo CurrentOpticSightProperty()
    {
      return AccessTools.Property( OpticCameraManagerType, "CurrentOpticSight" );
    }

    // EFT 1.3.5 strips every engine method the game never calls, and the interop's rebuilt copies throw "ICall ... was
    // not resolved" (Il2CppLint IL014). These route the ones COTI needs to a member the game ships, or skip them.

    /// <summary>Sets a material's RenderType override. 1.3.5 strips it: false, the material keeps its shader's own tag.</summary>
    internal static bool SetRenderType( Material material, string tag )
    {
#if SPT50
      return false;
#else
      material.SetOverrideTag( "RenderType", tag );
      return true;
#endif
    }

    /// <summary>Whether a renderer's per-material property blocks can be read (1.3.5 strips it and isEmpty).</summary>
#if SPT50
    internal const bool PerMaterialBlocks = false;
#else
    internal const bool PerMaterialBlocks = true;
#endif

    /// <summary>Whether Font's glyph calls exist (1.3.5 strips RequestCharactersInTexture and GetCharacterInfo).</summary>
#if SPT50
    internal const bool FontGlyphs = false;
#else
    internal const bool FontGlyphs = true;
#endif

    internal static AssetBundle LoadBundle( string path )
    {
#if SPT50
      return AssetBundle.LoadFromFileAsync( path ).assetBundle;
#else
      return AssetBundle.LoadFromFile( path );
#endif
    }

    internal static void RemoveAllCommandBuffers( Camera camera )
    {
#if SPT50
      foreach( UnityEngine.Rendering.CameraEvent e in Enum.GetValues( typeof( UnityEngine.Rendering.CameraEvent ) ) )
        camera.RemoveCommandBuffers( e );
#else
      camera.RemoveAllCommandBuffers();
#endif
    }

    /// <summary>A renderer's mesh-space box; 1.3.5 strips Renderer.localBounds, so 5.0 reads the mesh's or the skin's.</summary>
    internal static Bounds LocalBounds( Renderer renderer )
    {
#if SPT50
      // localBounds on a skin is Renderer's stripped getter too.
      if( renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null )
        return skin.sharedMesh.bounds;
      var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
      return mesh != null ? mesh.bounds : new Bounds( renderer.transform.InverseTransformPoint( renderer.bounds.center ), Vector3.zero );
#else
      return renderer.localBounds;
#endif
    }

    internal static void CopyCullSpherical( Camera to, Camera from )
    {
#if !SPT50
      to.layerCullSpherical = from.layerCullSpherical;
#endif
    }

    internal static Texture TerrainHoles( TerrainData data )
    {
#if SPT50
      return null;
#else
      return data.holesTexture;
#endif
    }

    /// <summary>
    /// A submesh's mesh-space box. The 1.3.5 player strips Mesh.GetSubMesh's native call, which the game never makes,
    /// so 5.0 takes the whole mesh's box: coarser, so a red dot window may be judged to cover a lens it only sits near.
    /// </summary>
    internal static Bounds SubMeshBounds( Mesh mesh, int index )
    {
#if SPT50
      return mesh.bounds;
#else
      return mesh.GetSubMesh( index ).bounds;
#endif
    }

    /// <summary>A collimator's lens renderer: a property on 1.3.5, the serialized field before.</summary>
    internal static Renderer CollimatorLens( CollimatorSight sight )
    {
#if SPT50
      return sight.Renderer;
#else
      return sight.CollimatorMeshRenderer;
#endif
    }

    internal static bool TryGetOptic( out Camera camera, out OpticSight sight )
    {
      camera = null;
      sight = null;

      // Check Exist first. Instance is `instance ?? (instance = new CameraManager())` on both builds,
      // so reading it outside a raid constructs a manager rather than reporting that there is none.
      if( !CameraManager.Exist )
        return false;

      var optic = CameraManager.Instance.OpticCameraManager;
      if( optic == null )
        return false;

      sight = optic.CurrentOpticSight;
      camera = optic.Camera;
      return sight != null && camera != null;
    }
#endif

    // ---- Inspect window (ItemSpecificationPanel) --------------------------------------------
    //
    // Every type and field this section touches keeps its source name on 4.0. Only two method
    // names are wiped (CreateContextButton and BindButton, both on InteractionButtonsContainer),
    // so plain typeof and AccessTools.Field are enough and only those two methods need a lookup.

    internal static Type ItemSpecificationPanelType => typeof( EFT.UI.ItemSpecificationPanel );

    internal static MethodBase ItemSpecificationPanelShowMethod()
    {
      // The only Show overload declared directly on the class on either build, so no parameter
      // list is needed to disambiguate.
      return AccessTools.Method( ItemSpecificationPanelType, "Show" );
    }

    internal static CotiMemberAccess InteractionButtonsContainerAccess()
    {
      return CotiMemberAccess.Named(
          ItemSpecificationPanelType, "_interactionButtonsContainer", "ItemSpecificationPanel" );
    }

    /// <summary>
    /// The inspected item. Named _item on 4.1 and item_0 on 4.0, so resolved by shape rather than
    /// by name: the one member of type EFT.InventoryLogic.Item declared directly on the class. The
    /// nested FakeSlot helper carries a same-typed member, but DeclaredOnly never sees it.
    /// </summary>
    private static CotiMemberAccess _inspectedItemAccess;

    internal static CotiMemberAccess InspectedItemAccess()
    {
      return _inspectedItemAccess ??= CotiMemberAccess.OfType(
          ItemSpecificationPanelType, typeof( EFT.InventoryLogic.Item ),
          "ItemSpecificationPanel", declaredOnly: true );
    }

    internal static CotiMemberAccess ButtonTemplateAccess()
    {
      return CotiMemberAccess.Named(
          typeof( EFT.UI.InteractionButtonsContainer ), "_buttonTemplate", "InteractionButtonsContainer" );
    }

    internal static CotiMemberAccess ButtonsContainerAccess()
    {
      return CotiMemberAccess.Named(
          typeof( EFT.UI.InteractionButtonsContainer ), "_buttonsContainer", "InteractionButtonsContainer" );
    }

#if SPT40
    /// <summary>
    /// InteractionButtonsContainer's button-clone method is renamed to method_1 on 4.0, but its
    /// parameter names survive, as with AttachModsMethod above.
    /// </summary>
    private static readonly string[] CreateContextButtonParams =
        { "key", "caption", "template", "container", "sprite", "onButtonClicked", "onMouseHover", "subMenu", "autoClose" };

    /// <summary>
    /// Memoised: AddButton calls this every time the inspect window opens or redraws, and the
    /// lookup scans every InteractionButtonsContainer method.
    /// </summary>
    private static MethodBase _createContextButtonMethod;

    internal static MethodBase CreateContextButtonMethod()
    {
      if( _createContextButtonMethod != null )
        return _createContextButtonMethod;

      var hits = typeof( EFT.UI.InteractionButtonsContainer )
                 .GetMethods( AccessTools.all )
                 .Where( m =>
                 {
                   var p = m.GetParameters();
                   return p.Length == CreateContextButtonParams.Length
                       && p.Select( x => x.Name ).SequenceEqual( CreateContextButtonParams );
                 } )
                 .ToList();

      if( hits.Count != 1 )
      {
        throw new InvalidOperationException(
            $"[COTI] expected exactly one method on InteractionButtonsContainer matching the CreateContextButton parameter shape, found {hits.Count}" );
      }

      return _createContextButtonMethod = hits[0];
    }

    /// <summary>
    /// BindButton is renamed to method_5 on 4.0, but keeps its single parameter's name, "button",
    /// of type SimpleContextMenuButton. Memoised for the same reason as CreateContextButtonMethod.
    /// </summary>
    private static MethodBase _bindButtonMethod;

    internal static MethodBase BindButtonMethod()
    {
      if( _bindButtonMethod != null )
        return _bindButtonMethod;

      var hits = typeof( EFT.UI.InteractionButtonsContainer )
                 .GetMethods( AccessTools.all )
                 .Where( m =>
                 {
                   var p = m.GetParameters();
                   return p.Length == 1
                       && p[0].Name == "button"
                       && p[0].ParameterType == typeof( EFT.UI.SimpleContextMenuButton );
                 } )
                 .ToList();

      if( hits.Count != 1 )
      {
        throw new InvalidOperationException(
            $"[COTI] expected exactly one method on InteractionButtonsContainer matching the BindButton parameter shape, found {hits.Count}" );
      }

      return _bindButtonMethod = hits[0];
    }
#else
    internal static MethodBase CreateContextButtonMethod()
    {
      // CreateContextButton is overloaded (a generic <T> form also exists), so the explicit
      // parameter list picks the non-generic one.
      return AccessTools.Method( typeof( EFT.UI.InteractionButtonsContainer ), "CreateContextButton",
          new[]
          {
              typeof( string ), typeof( string ), typeof( EFT.UI.SimpleContextMenuButton ), typeof( RectTransform ),
              typeof( Sprite ), typeof( GameAction ), typeof( GameAction ), typeof( bool ), typeof( bool ),
          } );
    }

    /// <summary>
    /// A callback in the delegate type the game's methods declare: System.Action on Mono,
    /// Il2CppSystem.Action under il2cpp, which no managed delegate converts to implicitly.
    /// </summary>
    internal static GameAction ToGameAction( Action action )
    {
#if SPT50
      return Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<GameAction>( action );
#else
      return action;
#endif
    }

    internal static MethodBase BindButtonMethod()
    {
      return AccessTools.Method( typeof( EFT.UI.InteractionButtonsContainer ), "BindButton" );
    }
#endif
  }
}
