using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using Coti.Client.Patches;
using Coti.Shared;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// Adds a COTI Pose button to the inspect window's action row, cloned from the container's own
  /// button template so it inherits the game's styling.
  ///
  /// Three states: enabled for a night vision host with a COTI fitted, disabled for a host with
  /// an empty slot, and absent entirely for anything else.
  /// </summary>
  internal static class CotiInspectButton
  {
    private const string CotiModSlotName = CotiIds.ModSlotName;
    private const string ButtonKey = "coti_pose";
    private const string ButtonCaption = "COTI Pose";
    private const string LockedReason = "Attach a COTI to adjust its pose";

    /// <summary>Raised with the inspected host item when the button is clicked.</summary>
    public static event Action<Item> OpenRequested;

    public static void Install()
    {
      new ShowPatch().Enable();
    }

    /// <summary>The target's member names differ between the two SPT builds; EftCompat resolves them.</summary>
    private sealed class ShowPatch : ModulePatch
    {
      protected override MethodBase GetTargetMethod()
      {
        return EftCompat.ItemSpecificationPanelShowMethod();
      }

      /// <summary>
      /// Declared by its real type, which ItemSpecificationPanel has on every line - only its
      /// MEMBERS are renamed, which is what the accessors above handle. On 5.0 this is load
      /// bearing rather than tidy: Harmony marshals an il2cpp argument by its declared type, and
      /// `object` leaves Il2CppInterop with nothing to wrap.
      /// </summary>
      [PatchPostfix]
      private static void Postfix( ItemSpecificationPanel __instance )
      {
        CotiPatchGuard.Run( "CotiInspectButton", () => AddButton( __instance ) );
      }
    }

    private static void AddButton( object panel )
    {
      if( panel == null )
        return;

      // The host check comes first and gates creation itself, not just interactability: a
      // non-host item gets no button at all.
      var item = EftCompat.InspectedItemAccess().Get( panel ) as Item;
      var gate = ResolveGate( item );
      if( gate == CotiInspectGate.NoButton )
        return;

      var container = EftCompat.InteractionButtonsContainerAccess().Get( panel );
      if( container == null )
        return;

      var template = EftCompat.ButtonTemplateAccess().Get( container );
      var buttonsContainer = EftCompat.ButtonsContainerAccess().Get( container ) as RectTransform;
      if( template == null || buttonsContainer == null )
        return;

      // autoClose:false, matching the panel's own choice for its built-in row
      // (InitInteractionButtonsPanel calls _interactionButtonsContainer.Show(..., autoClose:
      // false)) - clicking an action here does not close whatever "Close" means to this element.
      Action onClicked = () => OpenRequested?.Invoke( item );

      var button = EftCompat.CreateContextButtonMethod().Invoke( container, new object[]
      {
          ButtonKey, ButtonCaption, template, buttonsContainer,
          /* sprite */ null, EftCompat.ToGameAction( onClicked ), /* onMouseHover */ null,
          /* subMenu */ false, /* autoClose */ false,
      } ) as SimpleContextMenuButton;

      if( button == null )
        return;

      try
      {
        // Bound into the same redraw cycle the built-in buttons use.
        EftCompat.BindButtonMethod().Invoke( container, new object[] { button } );
      }
      catch
      {
        // BindButton registers this button's teardown, so if it threw nothing else will clean
        // this instance up. Destroy it here, then let CotiPatchGuard log the failure.
        DestroyOrphanButton( button );
        throw;
      }

      button.SetButtonInteraction( gate == CotiInspectGate.Enabled ? SuccessfulResult.New : new FailedResult( LockedReason ) );
    }

    /// <summary>
    /// Mirrors what BindButton's own dispose action does to a button it tracked (Close(), then
    /// destroy unless it is the template's SingleInstance), done immediately because the button
    /// never joined the redraw cycle that would otherwise clean it up.
    /// </summary>
    private static void DestroyOrphanButton( SimpleContextMenuButton button )
    {
      try
      {
        button.Close();
      }
      finally
      {
        if( !button.SingleInstance )
          UnityEngine.Object.DestroyImmediate( button.GameObject );
      }
    }

    private static CotiInspectGate ResolveGate( Item item )
    {
      if( item == null )
        return CotiInspectGate.NoButton;

      var hosts = Plugin.Config?.NvgHosts;
      if( hosts == null )
        return CotiInspectGate.NoButton;

      var templateId = item.StringTemplateId;
      var isKnownHost = templateId != null && hosts.ContainsKey( templateId );
      var cotiSlotFilled = CotiSlotProbe.HasFilledSlot( item, CotiModSlotName );

      return CotiInspectGateResolver.Resolve( isKnownHost, cotiSlotFilled );
    }
  }
}
