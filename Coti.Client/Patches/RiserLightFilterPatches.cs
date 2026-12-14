using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Coti.Shared;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
#if SPT50
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Coti.Client.Patches
{
  /// <summary>
  /// The thermal riser is a tactical device so its LED rides the game's light-state sync, but only the COTI
  /// power key may switch it. These patches keep it out of T, Ctrl+T and the hold-mode release.
  /// </summary>
  internal static class RiserLights
  {
    internal static bool IsRiser( Item weapon, string lightItemId )
    {
      if( weapon == null )
        return false;

      foreach( var item in weapon.GetAllItems() )
      {
        if( item.Id == lightItemId )
          return ThermalRiserState.IsRiser( item.TemplateId );
      }

      return false;
    }

    internal static LightsState[] WithoutRiser( Item weapon, LightsState[] states )
    {
      if( states == null || states.Length == 0 )
        return states;

      return states.Where( s => !IsRiser( weapon, s.Id ) ).ToArray();
    }

    internal static bool OtherLightOn( Item weapon )
    {
      if( weapon == null )
        return false;

      foreach( var item in weapon.GetAllItems() )
      {
        var light = item.GetItemComponent<LightComponent>();
        if( light != null && light.IsActive && !ThermalRiserState.IsRiser( item.TemplateId ) )
          return true;
      }

      return false;
    }
  }

  /// <summary>
  /// T, Ctrl+T and the release-tactical command all read the weapon's lights from GetCurrentLightStates, so
  /// dropping the riser there covers all three.
  /// </summary>
  public class RiserTacticalKeysPatch : ModulePatch
  {
    protected override MethodBase GetTargetMethod()
    {
      return AccessTools.Method( typeof( FirearmHandsInputTranslator ), "GetCurrentLightStates" );
    }

    // il2cpp hands the array back as its own type, so the 5.0 postfix filters a managed copy and wraps it again.
#if SPT50
    [PatchPostfix]
    private static void Postfix( FirearmHandsInputTranslator __instance, ref Il2CppReferenceArray<LightsState> __result )
    {
      var states = __result;
      CotiPatchGuard.Run( "RiserTacticalKeysPatch", () =>
      {
        if( states != null )
          states = RiserLights.WithoutRiser( __instance._controller?.Item, states.ToArray() );
      } );
      __result = states;
    }
#else
    [PatchPostfix]
    private static void Postfix( FirearmHandsInputTranslator __instance, ref LightsState[] __result )
    {
      var states = __result;
      CotiPatchGuard.Run( "RiserTacticalKeysPatch", () => states = RiserLights.WithoutRiser( __instance._controller?.Item, states ) );
      __result = states;
    }
#endif
  }

  /// <summary>
  /// GamePlayerOwner.ReleaseTactical builds its own array of every light and switches them all off. It runs
  /// on a hold-mode key release, a weapon swap, focus loss and quitting. It is skipped when the riser is the
  /// only light on, since it would otherwise play the switch sound for nothing; else the call is marked so
  /// RiserReleaseFilterPatch can strip the riser from the SetLightsState it makes.
  /// </summary>
  public class RiserReleaseAllPatch : ModulePatch
  {
    [ThreadStatic]
    internal static bool Releasing;

#if SPT50
    // The interop exposes the private field as a property; Harmony's FieldRefAccess finds no field.
    private static IFirearmHandsController Hands( GamePlayerOwner owner ) => owner._firearmHandsController;
#else
    private static readonly AccessTools.FieldRef<GamePlayerOwner, IFirearmHandsController> Hands =
      AccessTools.FieldRefAccess<GamePlayerOwner, IFirearmHandsController>( "_firearmHandsController" );
#endif

    protected override MethodBase GetTargetMethod()
    {
      return AccessTools.Method( typeof( GamePlayerOwner ), nameof( GamePlayerOwner.ReleaseTactical ) );
    }

    [PatchPrefix]
    private static bool Prefix( GamePlayerOwner __instance )
    {
      var run = true;
      CotiPatchGuard.Run( "RiserReleaseAllPatch", () => run = RiserLights.OtherLightOn( Hands( __instance )?.Item ) );
      Releasing = run;
      return run;
    }

    [PatchFinalizer]
    private static void Finalizer() => Releasing = false;
  }

  /// <summary>
  /// Strips the riser from SetLightsState while ReleaseTactical runs. Fika's controller overrides the method
  /// and sends its packet before calling the base, so its override is patched as well, or peers would see
  /// the riser switch off while the local player's stays on.
  /// </summary>
  public class RiserReleaseFilterPatch : ModulePatch
  {
    internal const string FikaControllerType = "Fika.Core.Main.ClientClasses.HandsControllers.FikaClientFirearmController";

    private readonly Type _controller;

    public RiserReleaseFilterPatch( Type controller )
    {
      _controller = controller;
    }

    protected override MethodBase GetTargetMethod()
    {
#if SPT50
      return AccessTools.DeclaredMethod( _controller, "SetLightsState", new[] { typeof( Il2CppReferenceArray<LightsState> ), typeof( bool ), typeof( bool ) } );
#else
      return AccessTools.DeclaredMethod( _controller, "SetLightsState", new[] { typeof( LightsState[] ), typeof( bool ), typeof( bool ) } );
#endif
    }

#if SPT50
    [PatchPrefix]
    private static void Prefix( Player.FirearmController __instance, ref Il2CppReferenceArray<LightsState> lightsStates )
    {
      if( !RiserReleaseAllPatch.Releasing || lightsStates == null )
        return;

      var states = lightsStates;
      CotiPatchGuard.Run( "RiserReleaseFilterPatch", () => states = RiserLights.WithoutRiser( __instance.Item, states.ToArray() ) );
      lightsStates = states;
    }
#else
    [PatchPrefix]
    private static void Prefix( Player.FirearmController __instance, ref LightsState[] lightsStates )
    {
      if( !RiserReleaseAllPatch.Releasing )
        return;

      var states = lightsStates;
      CotiPatchGuard.Run( "RiserReleaseFilterPatch", () => states = RiserLights.WithoutRiser( __instance.Item, states ) );
      lightsStates = states;
    }
#endif
  }

  /// <summary>
  /// A weapon leaving the hands, by holster, swap or drop, goes through its controller's Drop. A riser shutting down on
  /// it ends its shutdown there and goes dark (ThermalRiserState.LeavingHands), while the controller still holds it, so the
  /// LED never stays lit on a weapon nobody holds. Fika's client controller does not override Drop.
  /// </summary>
  public class RiserDropPatch : ModulePatch
  {
    protected override MethodBase GetTargetMethod()
    {
      return AccessTools.DeclaredMethod( typeof( Player.FirearmController ), nameof( Player.FirearmController.Drop ),
#if SPT50
          new[] { typeof( float ), typeof( Il2CppSystem.Action ), typeof( bool ), typeof( Item ) } );
#else
          new[] { typeof( float ), typeof( Action ), typeof( bool ), typeof( Item ) } );
#endif
    }

    [PatchPrefix]
    private static void Prefix( Player.FirearmController __instance )
    {
      CotiPatchGuard.Run( "RiserDropPatch", () => ThermalRiserState.LeavingHands( __instance ) );
    }
  }

  /// <summary>
  /// TacticalComboVisualController collects every mode_ node, Light and LaserBeam below it. On the riser that
  /// would take in a sight's own, so those under the riser's mod_scope are dropped.
  ///
  /// Init normally runs in Awake, before a sight is attached, so this mostly finds nothing to drop; a sight
  /// attached after Init is not filtered.
  /// </summary>
  public class RiserComboInitPatch : ModulePatch
  {
#if !SPT50
    private static readonly AccessTools.FieldRef<TacticalComboVisualController, List<Transform>> Beams =
      AccessTools.FieldRefAccess<TacticalComboVisualController, List<Transform>>( "_ligthbeamsTransforms" );
    private static readonly AccessTools.FieldRef<TacticalComboVisualController, Transform> Disabled =
      AccessTools.FieldRefAccess<TacticalComboVisualController, Transform>( "_disabledTransform" );
    private static readonly AccessTools.FieldRef<TacticalComboVisualController, Light[]> Lights =
      AccessTools.FieldRefAccess<TacticalComboVisualController, Light[]>( "_lights" );
    private static readonly AccessTools.FieldRef<TacticalComboVisualController, LaserBeam[]> Lasers =
      AccessTools.FieldRefAccess<TacticalComboVisualController, LaserBeam[]>( "_laserBeams" );
#endif

    protected override MethodBase GetTargetMethod()
    {
      return AccessTools.Method( typeof( TacticalComboVisualController ), nameof( TacticalComboVisualController.Init ) );
    }

    [PatchPostfix]
    private static void Postfix( TacticalComboVisualController __instance )
    {
      CotiPatchGuard.Run( "RiserComboInitPatch", () => DropSightParts( __instance ) );
    }

    private static void DropSightParts( TacticalComboVisualController combo )
    {
      var scopes = ScopeNodes( combo.transform );
      if( scopes.Count == 0 )
        return;

      bool Under( Transform t ) => t != null && scopes.Any( t.IsChildOf );
      bool UnderScope( Component c ) => c != null && Under( c.transform );

#if SPT50
      // The interop exposes these private fields as properties.
      var beams = combo._ligthbeamsTransforms;
      if( beams != null )
        for( var i = beams.Count - 1; i >= 0; i-- )
          if( Under( beams[i] ) )
            beams.RemoveAt( i );
      if( combo._lights != null )
        combo._lights = combo._lights.Where( l => !UnderScope( l ) ).ToArray();
      if( combo._laserBeams != null )
        combo._laserBeams = combo._laserBeams.Where( l => !UnderScope( l ) ).ToArray();

      if( Under( combo._disabledTransform ) )
        combo._disabledTransform = OwnDisabledNode( combo.transform, Under );
#else
      Beams( combo ).RemoveAll( Under );
      Lights( combo ) = Lights( combo )?.Where( l => !UnderScope( l ) ).ToArray();
      Lasers( combo ) = Lasers( combo )?.Where( l => !UnderScope( l ) ).ToArray();

      if( Under( Disabled( combo ) ) )
        Disabled( combo ) = OwnDisabledNode( combo.transform, Under );
#endif
    }

    /// <summary>The device's sight slots: the riser has mod_scope, a scope ring mod_scope or mod_scope_000 and on.</summary>
    private static List<Transform> ScopeNodes( Transform root )
    {
      var slots = new List<Transform>();
      foreach( var node in root.GetComponentsInChildren<Transform>( includeInactive: true ) )
      {
        if( !CotiIds.IsThermalMeshName( node.name ) || node.parent == null )
          continue;
        for( var i = 0; i < node.parent.childCount; i++ )
        {
          var sibling = node.parent.GetChild( i );
          if( sibling.name.StartsWith( "mod_scope" ) )
            slots.Add( sibling );
        }
        break;
      }

      return slots;
    }

    private static Transform OwnDisabledNode( Transform root, System.Func<Transform, bool> underScope )
    {
      foreach( var node in root.GetComponentsInChildren<Transform>( includeInactive: true ) )
      {
        if( node.name == TacticalComboVisualController.DISABLED_TRANSFORM_NAME && !underScope( node ) )
          return node;
      }

      return null;
    }
  }
}
