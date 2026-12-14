using System.Reflection;
using System.Threading.Tasks;
using EFT.InventoryLogic;
using UnityEngine;

namespace Coti.Client.Patches
{
  /// <summary>
  /// Rebinds the shader and starts the visibility mirror for item views built for the world.
  /// CotiAttachPatch does the same off ContainerCollectionView.SlotView, which is inventory UI
  /// only and never runs in raid.
  ///
  /// BepInEx 5 only. The game's async methods hand back System.Threading.Tasks.Task here and
  /// Il2CppSystem.Threading.Tasks.Task on SPT 5.0, which is a different type with no conversion
  /// between them, so this class has a Coti.Client.Bep6 twin. The prefilters and everything either
  /// of them does once the task completes are in CotiWorldViewDressing.
  /// </summary>
  public class CotiWorldViewPatch : ModulePatch
  {
    private const string Site = "CotiWorldViewPatch";

    protected override MethodBase GetTargetMethod()
    {
      return EftCompat.CreateItemAsyncMethod();
    }

    /// <summary>
    /// The GameObject does not exist until the returned task completes, so the postfix replaces the
    /// task with one that awaits it first: a postfix on an async method sees the Task handle, not
    /// the value it will eventually produce.
    /// </summary>
    [PatchPostfix]
    private static void Postfix( Item item, ref Task<GameObject> __result )
    {
      if( __result == null || !CotiWorldViewDressing.CarriesCoti( item, Site ) )
        return;

      var replacement = __result;
      var viewIsDevice = CotiWorldViewDressing.IsDevice( item );
      CotiPatchGuard.Run( Site, () => replacement = DressWhenReady( replacement, viewIsDevice ) );
      __result = replacement;
    }

    private static async Task<GameObject> DressWhenReady( Task<GameObject> inner, bool viewIsDevice )
    {
      var view = await inner;
      if( view == null )
        return null;

      CotiWorldViewDressing.Dress( view, viewIsDevice );
      return view;
    }

    /// <summary>
    /// Re-equipping goggles reattaches to the pooled view instead of building a new one, so
    /// CreateItemAsync never runs. CotiMountBonePatch prefixes this same method to create the bone;
    /// this is the other half, after the mods are on it.
    /// </summary>
    public class OnAttachMods : ModulePatch
    {
      private const string Site = "CotiWorldViewPatch.Mods";

      protected override MethodBase GetTargetMethod()
      {
        return EftCompat.AttachModsMethod();
      }

      [PatchPostfix]
      private static void Postfix( object containerCollection, object collectionView, ref Task __result )
      {
        if( __result == null || collectionView == null || !CotiWorldViewDressing.HasCotiSlot( containerCollection, Site ) )
          return;

        var replacement = __result;
        CotiPatchGuard.Run( Site, () => replacement = WrapResult( collectionView, replacement ) );
        __result = replacement;
      }

      private static Task WrapResult( object collectionView, Task result )
      {
        var gameObject = EftCompat.ViewGameObject( collectionView );
        return gameObject == null ? result : DressWhenReady( result, gameObject );
      }

      private static async Task DressWhenReady( Task inner, GameObject view )
      {
        await inner;

        if( view == null )
          return;

        CotiWorldViewDressing.Dress( view, viewIsDevice: false );
      }
    }
  }
}
