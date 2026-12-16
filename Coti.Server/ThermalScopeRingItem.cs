#if !SPT40
using System.Linq;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Json;

namespace Coti.Server;

/// <summary>
/// The thermal scope rings: a one-piece scope mount with the thermal unit built in, one model per ring size: TSR-1
/// holds 30 mm scopes, TSR-2 34 mm and TSR-3 35 mm. Each is a clone of a vanilla ring mount, keeping its slots and
/// scope filters, and fits wherever that mount fits. No real product name reaches the player. See
/// the design notes.
/// </summary>
public static class ThermalScopeRing
{
  public sealed record Variant( string TplId, string DonorTplId, string BundleKey, string Name, string ShortName,
                                string NewItemName, string Description );

  private const string Maker = "Made by LennoxP90 Industries.";

  private static string Describe( string tube ) =>
      $"One-piece {tube} scope ring mount with an uncooled thermal core in a housing on its side. Contacts in the " +
      "rings feed the thermal image into the scope they hold, magnified with it. Runs on one 18650 cell. " + Maker;

  private static Variant[] Make( string model, string tube, string size, string donor, string black, string tan ) =>
  [
    new( black, donor, $"coti/thermal_scope_ring_{size}.bundle", $"LennoxP90 {model} thermal scope ring {tube}", model,
         $"mount_all_lennoxp90_{model.ToLowerInvariant().Replace( "-", "" )}_{size}mm", Describe( tube ) ),
    new( tan, donor, $"coti/thermal_scope_ring_{size}_tan.bundle", $"LennoxP90 {model} thermal scope ring {tube} (Tan)", model,
         $"mount_all_lennoxp90_{model.ToLowerInvariant().Replace( "-", "" )}_{size}mm_tan", Describe( tube ) ),
  ];

  /// <summary>Ids from CotiIds.ScopeRingTplIds; each BundleKey must match bundles.json and BuildThermalScopeRingPrefab.</summary>
  public static readonly Variant[] Variants =
  [
    ..Make( "TSR-1", "30mm", "30", "6171407e50224f204c1da3c5", Coti.Shared.CotiIds.ScopeRingTplIds[0], Coti.Shared.CotiIds.ScopeRingTplIds[1] ),
    ..Make( "TSR-2", "34mm", "34", "61713cc4d8e3106d9806c109", Coti.Shared.CotiIds.ScopeRingTplIds[2], Coti.Shared.CotiIds.ScopeRingTplIds[3] ),
    ..Make( "TSR-3", "35mm", "35", "6761759e7ee06333f108bf86", Coti.Shared.CotiIds.ScopeRingTplIds[4], Coti.Shared.CotiIds.ScopeRingTplIds[5] ),
  ];
}

/// <summary>Registers every scope ring. Custom items must exist by Preload (4.1.3).</summary>
[Injectable( TypePriority = CotiLoadOrder.Preload + 2 )]
public class ThermalScopeRingItemFactory( ISptLogger<ThermalScopeRingItemFactory> logger, CustomItemService customItemService,
    CotiTemplateTable templateTable, CotiServerConfig config ) : IOnLoad
{
  public Task OnLoadAsync( CancellationToken cancellationToken )
  {
    var drop = config.Riser.Rings.DropExtraSize;
    foreach( var v in ThermalScopeRing.Variants )
    {
      // The donor's own modifiers, so a side it has none on is left as it is.
      var donor = templateTable.Items.TryGetValue( new MongoId( v.DonorTplId ), out var template ) ? template.Properties : null;
      var details = new NewItemFromCloneDetails
      {
        ItemTplToClone = new MongoId( v.DonorTplId ),
        NewId = new MongoId( v.TplId ),
        // a tactical combo, as the riser is, so the power and mode keys and the LED's modes work
        ParentId = new MongoId( ThermalRiser.TacticalComboClassId ),
        NewItemName = v.NewItemName,
        HandbookParentId = ThermalRiser.HandbookParentId,
        HandbookPriceRoubles = 145000,
        FleaPriceRoubles = 145000,
        AddToHandbook = true,
        AddToFleaPriceDb = true,
        AddToWeaponShelf = false,
        OverrideProperties = new TemplateItemProperties
        {
          Name = v.Name,
          ShortName = v.ShortName,
          Description = v.Description,
          ModesCount = new ListOrT<int>( null, 1 ),
          Prefab = new Prefab { Path = v.BundleKey, Rcid = "" },
#if SPT50
          // 5.0 made these int, so a property left out of the override is written as 0 over the donor.
          // Always state the value: the drop when asked, otherwise the donor's own.
          ExtraSizeUp = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeUp ) ?? donor?.ExtraSizeUp ?? 0,
          ExtraSizeDown = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeDown ) ?? donor?.ExtraSizeDown ?? 0,
          ExtraSizeLeft = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeLeft ) ?? donor?.ExtraSizeLeft ?? 0,
          ExtraSizeRight = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeRight ) ?? donor?.ExtraSizeRight ?? 0,
#else
          ExtraSizeUp = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeUp ),
          ExtraSizeDown = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeDown ),
          ExtraSizeLeft = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeLeft ),
          ExtraSizeRight = Coti.Shared.CotiRingFootprint.Override( drop, donor?.ExtraSizeRight ),
