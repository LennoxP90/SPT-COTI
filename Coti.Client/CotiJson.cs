#if SPT50
using System.Text.Json;
#else
using Newtonsoft.Json;
#endif

namespace Coti.Client
{
  /// <summary>
  /// The one place the client turns JSON into DTOs and back, so the choice of serialiser is a
  /// framework detail rather than something every call site repeats.
  ///
  /// Neither line ships a serialiser: 4.x uses the game's Newtonsoft, 5.0 uses System.Text.Json
  /// out of net6.0. The policy each one is configured with lives in CotiJsonPolicy.*.cs.
  ///
  /// The DTOs in this assembly carry no naming attributes as a result - the policy is camelCase.
  /// The SERVER half still spells every name out, because SPT's JsonUtil sets no naming policy and
  /// binds case-sensitively.
  /// </summary>
  internal static class CotiJson
  {
    public static string Serialize<T>( T value )
    {
#if SPT50
      return JsonSerializer.Serialize( value, CotiJsonPolicy.Stj );
#else
      return JsonConvert.SerializeObject( value, CotiJsonPolicy.Newtonsoft );
#endif
    }

    public static T? Deserialize<T>( string json )
    {
#if SPT50
      return JsonSerializer.Deserialize<T>( json, CotiJsonPolicy.Stj );
#else
      return JsonConvert.DeserializeObject<T>( json, CotiJsonPolicy.Newtonsoft );
#endif
    }
  }
}
