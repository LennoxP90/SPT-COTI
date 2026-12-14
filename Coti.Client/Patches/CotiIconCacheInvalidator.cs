using System.Collections.Generic;
using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;

namespace Coti.Client.Patches
{
  /// <summary>
  /// Forces a one-time re-render of any item icon that draws a COTI: the device itself, or an item holding one through
  /// its slots.
  ///
  /// GetItemIcon answers from the on-disk cache and never renders. An icon cached without the
  /// device drawn on it is filed under the same hash the correct one would use, since the hash
  /// already includes the COTI, so nothing else ever invalidates it.
  ///
  /// Dropping the hash from the file index sends GetItemIcon down its render path instead. The fresh
  /// icon is written back with saveToFile under a new file id, and on 4.1 the old PNG is deleted
  /// (<see cref="EftCompat.RemoveFromIconCaches"/>). Nothing is compared: every affected item is
  /// re-rendered once per session, changed or not, and served from memory after that.
  ///
  /// ItemIconCache.ClearIconCache() is avoided because it deletes every icon and makes the game
  /// re-render every item the player owns.
  /// </summary>
  public class CotiIconCacheInvalidator : ModulePatch
  {
    private const string Site = "CotiIconCacheInvalidator";

    private static readonly HashSet<int> Invalidated = new HashSet<int>();

    protected override MethodBase GetTargetMethod()
    {
      return EftCompat.GetItemIconMethod();
    }

    /// <summary>
    /// Declared by its real type everywhere but 4.0, where the declaring type is PUA-named. On 5.0
    /// that matters beyond tidiness: Harmony marshals an il2cpp argument by its declared type, so
    /// an `object` here reaches the RemoveFromIconCaches cast as something Il2CppInterop never
    /// wrapped.
    /// </summary>
    [PatchPrefix]
#if SPT40
    private static void Prefix( object __instance, Item item )
#else
    private static void Prefix( ItemIconCreator __instance, Item item )
#endif
    {
      if( !CotiWorldViewDressing.CarriesCoti( item, Site ) )
        return;

      CotiPatchGuard.Run( Site, () => Invalidate( __instance, item ) );
    }

    private static void Invalidate( object __instance, Item item )
    {
      var hash = EftCompat.GetItemHash( item );
      if( !Invalidated.Add( hash ) )
        return;

      var ( hadFile, hadMemory ) = EftCompat.RemoveFromIconCaches( __instance, hash );

      if( !hadFile && !hadMemory )
        return;

      if( Plugin.Config != null && Plugin.Config.VerboseLogging )
      {
        Plugin.Log.LogInfo(
            $"[COTI] Invalidated stale icon for {item.TemplateId} (hash {hash}, " +
            $"file={hadFile} memory={hadMemory}), re-rendered once this session" );
      }
    }
  }
}
