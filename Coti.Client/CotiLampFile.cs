using System;
using System.Collections.Generic;
#if SPT50
using System.Text.Json;
#else
using Newtonsoft.Json.Linq;
#endif

namespace Coti.Client
{
  /// <summary>
  /// lamps.json, beside the plugin: the lamp types the thermal image shows hot, as {"heated": ["Searchlight_03_source_on",
  /// ...]}, each named by its lamp type (CotiLampHeat.TypeOf), // comments allowed. Matched
  /// without regard to case. Every lamp not listed stays cold, lit or not. Parsed loosely on both lines, as CotiJson
  /// picks its serialiser: an entry that is not a non-empty string is skipped, not an error.
  /// </summary>
  internal static class CotiLampFile
  {
    internal const string FileName = "lamps.json";

    /// <summary>The listed types, or null with the reason when the text is not a lamps.json.</summary>
    internal static HashSet<string> Parse( string json, out string error )
    {
      error = null;
      try
      {
        var types = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
#if SPT50
        using( var doc = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip } ) )
        {
          if( doc.RootElement.ValueKind != JsonValueKind.Object ||
              !doc.RootElement.TryGetProperty( "heated", out var list ) || list.ValueKind != JsonValueKind.Array )
          {
            error = "no \"heated\" list";
            return null;
          }
          foreach( var item in list.EnumerateArray() )
            if( item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace( item.GetString() ) )
              types.Add( item.GetString().Trim() );
        }
#else
        if( !( JObject.Parse( json )["heated"] is JArray list ) )
        {
          error = "no \"heated\" list";
          return null;
        }
        foreach( var item in list )
          if( item.Type == JTokenType.String && !string.IsNullOrWhiteSpace( (string)item ) )
            types.Add( ( (string)item ).Trim() );
#endif
        return types;
      }
      catch( Exception ex )
      {
        error = ex.Message;
        return null;
      }
    }
  }
}
