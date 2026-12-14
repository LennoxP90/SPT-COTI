using System;
using System.Reflection;
using Coti.Shared;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace Coti.Client.Patches
{
  /// <summary>
  /// BetterTacticalDevicesHandling (BTDH) hooks the same input path COTI does to build its
  /// tactical-device wheel. When both are present BTDH shows the thermal riser (and scope rings)
  /// in its wheel but cannot toggle them — COTI's filter on GetCurrentLightStates removes the
  /// riser from the light list, so BTDH's toggle has nothing to act on.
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

      var t = AccessTools.TypeByName( "BetterTacticalDevicesHandling.Plugin" );
      if( t != null )
      {
        Enabled = true;
        return true;
      }

      return false;
    }
  }

#if SPT50
  /// <summary>SPT 5.0 build of the BTDH compatibility patch.</summary>
  public class BtdhCompatPatch : ModulePatch
  {
    // The interop exposes the private field as a property; Harmony's FieldRefAccess finds no field.
    private static readonly Func<object, object> GetController =
      AccessTools.PropertyGetter( typeof( object ), "_controller" );
    private static readonly Func<object, Item> GetItem;

    static BtdhCompatPatch()
    {
      var ctrlType = AccessTools.TypeByName( "EFT.Player+FirearmHandsController" )
                   ?? AccessTools.TypeByName( "EFT.Player" );
      if( ctrlType != null )
        GetItem = AccessTools.PropertyGetter( ctrlType, "Item" );
    }

    private static Item HandsItem( object controller )
    {
      if( controller == null || GetItem == null )
        return null;

      return GetItem( controller );
    }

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
    private static bool Prefix( EFT.InputSystem.ECommand command, ref bool __result, object __instance )
    {
      if( !BtdhCompat.Enabled )
        return true;

      if( command != EFT.InputSystem.ECommand.ToggleTacticalDevice )
        return true;

      var run = false;
      try
      {
        var controller = GetController( __instance );
        var weapon = HandsItem( controller );
        if( weapon != null )
        {
          foreach( var item in weapon.GetAllItems() )
          {
            if( ThermalRiserState.IsRiser( new MongoID( item.TemplateId ) ) )
            {
              ThermalRiserState.RequestToggle();
              __result = true;
              run = true;
              break;
            }
          }
        }
      }
      catch( Exception ex )
      {
        Plugin.Log?.LogError( $"[COTI] BtdhCompatPatch failed: {ex}" );
      }

      // Return false: skip the original method (and BTDH's patches on it).
      // COTI's power sequence now owns the riser toggle.
      return !run;
    }
  }
#else
  /// <summary>SPT 4.0 build of the BTDH compatibility patch.</summary>
  public class BtdhCompatPatch : ModulePatch
  {
    private static readonly AccessTools.FieldRef<object, object> GetController =
      AccessTools.FieldRefAccess<object, object>( "_controller" );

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
    private static bool Prefix( EFT.InputSystem.ECommand command, ref bool __result, object __instance )
    {
      if( !BtdhCompat.Enabled )
        return true;

      if( command != EFT.InputSystem.ECommand.ToggleTacticalDevice )
        return true;

      var run = false;
      try
      {
        var controller = GetController( __instance );
        var weapon = HandsItem( controller );
        if( weapon != null )
        {
          foreach( var item in weapon.GetAllItems() )
          {
            if( ThermalRiserState.IsRiser( new MongoID( item.TemplateId ) ) )
            {
              ThermalRiserState.RequestToggle();
              __result = true;
              run = true;
              break;
            }
          }
        }
      }
      catch( Exception ex )
      {
        Plugin.Log?.LogError( $"[COTI] BtdhCompatPatch failed: {ex}" );
      }

      // Return false: skip the original method (and BTDH's patches on it).
      // COTI's power sequence now owns the riser toggle.
      return !run;
    }

    private static Item HandsItem( object controller )
    {
      if( controller == null )
        return null;

      try
      {
        return (Item)controller.GetType().GetProperty( "Item" )?.GetValue( controller );
      }
      catch
      {
        return null;
      }
    }
  }
#endif
}
