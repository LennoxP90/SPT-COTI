using System;
using System.Reflection;
using Comfort.Common;
using Coti.Shared;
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
  /// BetterTacticalDevicesHandling (BTDH) hooks the same input path COTI does to build its
  /// tactical-device wheel. When both are present BTDH shows the thermal riser (and scope rings)
  /// in its wheel but cannot toggle them — COTI's filter on GetCurrentLightStates removes the
  /// riser from the light list, so BTDH's toggle has nothing to act on.
  ///
  /// BTDH is 4.1-only and will not be ported to 5.0. This patch only compiles on 4.1.
  ///
  /// This patch detects BTDH at runtime via its GUID. When BTDH is present it hooks
  /// TranslateCommand on FirearmHandsInputTranslator, intercepts ToggleTacticalDevice for a COTI
  /// riser before BTDH sees it, and routes the press through COTI's power sequence instead.
  ///
  /// The goggle-mounted ECOTI (the clip-on thermal) is not a LightComponent and does not appear
  /// in BTDH's wheel at all — only the riser and scope rings need command routing here.
  /// </summary>
  internal static class BtdhCompat
  {
    internal const string Guid = "com.dmnv.bettertacticaldeviceshandling";
    internal static bool Enabled;

    /// <summary>Set by the plugin when BTDH is detected at runtime.</summary>
    internal static void SetEnabled( bool value ) => Enabled = value;

    /// <summary>True when a BTDH type is loaded. Safe without assembly reference.</summary>
    internal static bool IsPresent()
    {
      if( Enabled )
        return true;

      // BTDH 1.3.1 keeps its plugin class in the .Client namespace; the bare name is the earlier layout.
      var t = AccessTools.TypeByName( "BetterTacticalDevicesHandling.Client.Plugin" )
              ?? AccessTools.TypeByName( "BetterTacticalDevicesHandling.Plugin" );
      if( t != null )
      {
        Enabled = true;
        return true;
      }

      return false;
    }
  }

  /// <summary>BTDH compatibility patch for SPT 4.1 (4.0 also compiles but BTDH is 4.1 only).</summary>
  public class BtdhCompatPatch : ModulePatch
  {
    internal static MethodBase Target()
    {
      var type = AccessTools.TypeByName( "EFT.FirearmHandsInputTranslator" );
      if( type == null )
        return null;

      return AccessTools.Method( type, "TranslateCommand",
          new[] { typeof( EFT.InputSystem.ECommand ) } );
    }

    protected override MethodBase GetTargetMethod() => Target();

    [PatchPrefix]
    private static bool Prefix( EFT.InputSystem.ECommand command, ref EFT.InputSystem.InputNode.ETranslateResult __result )
    {
      if( !BtdhCompat.Enabled || command != EFT.InputSystem.ECommand.ToggleTacticalDevice )
        return true;

      try
      {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var weapon = world?.MainPlayer?.HandsController?.Item as Weapon;
        if( weapon == null )
          return true;

        foreach( var item in weapon.GetAllItems() )
        {
          if( !ThermalRiserState.IsRiser( new MongoID( item.TemplateId ) ) )
            continue;

          ThermalRiserState.RequestToggle();
          __result = EFT.InputSystem.InputNode.ETranslateResult.Block;   // handled: BTDH's own toggle does not run
          return false;
        }
      }
      catch( Exception ex )
      {
        Plugin.Log?.LogError( $"[COTI] BtdhCompatPatch failed: {ex}" );
      }

      return true;
    }
  }
#endif
}
