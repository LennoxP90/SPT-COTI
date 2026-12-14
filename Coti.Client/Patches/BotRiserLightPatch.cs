using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace Coti.Client.Patches
{
  /// <summary>
  /// A bot takes the first light on its weapon as its flashlight (BotLight.FindLight, on every weapon change). The
  /// thermal riser is a tactical device, so a bot whose riser comes before its light would switch the riser's LED
  /// instead. After the search, a riser is swapped for the first light that is not one, or for no light at all.
  ///
  /// Enabled on the Fika headless too, which runs the bots in co-op.
  /// </summary>
  public class BotRiserLightPatch : ModulePatch
  {
#if SPT50
    // The interop exposes the private fields as properties; Harmony's FieldRefAccess finds no field.
    private static LightComponent LightMod( BotLight light ) => light._lightMod;
    private static void SetLight( BotLight light, LightComponent chosen )
    {
      light._lightMod = chosen;
      light._haveLight = chosen != null;
    }
    private static BotOwner Owner( BotLight light ) => light._owner;
#else
    private static readonly AccessTools.FieldRef<BotLight, LightComponent> LightModField =
      AccessTools.FieldRefAccess<BotLight, LightComponent>( "_lightMod" );
    private static readonly AccessTools.FieldRef<BotLight, bool> HaveLight =
      AccessTools.FieldRefAccess<BotLight, bool>( "_haveLight" );
    private static readonly AccessTools.FieldRef<BotData, BotOwner> OwnerField =
      AccessTools.FieldRefAccess<BotData, BotOwner>( "_owner" );
    private static LightComponent LightMod( BotLight light ) => LightModField( light );
    private static void SetLight( BotLight light, LightComponent chosen )
    {
      LightModField( light ) = chosen;
      HaveLight( light ) = chosen != null;
    }
    private static BotOwner Owner( BotLight light ) => OwnerField( light );
#endif

    protected override MethodBase GetTargetMethod()
    {
      return AccessTools.Method( typeof( BotLight ), nameof( BotLight.FindLight ) );
    }

    [PatchPostfix]
    private static void Postfix( BotLight __instance )
    {
      CotiPatchGuard.Run( "BotRiserLightPatch", () => SkipRiser( __instance ) );
    }

    private static void SkipRiser( BotLight botLight )
    {
      var chosen = LightMod( botLight );
      if( chosen?.Item == null || !ThermalRiserState.IsRiser( chosen.Item.TemplateId ) )
        return;

      LightComponent other = null;
      var weapon = Owner( botLight )?.WeaponManager?.CurrentWeapon;
      if( weapon != null )
      {
        foreach( var mod in weapon.Mods )
        {
          var light = mod.GetItemComponent<LightComponent>();
          if( light != null && !ThermalRiserState.IsRiser( mod.TemplateId ) )
          {
            other = light;
            break;
          }
        }
      }

      SetLight( botLight, other );
    }
  }
}
