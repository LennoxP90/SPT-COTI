using System;
using Coti.Client.Patches;
using Coti.Shared;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Coti.Client
{
  /// <summary>
  /// What gets done to an item view once it exists, shared by both BepInEx generations.
  ///
  /// The patches that call this cannot be shared, because they postfix async game methods and the
  /// Task they receive is System.Threading.Tasks.Task under Mono and Il2CppSystem.Threading.Tasks.Task
  /// under il2cpp - different types with no conversion between them. Everything that happens after
  /// the task completes is identical, and lives here, as do the prefilters both run first.
  /// </summary>
  internal static class CotiWorldViewDressing
  {
    private static readonly MongoID CotiTemplate = new MongoID( CotiIds.TplId );

    /// <summary>
    /// Only the device is rebound, never the view around it: the host's own renderers use the
    /// same shader, and rebinding those touches other items and corrupts the lookup. See
    /// CotiShaderRebind.GameShader.
    /// </summary>
    internal static void Dress( GameObject view, bool viewIsDevice )
    {
      if( viewIsDevice )
        CotiShaderRebind.Apply( view );

      CotiShaderRebind.ApplyToRisers( view );

      foreach( var bone in view.GetComponentsInChildren<Transform>( includeInactive: true ) )
      {
        if( !CotiTubes.IsCotiSlot( bone.name ) )
          continue;

        for( var i = 0; i < bone.childCount; i++ )
        {
          var device = bone.GetChild( i ).gameObject;

          CotiShaderRebind.Apply( device );
          CotiDressMirror.Register( device, bone );
        }
      }
    }

    /// <summary>
    /// Whether the item is a COTI or holds one through its slots, the only place a COTI is drawn: grid contents are
    /// never part of a view or an icon. Allocation-free, and it runs outside the guard so an item without a COTI costs
    /// nothing more. A fault is reported through the guard and answers false, which leaves the game's result alone.
    /// </summary>
    internal static bool CarriesCoti( Item item, string site )
    {
      try
      {
        return Carries( item );
      }
      catch( Exception ex )
      {
        ReportPrefilterFault( site, ex );
        return false;
      }
    }

    private static bool Carries( Item item )
    {
      if( item == null )
        return false;
      if( item.TemplateId == CotiTemplate || ThermalRiserState.IsRiser( item.TemplateId ) )
        return true;

      var slots = ( item as CompoundItem )?.Slots;
      for( var i = 0; slots != null && i < slots.Length; i++ )
      {
        if( slots[i] != null && Carries( slots[i].ContainedItem ) )
          return true;
      }

      return false;
    }

    internal static bool IsDevice( Item item )
    {
      return item != null && item.TemplateId == CotiTemplate;
    }

    /// <summary>
    /// Every COTI slot is one of the item's Slots: the patcher and the server injector add them nowhere else. The
    /// enumeration is the fallback for an argument that does not cast to CompoundItem, as il2cpp's untyped one may not.
    /// </summary>
    internal static bool HasCotiSlot( object containerCollection, string site )
    {
      try
      {
        var slots = ( containerCollection as CompoundItem )?.Slots;
        if( slots != null )
        {
          for( var i = 0; i < slots.Length; i++ )
          {
            if( slots[i] != null && CotiTubes.IsCotiSlot( slots[i].ID ) )
              return true;
          }

          return false;
        }

        foreach( var container in EftCompat.Containers( containerCollection ) )
        {
          if( container is Slot slot && CotiTubes.IsCotiSlot( slot.ID ) )
            return true;
        }

        return false;
      }
      catch( Exception ex )
      {
        ReportPrefilterFault( site, ex );
        return false;
      }
    }

    /// <summary>Logs a prefilter fault once per site, the way a guarded body's fault is logged.</summary>
    private static void ReportPrefilterFault( string site, Exception ex )
    {
      CotiPatchGuard.Run( site, () => throw new InvalidOperationException( site + " prefilter failed", ex ) );
    }
  }
}
