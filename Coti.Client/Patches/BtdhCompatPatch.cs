using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
#if SPT41 || SPT40
using SPT.Reflection.Patching;
#endif

namespace Coti.Client.Patches
{
#if SPT41 || SPT40
  /// <summary>
  /// BetterTacticalDevicesHandling (BTDH) lists every light on the gun in its wheel. A click builds the weapon's light
  /// states from FirearmHandsInputTranslator.GetCurrentLightStates, swaps in the clicked device's new state and hands the
  /// result to DeviceWheel.ApplyWeapon. COTI removes its riser and scope rings from GetCurrentLightStates so the
  /// flashlight keys leave them alone (RiserTacticalKeysPatch), which leaves BTDH nothing to switch. BtdhCompatPatch
  /// catches ApplyWeapon and, when the clicked device is one of COTI's, runs COTI's own power sequence instead.
  /// BTDH itself is not changed; this only attaches to it at run time.
  ///
  /// BTDH's own tactical key reads the same filtered list, so it leaves COTI's devices alone as well. The goggle-mounted
  /// ECOTI is not a LightComponent and is not in the wheel. BTDH is 4.1 only, so this compiles only there.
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

  /// <summary>BTDH compatibility patch for SPT 4.1 (4.0 also compiles but BTDH is 4.1 only).</summary>
  public class BtdhCompatPatch : ModulePatch
  {
    internal static MethodBase Target()
    {
      var wheel = AccessTools.TypeByName( "BetterTacticalDevicesHandling.Client.Wheel.DeviceWheel" );
      return wheel == null ? null : AccessTools.Method( wheel, "ApplyWeapon", new[] { typeof( LightsState ) } );
    }

    protected override MethodBase GetTargetMethod() => Target();

    // target is the clicked device's new state; its Id is the item's id.
    [PatchPrefix]
    private static bool Prefix( LightsState target )
    {
      try
      {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        if( !RiserLights.IsRiser( world?.MainPlayer?.HandsController?.Item, target.Id ) )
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
#endif
}