#endif
        },
        Locales = new Dictionary<string, LocaleDetails>
        {
          ["en"] = new LocaleDetails { Name = v.Name, ShortName = v.ShortName, Description = v.Description },
        },
      };

#if SPT50
      // StackMaxSize, Weight and the other value members the override leaves out come from the donor, as on 4.1
      SourceDefaults.Fill( details, templateTable, nameof( TemplateItemProperties.ExtraSizeUp ), nameof( TemplateItemProperties.ExtraSizeDown ), nameof( TemplateItemProperties.ExtraSizeLeft ), nameof( TemplateItemProperties.ExtraSizeRight ) );
#endif
      var result = customItemService.CreateItemFromClone( details );
      if( result.Success != true )
        logger.Error( $"[COTI] Scope ring {v.TplId} not created: {string.Join( "; ", result.Errors ?? [] )}" );
      else
        logger.Success( $"[COTI] Scope ring created, id {v.TplId} ({v.Name})" +
                        ( drop && donor?.ExtraSizeUp > 0 ? ", extra footprint row dropped" : "" ) );
    }
    return Task.CompletedTask;
  }
}

/// <summary>
/// After every mod has loaded: each scope ring goes into every slot filter that takes its base mount, takes same-tube
/// scopes, and drops what config/scope-rings.json denies. Singleton so the Scope rings page sees the same RuleMatches.
/// </summary>
[Injectable( InjectionType.Singleton, TypePriority = CotiLoadOrder.PostLoad + 26 )]
public class ThermalScopeRingCompatibility( ISptLogger<ThermalScopeRingCompatibility> logger, CotiTemplateTable templateTable,
    ItemHelper itemHelper, ThermalScopeRingDenyList denyList ) : IOnLoad
{
  /// <summary>What the rings take before the deny list, each with the ring models taking it. Empty until PostLoad + 26.</summary>
  public IReadOnlyDictionary<MongoId, string> RuleMatches { get; private set; } = new Dictionary<MongoId, string>();

  public Task OnLoadAsync( CancellationToken cancellationToken )
  {
    var ringIds = ThermalScopeRing.Variants.Select( v => new MongoId( v.TplId ) ).ToHashSet();
    var byDonor = ThermalScopeRing.Variants.GroupBy( v => new MongoId( v.DonorTplId ) )
        .ToDictionary( g => g.Key, g => g.Select( v => new MongoId( v.TplId ) ).ToArray() );
    var hosts = 0;
    foreach( var template in templateTable.Items.Values )
    {
      if( ringIds.Contains( template.Id ) ) continue;
      foreach( var filter in ( template.Properties?.Slots ?? [] ).SelectMany( s => s.Properties?.Filters ?? [] ) )
      {
        if( filter.Filter is null ) continue;
        var added = false;
        foreach( var (donor, rings) in byDonor )
          if( filter.Filter.Contains( donor ) )
            foreach( var id in rings )
              added |= filter.Filter.Add( id );
        if( added ) hosts++;
      }
    }
    // No riser on a ring: the riser's compatibility (PostLoad + 25) puts it in every rail scope slot, the rings' own
    // top rails included, and one device feeding another's sight is not a thing.
    var riserIds = Coti.Shared.CotiIds.RiserTplIds.Select( id => new MongoId( id ) ).ToArray();
    var unfitted = 0;
    foreach( var id in ringIds )
    {
      if( !templateTable.Items.TryGetValue( id, out var ring ) ) continue;
      foreach( var filter in ( ring.Properties?.Slots ?? [] ).SelectMany( s => s.Properties?.Filters ?? [] ) )
        foreach( var riser in riserIds )
          if( filter.Filter?.Remove( riser ) == true ) unfitted++;
    }
    var taken = TakeTubePeers( ringIds );
    var denied = ApplyDenyList();
    logger.Success( $"[COTI] Scope rings ({ringIds.Count}): fit {hosts} slots that take their base mounts; " +
                    $"the riser taken out of {unfitted} ring slot filters; {taken} scopes taken from same-tube mounts; {denied} denied by {denyList.FileName}" );
    return Task.CompletedTask;
  }

  // Mods add scopes by exact slot name; ISB Aishi's modSlot ["mod_scope"] skips the mod_scope_000 slots the rings
  // inherit from their base mounts. A scope that shares another mount's scope slot with at least two scopes a ring
  // already takes, where that slot holds none another ring size takes, is the same tube: the ring takes it too.
  // Only riflescopes: the same slots also hold red dot mounts, which a ring does not.
  private int TakeTubePeers( HashSet<MongoId> ringIds )
  {
    var items = templateTable.Items;
    var ringFilters = ThermalScopeRing.Variants
        .Where( v => items.ContainsKey( new MongoId( v.TplId ) ) )
        .GroupBy( v => v.DonorTplId )
        .Select( g => g.Select( v => ScopeFilters( items[new MongoId( v.TplId )] ).ToList() ).ToList() )
        .ToList();
    // Riflescopes only: the top rails' red dots are shared by every ring size and say nothing about the tube.
    var held = ringFilters.Select( size => size[0].SelectMany( f => f ).Where( IsRiflescope ).ToHashSet() ).ToList();

    var taken = 0;
    for( var s = 0; s < held.Count; s++ )
    {
      var others = held.Where( ( _, i ) => i != s ).SelectMany( h => h ).ToHashSet();
      var add = new HashSet<MongoId>();
      foreach( var template in items.Values )
      {
        if( ringIds.Contains( template.Id ) ) continue;
        foreach( var filter in ScopeFilters( template ) )
          if( filter.Count( held[s].Contains ) >= 2 && !filter.Any( others.Contains ) )
            add.UnionWith( filter.Where( id => !held[s].Contains( id ) && IsRiflescope( id ) ) );
      }
      // Only the slot that holds the ring's scope: the others are top rails, and a ring holds one scope.
      foreach( var filter in ringFilters[s].SelectMany( ring => ring ).Where( f => f.Any( IsRiflescope ) ) )
        foreach( var id in add )
          if( filter.Add( id ) ) taken++;
    }
    return taken;

    bool IsRiflescope( MongoId id ) => items.ContainsKey( id ) && itemHelper.IsOfBaseclass( id, BaseClasses.OPTIC_SCOPE );
  }

  // Records what each ring model takes, then removes the file's ids from every ring. A missing or broken file denies
  // nothing; the page shows the reason and its save replaces the file.
  private int ApplyDenyList()
  {
    var items = templateTable.Items;
    var rings = ThermalScopeRing.Variants.Where( v => items.ContainsKey( new MongoId( v.TplId ) ) )
        .Select( v => (v.ShortName, Filters: ScopeFilters( items[new MongoId( v.TplId )] ).ToList()) ).ToList();
    RuleMatches = rings.SelectMany( r => r.Filters.SelectMany( f => f ).Select( id => (id, r.ShortName) ) )
        .Where( p => items.ContainsKey( p.id ) )
        .GroupBy( p => p.id )
        .ToDictionary( g => g.Key, g => string.Join( ", ", g.Select( p => p.ShortName ).Distinct().Order() ) );

    var file = denyList.Read( out var error );
    if( file is null )
    {
      logger.Warning( $"[COTI] Scope rings: {denyList.FilePath} not read ({error}), so no scope is denied" );
      return 0;
    }
    if( error.Length > 0 )
      logger.Warning( $"[COTI] Scope rings: {denyList.FilePath}: {error}" );

    var ids = file.Deny.Select( d => new MongoId( d.Id ) ).ToHashSet();
    foreach( var filter in rings.SelectMany( r => r.Filters ) )
      filter.RemoveWhere( ids.Contains );
    return ids.Count( RuleMatches.ContainsKey );
  }

  private static IEnumerable<HashSet<MongoId>> ScopeFilters( TemplateItem template ) =>
      ( template.Properties?.Slots ?? [] )
          .Where( s => s.Name?.StartsWith( "mod_scope" ) == true )
          .SelectMany( s => s.Properties?.Filters ?? [] )
          .Select( f => f.Filter )
          .OfType<HashSet<MongoId>>();
}
#endif
