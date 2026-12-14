using System;
using System.Collections.Generic;
using EFT.InventoryLogic;

namespace Coti.Client
{
  /// <summary>
  /// Everything in the player's profile that COTI reads, reached differently on each BepInEx
  /// generation.
  ///
  /// BepInEx 5 builds read SPT's own PatchConstants.BackEndSession. That type does not exist on
  /// SPT 5.0 - SPTushonka.Common carries HTTP helpers and nothing else - so the BepInEx 6 build
  /// walks the game's own ClientApplication instead. Both land on the same IProfileSession.Profile.
  ///
  /// The item list is part of the seam rather than being derived from a shared Inventory, because
  /// Inventory.GetPlayerItems returns System.Collections.Generic.IEnumerable under Mono and
  /// Il2CppSystem.Collections.Generic.IEnumerable under il2cpp. Those are unrelated types and no
  /// LINQ operator spans both, so each generation does its own walk and hands back a plain List.
  ///
  /// A null return means the backend session does not exist yet, which is the ordinary case for
  /// the first frames after startup and is not a fault. Callers already treat it as "nothing built
  /// yet to patch".
  /// </summary>
  public static class CotiSession
  {
    /// <summary>
    /// Installed by the bootstrap before any patch is enabled. The default is deliberately a null
    /// provider rather than a throw: a build that forgot to install one degrades to skipping the
    /// retroactive slot pass, which is the same behaviour as starting before the session exists.
    /// </summary>
    public static Func<List<Item>> PlayerItemsProvider = () => null;

    /// <summary>
    /// Every item anywhere in the profile - stash, equipped, quest containers, sorting table,
    /// hideout stashes - already materialised, so callers may mutate what they find without
    /// disturbing a lazy walk still in progress.
    /// </summary>
    public static List<Item> PlayerItems()
    {
      var provider = PlayerItemsProvider;
      return provider == null ? null : provider();
    }
  }
}
