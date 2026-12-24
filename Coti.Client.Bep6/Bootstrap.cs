using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using Coti.Shared;
using EFT;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// The BepInEx 6 / il2cpp entry point, for SPT 5.0.
  ///
  /// Unlike BepInEx 5's BaseUnityPlugin, BasePlugin is NOT a MonoBehaviour, so nothing here
  /// receives Update, OnGUI or OnDestroy. Those come from CotiHostBehaviour below, which is a real
  /// il2cpp component registered with the runtime and added to a GameObject that survives scene
  /// loads. Everything it receives is handed straight to Plugin, which is shared with the BepInEx
  /// 5 line.
  /// </summary>
  // Loaded first when present, so the plugin checks in Plugin.Initialise see them.
  [BepInDependency( "com.fika.core", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.fika.headless", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.fiodor.pipdisabler", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInDependency( "com.dmnv.bettertacticaldeviceshandling", BepInDependency.DependencyFlags.SoftDependency )]
  [BepInPlugin( "com.lennoxp90.coti", "ECOTI", CotiVersion.Current )]
  public class CotiBep6Plugin : BasePlugin
  {
    public override void Load()
    {
      Plugin.Log = Log;

      var headless = IL2CPPChainloader.Instance.Plugins.ContainsKey( "com.fika.headless" );

      if( !headless )
      {
        CotiUnityInteropBep6.Install();
        CotiSocketTrustBep6.Install();

        // SPT's PatchConstants does not exist on 5.0, so the session is walked from the game's own
        // application singleton. Returning null before the session exists is expected, not a fault -
        // see CotiSession.
        CotiSession.PlayerItemsProvider = PlayerItems;

        // CotiDressMirror is a MonoBehaviour that COTI adds to game objects. Under il2cpp the
        // runtime has to be told a managed type exists before anything can AddComponent it, and the
        // failure without this is a native-side type lookup, not a C# exception.
        if( !ClassInjector.IsTypeRegisteredInIl2Cpp<CotiDressMirror>() )
          ClassInjector.RegisterTypeInIl2Cpp<CotiDressMirror>();

        // BepInEx 6 here has no Color converter, and binding the heat colour without one fails the whole plugin load.
        if( !BepInEx.Configuration.TomlTypeConverter.CanConvert( typeof( Color ) ) )
        {
          BepInEx.Configuration.TomlTypeConverter.AddConverter( typeof( Color ), new BepInEx.Configuration.TypeConverter
          {
            ConvertToString = ( value, _ ) => { var c = (Color)value; return CotiColourHex.Format( c.r, c.g, c.b, c.a ); },
            ConvertToObject = ( text, _ ) => CotiColourHex.TryParse( text, out var r, out var g, out var b, out var a ) ? new Color( r, g, b, a ) : Color.white,
          } );
        }
      }

      Plugin.Initialise( Config, IL2CPPChainloader.Instance.Plugins.ContainsKey );

      // The 5.0 ModulePatch counts patches whose target did not resolve and reports them in one
      // line. A client rename otherwise shows up as a handful of errors scattered through a very
      // large log, and an unapplied patch is the single most likely way this port fails quietly.
      // 4.1's ModulePatch has no equivalent, which is why this is here and not in Plugin.
      ModulePatch.Summarise( "COTI" );

      // AddComponent registers the type and parents it to BepInEx's own persistent object, so the
      // component outlives every scene load without a DontDestroyOnLoad call here.
      if( !headless )
        AddComponent<CotiHostBehaviour>();
    }

    /// <summary>
    /// TarkovApplication derives from ClientApplication&lt;IEftSession&gt;, and IEftSession
    /// implements IProfileSession, which is where Profile comes from. The whole walk is guarded
    /// because every step of it is null during startup and between profile loads.
    /// </summary>
    private static List<Item> PlayerItems()
    {
      try
      {
        if( !Singleton<ClientApplication<IEftSession>>.Instantiated )
          return null;

        var session = Singleton<ClientApplication<IEftSession>>.Instance?.GetClientBackEndSession();
        var inventory = session?.Profile?.Inventory;
        if( inventory == null )
          return null;

        return Materialise( inventory.GetPlayerItems() );
      }
      catch( Exception )
      {
        // Reaching through four il2cpp wrappers that are all legitimately null early in startup.
        // The caller already treats null as "nothing built yet to patch".
        return null;
      }
    }

    /// <summary>
    /// Copies an Il2CppSystem enumerable into a plain List. foreach works over it, but there is no
    /// LINQ and no conversion to the System.Collections.Generic interface of the same name, so the
    /// copy is explicit. Materialising also matches the Mono line, whose caller reassigns Slots on
    /// what it finds and must not be doing that mid-walk.
    ///
    /// SPT 5.0 ships this as Il2CppConversions.ToManagedList once SPTushonka.Reflection carries it;
    /// the build installed here does not.
    /// </summary>
    private static List<Item> Materialise( Il2CppSystem.Collections.Generic.IEnumerable<Item> items )
    {
      var materialised = new List<Item>();
      if( items == null )
        return materialised;

      foreach( var item in items )
      {
        if( item != null )
          materialised.Add( item );
      }

      return materialised;
    }
  }

  /// <summary>
  /// The Unity callbacks BasePlugin cannot receive. Nothing but forwarding belongs here.
  /// </summary>
  public class CotiHostBehaviour : MonoBehaviour
  {
    /// <summary>
    /// Required by il2cpp: the runtime constructs injected components from native code and needs
    /// a constructor taking the native object pointer. Omitting it compiles and then fails at
    /// AddComponent time.
    /// </summary>
    public CotiHostBehaviour( IntPtr handle ) : base( handle )
    {
    }

    private void Update()
    {
      Plugin.Tick();
    }

    private void OnDestroy() => Plugin.Teardown();
  }
}
