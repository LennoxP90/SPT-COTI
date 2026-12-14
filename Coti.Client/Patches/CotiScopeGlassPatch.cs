using System.Reflection;
using Diz.Resources;
using HarmonyLib;
#if SPT40
using EasyBundle = EasyAssetHelperClass;
#endif

namespace Coti.Client.Patches
{
  /// <summary>
  /// Every bundle load, vanilla or a mod's (SPT builds a plain EasyBundle for those too), starts LoadingCoroutine once.
  /// The bundle is recorded here; a scope bundle is tagged from its own LoadState, synchronously as it turns Loaded, so
  /// no instance can be made from the prefab before its glass is tagged. The load itself is left untouched.
  ///
  /// On 5.0 the postfix is on Load: EFT 1.2.0.47888's il2cpp build inlined LoadingCoroutine into it, so a detour on
  /// LoadingCoroutine never runs. Load sets LoadState to Loading before the postfix, which OnBundleLoading ignores.
  /// </summary>
  public class CotiScopeGlassPatch : ModulePatch
  {
    protected override MethodBase GetTargetMethod()
    {
#if SPT40 || SPT50
      // 4.0 has no LoadingCoroutine, and 5.0's il2cpp build inlined it into Load; Load sets Loading and starts the
      // load the same way.
      return AccessTools.Method( typeof( EasyBundle ), "Load" );
#else
      return AccessTools.Method( typeof( EasyBundle ), "LoadingCoroutine" );
#endif
    }

    [PatchPostfix]
    private static void Postfix( EasyBundle __instance )
    {
      CotiPatchGuard.Run( nameof( CotiScopeGlassPatch ), () => CotiScopeIndex.OnBundleLoading( __instance ) );
    }
  }
}
