#if SPT50
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Coti.Server;

/// <summary>
/// SPT 5.0 made many item properties plain value types (Width, Height, Weight, StackMaxSize...) that were nullable on
/// 4.1, and CreateItemFromClone copies every non-null override over the clone. An override built in code leaves the
/// properties it does not set at 0 or false, which would overwrite the cloned item's values. Before cloning, each value
/// type property still at its default takes the source item's value, so only what the generator set changes. A property
/// meant to become 0 or false on purpose is named in keep and stays as set.
/// </summary>
public static class SourceDefaults
{
    public static NewItemFromCloneDetails Fill(NewItemFromCloneDetails details, TemplateTable templateTable, params string[] keep)
    {
        if (details.OverrideProperties is not { } overrides
            || !templateTable.Items.TryGetValue(details.ItemTplToClone, out var source)
            || source.Properties is not { } sourceProperties)
        {
            return details;
        }

        foreach (var property in typeof(TemplateItemProperties).GetProperties())
        {
            var type = property.PropertyType;
            if (keep.Contains(property.Name) || !property.CanRead || !property.CanWrite || !type.IsValueType || Nullable.GetUnderlyingType(type) != null)
            {
                continue;
            }

            if (Equals(property.GetValue(overrides), Activator.CreateInstance(type)))
            {
                property.SetValue(overrides, property.GetValue(sourceProperties));
            }
        }

        return details;
    }
}
#endif
