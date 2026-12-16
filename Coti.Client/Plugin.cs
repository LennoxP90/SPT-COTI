using System;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using Coti.Client.Dev;
using Coti.Client.Patches;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// Everything the mod does, with nothing BepInEx-generation-specific in it.
  ///
  /// The actual plugin class lives in Coti.Client.Bep5 or Coti.Client.Bep6 and does three things:
  /// works out whether this is a headless client, hands over its ConfigFile, and calls the four
  /// entry points below from whatever Unity callbacks that BepInEx generation gives it. BepInEx 5's
  /// BaseUnityPlugin is itself a MonoBehaviour and so receives Update and OnGUI directly; BepInEx
  /// 6's BasePlugin is not, and has to inject one.
  ///
  /// This type is named Plugin because Plugin.Log and Plugin.Config are read from 27 other files,
  /// and it stays the right name for them to read.
  /// </summary>
  public static class Plugin
  {
    public static ManualLogSource Log;

    public static CotiConfig Config = CotiConfig.Fallback;
    public static bool IsHeadless;

    /// <summary>Whether a BepInEx plugin with this GUID is loaded. Each generation answers it from its own chainloader.</summary>
    private static Func<string, bool> HasPlugin = _ => false;

    /// <summary>PiP-Disabler is loaded. Every scope workaround for it is skipped when it is not.</summary>
    public static bool PipDisabler;

    /// <summary>Where the plugin and its loose files (sounds, textures, lamps.json) are.</summary>
    internal static string PluginDirectory = "";

    private static bool _loggedUpdateError;
    private static bool _loggedHostTableError;
    private static CotiF12Config _settings;

    /// <param name="config">
    /// The plugin's own ConfigFile. Passed in rather than reached for, because the two BepInEx
    /// generations expose it from different base classes.
    /// </param>
    /// <param name="hasPlugin">
    /// Whether a plugin GUID is loaded. Decided by the caller: BepInEx 5 answers it from Chainloader.PluginInfos and
    /// BepInEx 6 from IL2CPPChainloader, and neither type exists in the other.
    /// </param>
    public static void Initialise( ConfigFile config, Func<string, bool> hasPlugin )
    {
      // Support for fika headless clients, will essentially no-op
      HasPlugin = hasPlugin;
      IsHeadless = hasPlugin( "com.fika.headless" );

      // Scopes draw through the zoomed main camera instead of an optic camera; see CotiOpticCamera.ScreenSight.
      PipDisabler = hasPlugin( "com.fiodor.pipdisabler" );

      // Before the headless returns: in co-op the headless host runs the bots' AI.
      TryEnable( nameof( BotRiserLightPatch ), () => new BotRiserLightPatch() );

      if( IsHeadless )
      {
        Log.LogInfo( "[COTI] Headless client detected - plugin is disabled" );
        return;
      }

      var hostFallback = CotiHostTableClient.LoadEmbeddedFallback();

      _settings = new CotiF12Config( config, hostFallback );
      Config = _settings.Current;
      CotiPowerToggle.Bind( _settings.PowerToggle, _settings.RiserPowerToggle, _settings.ModeToggle, _settings.ThermalMode );

      var pluginDirectory = Path.GetDirectoryName( Assembly.GetExecutingAssembly().Location );
      PluginDirectory = pluginDirectory;
      CotiDisplayText.Load( pluginDirectory );
      CotiCalibrationClick.Load( pluginDirectory );

      // Seeded with the same table CotiF12Config just read, then the server's copy is fetched.
      // Both are applied from Tick only: initialisation runs before the game's singletons
      // (ItemFactory, the backend session) are guaranteed to exist, and Tick runs reliably.
      // See CotiHostTableClient for the fetch and apply details.
      CotiHostTableClient.Pending = new CotiPendingTable( hostFallback, fromServer: false );
      CotiHostTableClient.BeginFetch();

      // 4.0's server has no web UI to push from, so it has nothing to connect to.
#if !SPT40
      CotiHostSocketClient.Start();
#endif

      TryEnable( nameof( GameStartedPatch ), () => new GameStartedPatch() );

      // If this one fails to enable, the attach state is only refreshed when the equipped device
      // itself changes - so a COTI added to goggles already worn would not be noticed.
      TryEnable( nameof( CotiInventoryChangePatch ), () => new CotiInventoryChangePatch() );
      TryEnable( nameof( GoggleToggleSuppressPatch ), () => new GoggleToggleSuppressPatch() );
      EnableRiserLightFilter();
      EnableAmandsFlashlightHook();
      EnableBtdhCompat();
      EnablePipBypass();

      // Enabled unconditionally rather than only in raid: the device has to appear in the
      // inventory and on the character preview in the menu, which is where AttachMods runs most.
      TryEnable( nameof( CloneVolumetricAwakePatch ), () => new CloneVolumetricAwakePatch() );
      TryEnable( nameof( CloneVolumetricDestroyPatch ), () => new CloneVolumetricDestroyPatch() );
      TryEnable( nameof( CotiMountBonePatch ), () => new CotiMountBonePatch() );
#if !SPT50
      // On 5.0 a Harmony patch on ItemFactory's constructor breaks the profile load that builds it, so there the index
      // is built from the factory singleton when the first bundle loads (CotiScopeIndex.OnBundleLoading).
      TryEnable( nameof( CotiScopeIndexPatch ), () => new CotiScopeIndexPatch() );
#endif
      TryEnable( nameof( CotiScopeGlassPatch ), () => new CotiScopeGlassPatch() );
      TryEnable( nameof( CotiAttachPatch ), () => new CotiAttachPatch() );
      TryEnable( nameof( CotiSlotLabelPatch ), () => new CotiSlotLabelPatch() );
      TryEnable( nameof( CotiSlotOrderPatch ), () => new CotiSlotOrderPatch() );
      TryEnable( nameof( CotiWorldViewPatch ), () => new CotiWorldViewPatch() );
      TryEnable( nameof( CotiHotObjectAwakePatch ), () => new CotiHotObjectAwakePatch() );
      TryEnable( nameof( CotiDeviceAwakePatch ), () => new CotiDeviceAwakePatch() );
      TryEnable( nameof( CotiLampAwakePatch ), () => new CotiLampAwakePatch() );
      TryEnable( nameof( CotiFireAwakePatch ), () => new CotiFireAwakePatch() );
      TryEnable( nameof( CotiWorldViewPatch.OnAttachMods ), () => new CotiWorldViewPatch.OnAttachMods() );

      // Runs regardless of verboseLogging: EFT's on-disk icon cache can hold pictures taken before
      // the device could attach, filed under a hash that already accounts for it, so nothing else
      // invalidates them.
      TryEnable( nameof( CotiIconCacheInvalidator ), () => new CotiIconCacheInvalidator() );

      // Before any inventory UI opens: ModSlotView caches a null against the key the first
      // time it looks and does not retry.
      TryEnable( nameof( CotiSlotIcon ), CotiSlotIcon.Install );

#if SPT40
      // The in-game editor, 4.0 only: the web viewer at /coti/model is the editor everywhere else.
      // The pose editor's only entry point. See CotiInspectButton for the redraw lifecycle it
      // cooperates with.
      TryEnable( nameof( CotiInspectButton ), CotiInspectButton.Install );

      // Subscribes to CotiInspectButton.OpenRequested. The panel itself only draws once IsOpen,
      // from DrawGui below, but its window rect is BepInEx config and has to be bound here, from
      // the same ConfigFile CotiF12Config wraps.
      TryEnable( nameof( CotiPoseTuner ), CotiPoseTuner.Install );
      TryEnable( nameof( CotiTunerPanel ), () => CotiTunerPanel.Install( config ) );
      TryEnable( nameof( CotiMaskPanel ), () => CotiMaskPanel.Install( config ) );

      // [Conditional(COTI_DEV)], compiled out of Release. Verifies the accessors above resolve
      // against the assemblies this build loaded.
      CotiInspectButtonProbe.Run();
#endif

      Log.LogInfo( "[COTI] Initialised" );
    }

    private static void EnableRiserLightFilter()
    {
      TryEnable( nameof( RiserTacticalKeysPatch ), () => new RiserTacticalKeysPatch() );
      TryEnable( nameof( RiserReleaseAllPatch ), () => new RiserReleaseAllPatch() );
      TryEnable( nameof( RiserReleaseFilterPatch ), () => new RiserReleaseFilterPatch( typeof( Player.FirearmController ) ) );
      TryEnable( nameof( RiserComboInitPatch ), () => new RiserComboInitPatch() );
      TryEnable( nameof( RiserDropPatch ), () => new RiserDropPatch() );

      var fika = AccessTools.TypeByName( RiserReleaseFilterPatch.FikaControllerType );
      if( fika != null )
        TryEnable( "RiserReleaseFilterPatch (Fika)", () => new RiserReleaseFilterPatch( fika ) );
      else if( HasPlugin( "com.fika.core" ) )
        Log.LogWarning( $"[COTI] Fika is loaded but {RiserReleaseFilterPatch.FikaControllerType} was not found; peers will see the riser switch off on a hold-mode release" );
    }

    private static void EnableAmandsFlashlightHook()
    {
      if( !HasPlugin( "com.Amanda.Graphics" ) )
        return;

      if( AmandsFlashlightHookPatch.Target() != null )
        TryEnable( nameof( AmandsFlashlightHookPatch ), () => new AmandsFlashlightHookPatch() );
      else
        Log.LogInfo( $"[COTI] AmandsGraphics is loaded without {AmandsFlashlightHookPatch.HookType}; nothing to contain" );
    }

    private static void EnableBtdhCompat()
    {
#if SPT41 || SPT40
      if( !BtdhCompat.IsPresent() )
        return;

      if( BtdhCompatPatch.Target() == null )
      {
        Log.LogInfo( "[COTI] BTDH detected but its wheel's ApplyWeapon was not found - the wheel cannot switch COTI devices, use COTI's own key" );
        return;
      }

      try
      {
        new BtdhCompatPatch().Enable();
        Log.LogInfo( "[COTI] BTDH compatibility enabled - its wheel switches the riser and scope rings through COTI's power sequence" );
      }
      catch( Exception ex )
      {
        Log.LogError( $"[COTI] BTDH compatibility patch failed to enable - the wheel cannot switch COTI devices, use COTI's own key: {ex}" );
      }
#endif
    }

    private static void EnablePipBypass()
    {
      if( !PipDisabler )
        return;

      if( PipLeavesOurScopesPatch.Target() != null )
        TryEnable( nameof( PipLeavesOurScopesPatch ), () => new PipLeavesOurScopesPatch() );
      else
        Log.LogWarning( "[COTI] PiP-Disabler is loaded without the bypass check 2.1.0 has; it takes scopes on our rings and risers, which may then show no heat" );

      if( DerpLeavesOurScopesPatch.Target() != null )
        TryEnable( nameof( DerpLeavesOurScopesPatch ), () => new DerpLeavesOurScopesPatch() );
    }

    private static void TryEnable( string name, Func<ModulePatch> create )
    {
      try
      {
        create().Enable();
      }
      catch( Exception ex )
      {
        // One patch failing must not abort initialisation and disable everything after it.
        Log.LogError( $"[COTI] patch {name} failed to enable: {ex}" );
      }
    }

    private static void TryEnable( string name, Action install )
    {
      try
      {
        install();
      }
      catch( Exception ex )
      {
        // As in the ModulePatch overload above, a failure here must not cascade.
        Log.LogError( $"[COTI] {name} failed to enable: {ex}" );
      }
    }

    public static void Teardown()
    {
      CotiThermalCamera.Teardown();
      CotiOpticThermalCamera.Teardown();
      CotiOpticOverlayCompositor.Teardown();
#if SPT40
      CotiTunerPreview.Teardown();
#endif
      CotiDisplayText.Teardown();

      // Unconditional Detach rather than Sync(): the config still reports the mode as enabled
      // here, so Sync would re-attach the buffer being torn down.
      CotiOverlayCompositor.Detach();
      CotiCollimatorCompositor.Detach();
    }

    public static void Tick()
    {
      if( IsHeadless )
        return;

      CotiFrame.Begin();
#if SPT50
      CotiPatchGuard.Run( nameof( CotiScopeIndex ), CotiScopeIndex.EnsureBuilt );
#endif

      // Separate from the raid-state block below: a failure applying the host table must not
      // suppress thermal-camera updates for the rest of the session (or vice versa), and each
      // gets its own once-only log.
      ApplyPendingHostTable();

#if !SPT40
      CotiIconUploader.Tick();
#endif

#if SPT40
      // Ahead of the try/catch below: this restores game UI input, so an exception elsewhere in
      // the frame must not skip it.
      CotiUiBlocker.Tick();
#endif

      try
      {
        // First: everything below is raid-oriented and can throw in the menu. CotiDevTools.Tick is
        // compiled out of Release, call included.
        CotiDevTools.Tick();
#if SPT40
        // The in-game editor. CotiPoseTuner.Tick handles the keyboard shortcut and always runs; the
        // preview camera no-ops while CotiPoseTuner.IsOpen is false, so it costs nothing for a
        // player who never opens the panel.
        CotiPoseTuner.Tick();
        CotiMaskPanel.Tick();
        CotiTunerPreview.Tick();
#endif

        // Before state resolution: the toggle feeds into activation.
        CotiPowerToggle.Tick();
        ThermalRiserState.Tick();

        UpdateCotiState();

        // After state resolution: they read CotiState.Showing, Host and CotiAttached.
        CotiDisplayText.Tick();
        CotiCalibrationClick.Tick( CotiPowerToggle.Frame );

        // Order matters: CotiState must be resolved first, since the thermal camera reads
        // CotiState.Active and CotiState.Host to decide whether and how to render.
        CotiOpticCamera.Tick();
        CotiThermalCamera.Tick();

        // After the 1x camera: the magnified path reads the same CotiState and the same
        // thermal-camera config, and the 1x overlay's lens exclusion reads what this one published,
        // so a frame where the two disagree would show heat in the lens from one and a hole from the
        // other.
        CotiOpticThermalCamera.Tick();
      }
      catch( Exception ex )
      {
        if( !_loggedUpdateError )
        {
          Log.LogError( $"[COTI] Per-frame state update failed: {ex}" );
          _loggedUpdateError = true;
        }
        CotiState.Active = false;
        CotiState.Showing = CotiShowing.Nothing;
      }
      finally
      {
        // Always, including after a throw: Sync is the only thing that detaches the overlay
        // buffer, and skipping it leaves the circle drawn with the device inactive.
        CotiOverlayCompositor.Sync();
        CotiOpticOverlayCompositor.Sync();
        // After the 1x overlay, whose material values it copies.
        CotiCollimatorCompositor.Sync();
        // Last, so an addon's handler sees the frame's settled state.
        Api.CotiApi.Tick();
      }
    }

    private static void UpdateCotiState()
    {
      // Read the equipped item off the player's own vision observer rather than an inventory
      // search. When a real thermal item (T-7) is worn instead of night vision,
      // NightVisionObserver's Component is null, since a thermal-only device has no
      // NightVisionComponent, so everything below resolves to "nothing equipped" and
      // CotiState.Active stays false. ThermalVision is never touched while a real thermal item is
      // equipped.
      var nvgComponent = CotiNvgHost.Component;
      var hostItem = nvgComponent?.Item;
      var hostTemplateId = hostItem?.StringTemplateId;
      // NightVision.On is the camera effect. Togglable.On is the item's switch and flips when the
      // key is pressed, about 700 ms before the goggles finish flipping down and the tube lights.
      // InProcessSwitching spans both sides of the moment the tube lights, so it cannot be used
      // either.
      var tube = CotiOverlayCompositor.Tube;
      var hostNvgOn = tube != null
          ? tube.Value.On
          : ( nvgComponent?.Togglable?.On ?? false );
      // A fusion goggle has its thermal built in, so every tube of it counts as holding a COTI. On any other goggle,
      // which slots hold one comes from a cache the inventory patch invalidates; only the pods are read every frame.
      var filled = FusionSlots( hostTemplateId );
      if( filled == 0 )
        filled = CotiEquippedCoti.FilledSlots( hostItem );
      var lit = CotiPodWatch.LitSlots( hostTemplateId, filled );

      CotiState.Update( hostTemplateId, filled, lit, hostNvgOn );

      // Nothing further. The second-camera path owns thermal rendering, and nothing may switch
      // ThermalVision on for the main camera: that raises the global _ThermalVisionOn across the
      // player's whole render span and thermalises the entire screen, viewmodel included.
    }

    /// <summary>Every tube of the worn goggle when the host table says it is a fusion goggle, else 0.</summary>
    private static int FusionSlots( string hostTemplateId )
    {
      var hosts = Config?.NvgHosts;
      CotiNvgHostConfig host;
      return hosts != null && hostTemplateId != null && hosts.TryGetValue( hostTemplateId, out host ) && host != null
          ? host.FusionSlots
          : 0;
    }

    /// <summary>
    /// Drains the pending host table on the main thread. Only a table the server actually returned
    /// may patch slots - the embedded fallback must not add a slot the server does not have.
    /// </summary>
    private static void ApplyPendingHostTable()
    {
      var pending = CotiHostTableClient.TakePending();

      try
      {
        if( pending != null )
          CotiHostTableClient.Apply( pending.Devices, Config, pending.FromServer );

        CotiHostTableClient.RetrySlotPassOnceItemFactoryIsReady();
      }
      catch( Exception ex )
      {
        if( !_loggedHostTableError )
        {
          Log.LogError( $"[COTI] Applying the host table failed: {ex}" );
          _loggedHostTableError = true;
        }
      }
    }

#if SPT40
    /// <summary>
    /// The pose editor's panel. IMGUI only draws from OnGUI, which Unity calls several times a
    /// frame independently of Update. CotiTunerPanel.Draw does nothing unless the panel is open.
    /// </summary>
    public static void DrawGui()
    {
      if( IsHeadless )
        return;

      CotiTunerPanel.Draw();
      CotiMaskPanel.Draw();
    }
#endif
  }
}
