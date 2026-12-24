using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using Coti.Shared;
using EFT.InventoryLogic;
using SPT.Reflection.Utils;

namespace Coti.Client
{
  /// <summary>
  /// The BepInEx 5 entry point, for SPT 4.0 and 4.1.
  ///
  /// BaseUnityPlugin is itself a MonoBehaviour, so Unity delivers Update, OnGUI and OnDestroy to
  /// it directly and there is nothing to inject. Everything this class does is hand those four
  /// callbacks to Plugin, which holds the actual behaviour and knows nothing about BepInEx
  /// generations. The BepInEx 6 half of this lives in Coti.Client.Bep6\Bootstrap.cs.
  /// </summary>
  // Soft: only so its assembly is loaded before AmandsFlashlightHookPatch looks for it.
  [BepInDependency( "com.Amanda.Graphics", BepInDependency.DependencyFlags.SoftDependency )]
  // Loaded first when present, so the plugin checks in Plugin.Initialise see them.
  [BepInDependency( "com.fika.core", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.fika.headless", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.fiodor.pipdisabler", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.dmnv.bettertacticaldeviceshandling", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInPlugin( "com.lennoxp90.coti", "ECOTI", CotiVersion.Current )]
  public class CotiBep5Plugin : BaseUnityPlugin
  {
    private void Awake()
    {
      Plugin.Log = Logger;

      CotiUnityInteropBep5.Install();
#if !SPT40
      CotiSocketTrustBep5.Install();
#endif

      // SPT's own reflection helper, which does not exist on 5.0 - see CotiSession.
      CotiSession.PlayerItemsProvider = PlayerItems;

      Plugin.Initialise( Config, Chainloader.PluginInfos.ContainsKey );
    }

    private void Update() => Plugin.Tick();

#if SPT40
    private void OnGUI() => Plugin.DrawGui();
#endif

    private void OnDestroy() => Plugin.Teardown();

    /// <summary>
    /// Null all the way down until the backend session exists, which is expected rather than a
    /// fault - see CotiSession. ToList materialises the game's lazy container walk before the
    /// caller starts reassigning Slots on what it finds.
    /// </summary>
    private static List<Item> PlayerItems()
    {
      return PatchConstants.BackEndSession?.Profile?.Inventory?.GetPlayerItems()?.ToList();
    }
  }
}
