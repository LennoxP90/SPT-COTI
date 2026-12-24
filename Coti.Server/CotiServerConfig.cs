using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;

namespace Coti.Server;

/// <summary>
/// config/config.json. Singleton rather than the default Transient, so consumers share one read.
/// An unreadable file falls back to the defaults below rather than taking the mod down with it.
/// </summary>
[Injectable( InjectionType.Singleton )]
public class CotiServerConfig
{
  private readonly ISptLogger<CotiServerConfig> logger;
  private readonly ModHelper modHelper;

  public CotiTraderSettings Trader { get; } = new();
  public CotiLootSettings Loot { get; } = new();
  public CotiFleaSettings Flea { get; } = new();
  public CotiRiserSettings Riser { get; } = new();

  /// <summary>
  /// config/config.json, absolute. Empty when the mod folder could not be resolved.
  /// </summary>
  public string FilePath { get; } = string.Empty;

  public CotiServerConfig( ISptLogger<CotiServerConfig> logger, ModHelper modHelper )
  {
    this.logger = logger;
    this.modHelper = modHelper;

    try
    {
      // Explicit assembly: GetJsonDataFromModFile resolves it via GetCallingAssembly, which JIT
      // inlining can change.
      FilePath = Path.Combine(
          modHelper.GetAbsolutePathToModFolder( typeof( CotiServerConfig ).Assembly ), "config", "config.json" );
    }
    catch( Exception ex )
    {
      logger.Error( "[COTI] Could not locate the mod folder - using built-in defaults.", ex );
      return;
    }

    Apply( ReadFromDisk() );
  }

  /// <summary>
  /// config.json as it is on disk, with every section present. Never throws: an unreadable or
  /// malformed file yields the live settings.
  /// </summary>
  public CotiConfigFile ReadFromDisk()
  {
    if( string.IsNullOrEmpty( FilePath ) )
      return ToFile();

    try
    {
      ConfigFile.Read( FilePath );     // makes a missing file
      // Read through ModHelper because JsonUtil skips comments, which a config.json may carry.
      var file = modHelper.GetJsonDataFromFile<CotiConfigFile>(
          Path.GetDirectoryName( FilePath )!, Path.GetFileName( FilePath ) );

      // An absent key leaves the CotiConfigFile initialiser intact; an explicit "trader": null
      // assigns null over it.
      return new CotiConfigFile
      {
        Trader = file?.Trader ?? new CotiTraderSettings(),
        Loot = file?.Loot ?? new CotiLootSettings(),
        Flea = file?.Flea ?? new CotiFleaSettings(),
        Riser = new CotiRiserSettings
        {
          Trader = file?.Riser?.Trader ?? new CotiRiserTraderSettings(),
          Loot = file?.Riser?.Loot ?? new CotiRiserLootSettings(),
          DropExtraSize = file?.Riser?.DropExtraSize ?? false,
          Rings = file?.Riser?.Rings ?? new CotiRingSettings(),
        },
      };
    }
    catch( Exception ex )
    {
      logger.Error( "[COTI] Could not read config/config.json - keeping the current settings.", ex );
      return ToFile();
    }
  }

  /// <summary>
  /// Copies edited settings onto the live ones. Values, not references, so the caller keeps its
  /// own CotiConfigFile. A null section is left as it is, matching how an absent key is treated.
  /// </summary>
  public void Apply( CotiConfigFile file )
  {
    if( file is null )
      return;

    if( file.Trader is not null )
    {
      Trader.LoyaltyLevel = file.Trader.LoyaltyLevel;
      Trader.PriceUsd = file.Trader.PriceUsd;
      Trader.BuyLimit = file.Trader.BuyLimit;
    }

    if( file.Loot is not null )
    {
      Loot.Enabled = file.Loot.Enabled;
      Loot.WeightFraction = file.Loot.WeightFraction;
      Loot.OnBots = file.Loot.OnBots;
    }

    if( file.Flea is not null )
      Flea.PlayerSellable = file.Flea.PlayerSellable;

    if( file.Riser?.Trader is { } riserTrader )
    {
      Riser.Trader.LoyaltyLevel = riserTrader.LoyaltyLevel;
      Riser.Trader.PriceUsd = riserTrader.PriceUsd;
      Riser.Trader.BuyLimit = riserTrader.BuyLimit;
      Riser.Trader.RingPriceUsd = riserTrader.RingPriceUsd;
    }

    if( file.Riser?.Loot is { } riserLoot )
    {
      Riser.Loot.Enabled = riserLoot.Enabled;
      Riser.Loot.WeightFraction = riserLoot.WeightFraction;
      Riser.Loot.OnBots = riserLoot.OnBots;
      Riser.Loot.BotChance = riserLoot.BotChance;
    }

    if( file.Riser is not null )
      Riser.DropExtraSize = file.Riser.DropExtraSize;

    if( file.Riser?.Rings is { } rings )
      Riser.Rings.DropExtraSize = rings.DropExtraSize;
  }

  /// <summary>
  /// Writes config.json. Does nothing when the mod folder never resolved.
  /// </summary>
  public async Task<bool> SaveToDiskAsync( CotiConfigFile file, CancellationToken cancellationToken = default )
  {
    if( string.IsNullOrEmpty( FilePath ) )
      return false;

    await File.WriteAllTextAsync(
        FilePath, JsonSerializer.Serialize( file, WriteOptions ), cancellationToken );

    return true;
  }

  private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

