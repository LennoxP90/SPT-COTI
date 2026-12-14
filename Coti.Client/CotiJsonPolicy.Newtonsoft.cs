// The BepInEx 5 line's half of the client serialiser policy. Kept in its own file, away from the
// System.Text.Json half, so Coti.Tests can compile BOTH and pin the two against each other - the
// client projects each compile only the one that matches their framework.
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Coti.Client
{
  internal static partial class CotiJsonPolicy
  {
    /// <summary>
    /// net472, BepInEx 5, SPT 4.x. Newtonsoft comes from the game's own Managed folder, so this
    /// line deploys no serialiser of its own.
    ///
    /// The resolver is what replaces the per-property [JsonProperty] attributes the client DTOs
    /// used to carry. Deserialisation was always case-insensitive here and still is; the resolver
    /// only decides what gets WRITTEN, which is the half the server reads case-sensitively.
    /// </summary>
    internal static readonly JsonSerializerSettings Newtonsoft = new JsonSerializerSettings
    {
      ContractResolver = new CamelCasePropertyNamesContractResolver(),
      // A null is left out, so a v1 device carries no multi-tube keys on the publish route.
      NullValueHandling = NullValueHandling.Ignore,
    };
  }
}
