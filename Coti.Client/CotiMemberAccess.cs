using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Coti.Client
{
  /// <summary>
  /// Read and write a member of a game object, whichever shape the build gives it.
  ///
  /// The Mono builds expose BSG's fields as fields, so every accessor here used to be a plain
  /// FieldInfo. il2cpp does not: the generated wrapper turns each of the game's fields into a
  /// PROPERTY, and its only real field is a NativeFieldInfoPtr holding a native pointer. So a
  /// field lookup finds nothing on SPT 5.0 - AccessTools.Field returns null, and a scan that
  /// demands exactly one field of a given type reports zero.
  ///
  /// That is not hypothetical. It took the inspect button, and therefore the pose editor's only
  /// entry point, off the 5.0 client entirely:
  ///
  ///   [COTI] expected exactly one Item field declared on ItemSpecificationPanel, found 0
  ///
  /// Trying the property first and the field second covers every build with no conditional, and
  /// keeps working if a member changes shape again.
  /// </summary>
  internal sealed class CotiMemberAccess
  {
    private readonly Func<object, object> _get;
    private readonly Action<object, object> _set;

    /// <summary>What was resolved, for the dev probe and for failure messages.</summary>
    internal string Description { get; }

    private CotiMemberAccess( Func<object, object> get, Action<object, object> set, string description )
    {
      _get = get;
      _set = set;
      Description = description;
    }

    internal object Get( object target )
    {
      return _get( target );
    }

    internal void Set( object target, object value )
    {
      _set( target, value );
    }

    /// <summary>
    /// By name. The name is the same on both runtimes; only the shape differs.
    /// </summary>
    internal static CotiMemberAccess Named( Type owner, string name, string ownerLabel )
    {
      var property = AccessTools.Property( owner, name );
      if( property != null && property.CanRead )
        return FromProperty( property );

      var field = AccessTools.Field( owner, name );
      if( field != null )
        return FromField( field );

      throw new InvalidOperationException(
          $"[COTI] {ownerLabel} has no {name} field or property" );
    }

    /// <summary>
    /// By type, for members BSG's obfuscator renames between builds. Demands exactly one match so
    /// a second same-typed member cannot silently change which one is bound.
    /// </summary>
    internal static CotiMemberAccess OfType(
        Type owner, Type memberType, string ownerLabel, bool declaredOnly )
    {
      var flags = AccessTools.all | ( declaredOnly ? BindingFlags.DeclaredOnly : 0 );

      var properties = owner.GetProperties( flags )
                            .Where( p => p.PropertyType == memberType && p.CanRead )
                            .ToList();

      var fields = owner.GetFields( flags )
                        .Where( f => f.FieldType == memberType )
                        .ToList();

      // Properties first: on il2cpp they are the real members, and on Mono a game type that has
      // both is exposing the same value twice.
      var hits = properties.Count > 0
          ? properties.Cast<MemberInfo>().ToList()
          : fields.Cast<MemberInfo>().ToList();

      if( hits.Count != 1 )
      {
        throw new InvalidOperationException(
            $"[COTI] expected exactly one {memberType.Name} member declared on {ownerLabel}, "
            + $"found {properties.Count} propert(ies) and {fields.Count} field(s)" );
      }

      return hits[0] is PropertyInfo prop
          ? FromProperty( prop )
          : FromField( (FieldInfo)hits[0] );
    }

    private static CotiMemberAccess FromProperty( PropertyInfo property )
    {
      return new CotiMemberAccess(
          target => property.GetValue( target ),
          ( target, value ) => property.SetValue( target, value ),
          $"property {property.DeclaringType?.Name}.{property.Name}" );
    }

    private static CotiMemberAccess FromField( FieldInfo field )
    {
      return new CotiMemberAccess(
          target => field.GetValue( target ),
          ( target, value ) => field.SetValue( target, value ),
          $"field {field.DeclaringType?.Name}.{field.Name}" );
    }
  }
}
