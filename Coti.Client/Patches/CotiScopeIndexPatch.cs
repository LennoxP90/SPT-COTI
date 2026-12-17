#if !SPT50
using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
#if SPT40
using ItemFactory = ItemFactoryClass;
#endif

namespace Coti.Client.Patches
{
  /// <summary>
  /// The item factory receives every template in its constructor, before any scope can be shown: the one moment the
  /// magnified scope index is built. Not compiled for 5.0, where the index is built from CotiScopeIndex.OnBundleLoading. Singleton.Instantiated is still false here, so the instance is read directly.
  /// </summary>
  public class CotiScopeIndexPatch : ModulePatch
  {
    protected override MethodBase GetTargetMethod()
    {
      // The template constructor; il2cpp's interop adds an ItemFactory(IntPtr) wrapper constructor beside it.
      return AccessTools.GetDeclaredConstructors( typeof( ItemFactory ) ).Single( c =>
      {
        var parameters = c.GetParameters();
        return parameters.Length == 1 && parameters[0].ParameterType != typeof( System.IntPtr );
      } );
    }

    [PatchPostfix]
    private static void Postfix( ItemFactory __instance )
    {
      CotiPatchGuard.Run( nameof( CotiScopeIndexPatch ), () => CotiScopeIndex.Build( __instance.ItemTemplates.Select( pair => pair.Value ) ) );
    }
  }
}
#endif
