using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
#if SPT50
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Coti.Client.Patches
{
  /// <summary>
  /// BetterTacticalDevicesHandling (BTDH) lists every light on the gun in its wheel. A click builds the weapon's light
  /// states from FirearmHandsInputTranslator.GetCurrentLightStates, swaps in the clicked device's new state and hands the
  /// result to DeviceWheel.ApplyWeapon. COTI removes its riser and scope rings from GetCurrentLightStates so the
  /// flashlight keys leave them alone (RiserTacticalKeysPatch), which leaves BTDH nothing to switch. BtdhCompatPatch
  /// catches ApplyWeapon and, when the clicked device is one of COTI's, runs COTI's own power sequence instead.
  /// BTDH itself is not changed; this only attaches to it at run time.
  ///
  /// BTDH's own tactical key reads the same filtered list, so it leaves COTI's devices alone as well. The goggle-mounted
  /// ECOTI is not a LightComponent and is not in the wheel. Checked on BTDH 1.3.1 (SPT 4.1) and 2.0.0 (SPT 5.0).
  /// </summary>
  internal static class BtdhCompat
  {
    /// <summary>True when a BTDH type is loaded. Needs no assembly reference.</summary>
    internal static bool IsPresent()
    {
      // BTDH 1.3.1 keeps its plugin class in the .Client namespace; the bare name is the earlier layout.
      return AccessTools.TypeByName( "BetterTacticalDevicesHandling.Client.Plugin" ) != null
             || AccessTools.TypeByName( "BetterTacticalDevicesHandling.Plugin" ) != null;
    }
  }

  public class BtdhCompatPatch : ModulePatch
  {
    internal static MethodBase Target()
    {
      var wheel = AccessTools.TypeByName( "BetterTacticalDevicesHandling.Client.Wheel.DeviceWheel" );
      return wheel == null ? null : AccessTools.Method( wheel, "ApplyWeapon" );
    }

#if SPT50
    // BTDH 2 passes its own internal struct, so its id is read by name.
    private static string DeviceId( object target ) => (string)AccessTools.Property( target.GetType(), "Id" ).GetValue( target );
#else
    private static string DeviceId( object target ) => ( (LightsState)target ).Id;
#endif

    protected override MethodBase GetTargetMethod() => Target();

    // The argument is the clicked device's new state; its Id is the item's id.
    [PatchPrefix]
    private static bool Prefix( object __0 )
    {
      try
      {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        if( !RiserLights.IsRiser( world?.MainPlayer?.HandsController?.Item, DeviceId( __0 ) ) )
          return true;

        ThermalRiserState.RequestToggle();
        return false;   // handled: BTDH would apply the state to a light list COTI has already taken the device out of
      }
      catch( Exception ex )
      {
        Plugin.Log?.LogError( $"[COTI] BtdhCompatPatch failed: {ex}" );
        return true;
      }
    }
  }
}