  /// <summary>
  /// The current settings in the shape config.json is written in.
  /// </summary>
  public CotiConfigFile ToFile()
  {
    return new CotiConfigFile
    {
      Trader = Trader,
      Loot = Loot,
      Flea = Flea,
      Riser = Riser
    };
  }
}

/// <summary>
/// Explicit names throughout: JsonUtil matches case-sensitively with no naming policy, so a
/// mismatched name binds a default and reports nothing.
/// </summary>
public class CotiConfigFile
{
  [JsonPropertyName( "trader" )]
  public CotiTraderSettings Trader { get; set; } = new();

  /// <summary>
  /// Second in the file, beside the COTI's trader block: SaveToDiskAsync writes in declaration order.
  /// </summary>
  [JsonPropertyName( "riser" )]
  public CotiRiserSettings Riser { get; set; } = new();

  [JsonPropertyName( "loot" )]
  public CotiLootSettings Loot { get; set; } = new();

  [JsonPropertyName( "flea" )]
  public CotiFleaSettings Flea { get; set; } = new();
}

public class CotiTraderSettings
{
  [JsonPropertyName( "loyaltyLevel" )]
  public int LoyaltyLevel { get; set; } = 4;

  [JsonPropertyName( "priceUsd" )]
  public int PriceUsd { get; set; } = 2000;

  /// <summary>
  /// Purchases per profile before the trader stops offering it.
  /// </summary>
  [JsonPropertyName( "buyLimit" )]
  public int BuyLimit { get; set; } = 3;
}

public class CotiLootSettings
{
  [JsonPropertyName( "enabled" )]
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Spawn weight relative to the night vision at each spot. 0 disables it.
  /// </summary>
  [JsonPropertyName( "weightFraction" )]
  public double WeightFraction { get; set; } = 0.25;

  /// <summary>
  /// False strips the COTI from every generated bot (CotiBotStripPatch). True leaves bot
  /// generation alone, which under APBS means every night bot's NVG carries one on every tube.
  /// </summary>
  [JsonPropertyName( "onBots" )]
  public bool OnBots { get; set; }
}

public class CotiFleaSettings
{
  /// <summary>
  /// Sets CanSellOnRagfair. False keeps the flea to Peacekeeper's offer alone; true also lets
  /// SPT generate simulated player offers.
  /// </summary>
  [JsonPropertyName( "playerSellable" )]
  public bool PlayerSellable { get; set; } = false;
}

/// <summary>
/// The thermal riser, both colourways. Its own block so its defaults can differ from the COTI's.
/// </summary>
public class CotiRiserSettings
{
  [JsonPropertyName( "trader" )]
  public CotiRiserTraderSettings Trader { get; set; } = new();

  [JsonPropertyName( "loot" )]
  public CotiRiserLootSettings Loot { get; set; } = new();

  /// <summary>
  /// False keeps what the riser inherits from its donor (LaRue LT101): ExtraSizeUp 1.
  /// True removes that modifier, so the riser adds no extra height to the weapon it mounts on.
  /// </summary>
  [JsonPropertyName( "dropExtraSize" )]
  public bool DropExtraSize { get; set; }

  [JsonPropertyName( "rings" )]
  public CotiRingSettings Rings { get; set; } = new();
}

/// <summary>
/// The thermal scope rings' item data. Read when the items are registered, so a change takes a server restart.
/// </summary>
public class CotiRingSettings
{
  /// <summary>
  /// False keeps what the rings inherit from the ring mounts they clone: TSR-1 and TSR-2 add one row (ExtraSizeUp 1)
  /// to what they are fitted to. True removes that modifier from every ring whose donor has it. See
  /// the design notes.
  /// </summary>
  [JsonPropertyName( "dropExtraSize" )]
  public bool DropExtraSize { get; set; }
}

/// <summary>
/// Peacekeeper's offer, one per colourway, each with these values. A subclass only for its defaults,
/// so a partial "trader" block falls back to the riser's, not the COTI's.
/// </summary>
public class CotiRiserTraderSettings : CotiTraderSettings
{
  public CotiRiserTraderSettings()
  {
    LoyaltyLevel = 3;
    PriceUsd = 1500;
  }

  /// <summary>
  /// A thermal scope ring's price, each size and colourway. The rings share the riser's loyalty level and purchase
  /// limit (the owner's call); a ring costs more, being a scope mount as well as the thermal unit.
  /// </summary>
  [JsonPropertyName( "ringPriceUsd" )]
  public int RingPriceUsd { get; set; } = 1750;
}

public class CotiRiserLootSettings
{
  [JsonPropertyName( "enabled" )]
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Spawn weight of a riser, either colour, relative to the night vision at each spot, split evenly
  /// between the colourways. 0 disables it. The COTI's is 0.25; the riser's default is a little higher.
  /// </summary>
  [JsonPropertyName( "weightFraction" )]
  public double WeightFraction { get; set; } = 0.3;

  /// <summary>
  /// False takes every riser off generated bots. True keeps each one a generated bot carries with
  /// <see cref="BotChance"/> (CotiBotStripPatch).
  /// </summary>
  [JsonPropertyName( "onBots" )]
  public bool OnBots { get; set; } = true;

  /// <summary>
  /// Chance, 0 to 1, that a riser a generated bot carries, on a weapon or loose, stays. A riser that goes
  /// leaves its sight on the gun when the slot below takes it.
  /// </summary>
  [JsonPropertyName( "botChance" )]
  public double BotChance { get; set; } = 0.05;
}
