using Coti.Shared;
using SPTarkov.Server.Core.Models.Spt.Mod;
#if !SPT40
using SPTarkov.Server.Web;
#endif

namespace Coti.Server;

// 4.0 requires deriving an abstract record; 4.1 requires implementing an interface. The two types
// do not coexist in either version, so this cannot be unified. Version and SptVersion differ per
// SPT generation and stay split below; everything else is identity that must not drift between
// the two branches, so it is hoisted here once.
internal static class ModMetadataFields
{
  public const string ModGuid = "com.lennoxp90.coti.server";
  public const string Name = "ECOTI";
  public const string Author = "LennoxP90";
  public const string Url = "https://github.com/LennoxP90/SPT-COTI";
  public const string License = "MIT";
}

#if SPT40
public record ModMetadata : AbstractModMetadata
{
  public override string ModGuid { get; init; } = ModMetadataFields.ModGuid;
  public override string Name { get; init; } = ModMetadataFields.Name;
  public override string Author { get; init; } = ModMetadataFields.Author;
  public override List<string>? Contributors { get; init; }
  public override SemanticVersioning.Version Version { get; init; } = new( CotiVersion.Current );
  public override SemanticVersioning.Range SptVersion { get; init; } = new( "~4.0.0" );
  public override List<string>? Incompatibilities { get; init; }
  public override Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
  public override string? Url { get; init; } = ModMetadataFields.Url;
  public override bool? IsBundleMod { get; init; } = true;
  public override string License { get; init; } = ModMetadataFields.License;
}
#else
// IModBlazorMetadata puts the ECOTI card in MOD PAGES on the landing page and lets SPTWeb route
// the page in Coti.Server.Web. 4.1 and 5.0; 4.0's server has no Blazor landing page.
public record ModMetadata : IModMetadata, IModBlazorMetadata
{
  public string ModGuid { get; init; } = ModMetadataFields.ModGuid;
  public string Name { get; init; } = ModMetadataFields.Name;
  public string Author { get; init; } = ModMetadataFields.Author;
  public List<string>? Contributors { get; init; }
  public SemanticVersioning.Version Version { get; init; } = new( CotiVersion.Current );
#if SPT50
  // The floor is 5.0.0 because nothing older exists. ModValidator.ValidateCoreAssemblyReference
  // compares the COMPILE-TIME Core reference against the running server and throws out of the mod
  // loader when the mod's is higher, so this range and the csproj's SptPackageVersion are one
  // decision written in two files.
  public SemanticVersioning.Range SptVersion { get; init; } = new( ">=5.0.0 <5.1.0" );
#else
  public SemanticVersioning.Range SptVersion { get; init; } = new( ">=4.1.3 <4.2.0" );
#endif
  public bool HasPrepatcher { get; init; } = false;
  public List<string>? Incompatibilities { get; init; }
  public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
  public string? Url { get; init; } = ModMetadataFields.Url;
  public string License { get; init; } = ModMetadataFields.License;

  // Explicit: mesh assets sit here rather than under /Coti.Server/.
  public string? WWWRootUrl { get; init; } = "coti-assets";
  public string? HomePage { get; init; } = "/coti";
  public string? HomePageDescription { get; init; } = "Configure the ECOTI clip-on thermal imager";
}
#endif
