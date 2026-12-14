using System.Reflection;
using System.Threading.Tasks;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;
using Il2CppTask = Il2CppSystem.Threading.Tasks.Task;
using Il2CppViewTask = Il2CppSystem.Threading.Tasks.Task<UnityEngine.GameObject>;

namespace Coti.Client.Patches
{
  /// <summary>
  /// Rebinds the shader and starts the visibility mirror for item views built for the WORLD.
  /// CotiAttachPatch does the same off ContainerCollectionView.SlotView, which is inventory UI
  /// only, so in raid neither ran.
  ///
  /// BepInEx 6 / il2cpp only, and the twin of Coti.Client.Bep5's file of the same name. The game
  /// returns an Il2CppSystem task, which cannot be replaced, so these postfixes observe it rather
  /// than wrapping it: SPT's AsManaged turns it into a managed task, and the await resumes on the
  /// main thread through the SynchronizationContext SPT's core plugin installs there. Neither
  /// postfix takes __result by ref, because neither has anything to put back.
  /// </summary>
  public class CotiWorldViewPatch : ModulePatch
  {
    protected override MethodBase GetTargetMethod()
    {
      return EftCompat.CreateItemAsyncMethod();
    }

    private const string Site = "CotiWorldViewPatch";

    [PatchPostfix]
    private static void Postfix( Item item, Il2CppViewTask __result )
    {
      if( __result == null || !CotiWorldViewDressing.CarriesCoti( item, Site ) )
        return;

      var viewIsDevice = CotiWorldViewDressing.IsDevice( item );
      CotiPatchGuard.Run( Site, () => _ = DressWhenDone( __result.AsManaged(), viewIsDevice ) );
    }

    private static async Task DressWhenDone( Task<GameObject> created, bool viewIsDevice )
    {
      GameObject view;
      try
      {
        view = await created;
      }
      catch
      {
        // The game's own failure, and the game reports it. A view it could not finish building is
        // not one to dress.
        return;
      }

      Dress( "CotiWorldViewPatch.Dress", view, viewIsDevice );
    }

    private static async Task DressWhenDone( Task attached, GameObject view )
    {
      try
      {
        await attached;
      }
      catch
      {
        return;
      }

      Dress( "CotiWorldViewPatch.Mods.Dress", view, false );
    }

    private static void Dress( string site, GameObject view, bool viewIsDevice )
    {
      CotiPatchGuard.Run( site, () =>
      {
        MainThread.VerifyAccess();
        if( view != null )
          CotiWorldViewDressing.Dress( view, viewIsDevice );
      } );
    }

    /// <summary>
    /// Re-equipping goggles reattaches to the pooled view instead of building a new one, so
    /// CreateItemAsync never runs and both faults came back. CotiMountBonePatch prefixes this same
    /// method to create the bone; this is the other half, after the mods are on it. The method is
    /// AssembleMods, AttachMods' caller: EFT 1.2.0.47888 inlined AttachMods into it, so a detour on
    /// AttachMods never runs. Its view is built on the root EftCompat.AssembleModsRoot names.
    /// </summary>
    public class OnAttachMods : ModulePatch
    {
      private const string Site = "CotiWorldViewPatch.Mods";

      protected override MethodBase GetTargetMethod()
      {
        return EftCompat.AssembleModsMethod();
      }

      [PatchPostfix]
      private static void Postfix( ContainerCollection collection, GameObject itemGameObject, Transform weaponHierarchy,
          Il2CppSystem.Threading.Tasks.Task<bool> __result )
      {
        if( __result == null || !CotiWorldViewDressing.HasCotiSlot( collection, Site ) )
          return;

        CotiPatchGuard.Run( Site, () => Observe( EftCompat.AssembleModsRoot( itemGameObject, weaponHierarchy ), __result ) );
      }

      private static void Observe( GameObject gameObject, Il2CppSystem.Threading.Tasks.Task<bool> result )
      {
        if( gameObject != null )
          _ = DressWhenDone( result.AsManaged(), gameObject );
      }
    }
  }
}
