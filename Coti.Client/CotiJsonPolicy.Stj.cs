// The BepInEx 6 line's half of the client serialiser policy. See CotiJsonPolicy.Newtonsoft.cs for
// why the two halves are separate files.
using System.Text.Json;

namespace Coti.Client
{
  internal static partial class CotiJsonPolicy
  {
    /// <summary>
    /// net6.0, BepInEx 6, SPT 5.0. System.Text.Json is in the framework, so this line deploys no
    /// serialiser of its own either - which is the point. The interop Newtonsoft the il2cpp game
    /// exposes is unusable from a mod (its JsonPropertyAttribute is an Il2Cpp type, not an
    /// attribute class), and a managed package copy would have to ship beside the plugin and sync
    /// to every player.
    ///
    /// Both settings mirror CotiJsonPolicy.Newtonsoft deliberately: camelCase out, case-insensitive
    /// in. CotiWireContractTests compiles both and fails if they drift.
    /// </summary>
    internal static readonly JsonSerializerOptions Stj = new JsonSerializerOptions
    {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      PropertyNameCaseInsensitive = true,
      // A null is left out, so a v1 device carries no multi-tube keys on the publish route.
      DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
  }
}
