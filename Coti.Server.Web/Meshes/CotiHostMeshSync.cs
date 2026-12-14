using System.Reflection;
using System.Text.Json;
using Coti.Server;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Loaders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Coti.Server.Web.Meshes;

/// <summary>
/// Keeps wwwroot/meshes-auto in step with the hosts that actually resolve. A host's mesh is
/// converted from whichever bundle holds it - a mod's, or the game client's for a vanilla host
/// the mod ships no mesh for. Removing the mod removes the mesh. The shipped meshes folder is
/// never touched here.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = CotiLoadOrder.PostLoad + 70)]
public sealed class CotiHostMeshSync(
    ISptLogger<CotiHostMeshSync> logger,
    CotiDeviceStore deviceStore,
    TemplateTable templateTable,
    BundleLoader bundleLoader,
    ModHelper modHelper) : IOnLoad
{
    // Bump whenever a converter change alters what a given bundle produces. The bundles
    // themselves never change, so without this the cache would serve the old output forever.
    private const int ConverterVersion = 6;

    private sealed class Source
    {
        public string Path { get; set; } = string.Empty;
        public long Size { get; set; }
        public long Ticks { get; set; }
        public string Slug { get; set; } = string.Empty;
        public int Version { get; set; }
    }

    public Task OnLoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Sync();
        }
        catch (Exception e)
        {
            // a preview asset must never take the server down
            logger.Error($"[COTI] mesh sync failed: {e.Message}");
        }

        return Task.CompletedTask;
    }

    private void Sync()
    {
        var folder = Path.Combine(CotiHostMeshes.MeshRootPath(), CotiHostMeshes.GeneratedFolder);
        Directory.CreateDirectory(folder);

        var sources = ReadSources(folder);
        var previous = ReadIndex(folder);
        var shippedFolder = Path.Combine(CotiHostMeshes.MeshRootPath(), CotiHostMeshes.ShippedFolder);
        var shipped = ReadIndex(shippedFolder);
        var index = new Dictionary<string, CotiHostMeshes.MeshEntry>();
        var kept = new Dictionary<string, Source>();
        int converted = 0, unchanged = 0, failed = 0, noBundle = 0;

        foreach (var (hostId, anchorBone) in HostsNeedingMesh(shipped))
        {
            var prefab = PrefabFor(hostId);
            var bundle = prefab is null ? null : BundleAt(prefab);
            if (bundle is null)
            {
                // Counted and named. This used to be a bare continue, so a host nothing could be
                // found for left every counter at zero and the model page then promised a log
                // line that was never written.
                logger.Warning(
                    $"[COTI] mesh: no bundle found for '{hostId}' - it is not in any mod's bundles "
                    + "folder and not in the game client beside this server, so no preview can be "
                    + "generated. A host the mod ships no mesh for needs one of those two.");
                noBundle++;
                continue;
            }

            var info = new FileInfo(bundle);
            var source = new Source
            {
                Path = bundle,
                Size = info.Length,
                Ticks = info.LastWriteTimeUtc.Ticks,
                Slug = CotiHostMeshBuilder.SlugFor(bundle),
                Version = ConverterVersion,
            };

            if (sources.TryGetValue(hostId, out var was)
                && was.Path == source.Path && was.Size == source.Size && was.Ticks == source.Ticks
                && was.Version == source.Version
                && previous.TryGetValue(hostId, out var cached)
                && FilesPresent(cached, folder, shippedFolder))
            {
                index[hostId] = cached;
                kept[hostId] = was;
                unchanged++;
                continue;
            }

            // logged before the work so a wedge names the host that caused it
            logger.Debug($"[COTI] mesh: converting '{hostId}' from {Path.GetFileName(bundle)}");

            try
            {
                var dependencies = bundleLoader.GetBundle(prefab!)?.Dependencies ?? [];
                var found = dependencies.Select(BundleAt).OfType<string>().ToList();
                var entry = CotiHostMeshBuilder.Build(bundle, found, anchorBone, folder)
                            ?? ShippedModelOf(dependencies, shipped);
                if (entry is null)
                {
                    logger.Warning($"[COTI] mesh: no geometry in {Path.GetFileName(bundle)} for '{hostId}'");
                    failed++;
                    continue;
                }

                index[hostId] = entry;
                kept[hostId] = source;
                converted++;
            }
            catch (Exception e)
            {
                logger.Warning($"[COTI] mesh: '{hostId}' failed - {e.Message}");
                failed++;
            }
        }

        var removed = RemoveOrphans(folder, index);
        WriteIndex(folder, index, kept);
        CotiHostMeshes.Reload();

        logger.Info(
            $"[COTI] meshes: {converted} converted, {unchanged} unchanged, {removed} removed, "
            + $"{failed} failed, {noBundle} without a bundle");
    }

    /// <summary>Resolved hosts that have no shipped mesh, with the flip bone their device names.</summary>
    private IEnumerable<(string HostId, string? AnchorBone)> HostsNeedingMesh(
        Dictionary<string, CotiHostMeshes.MeshEntry> shipped)
    {
        var seen = new HashSet<string>();
        // A fusion goggle is never posed, so the mount editor needs no mesh of it.
        foreach (var device in deviceStore.Current.ResolvedDevices.Where(d => !d.Fusion))
        {
            foreach (var host in device.Hosts)
            {
                if (host?.Id is null || !seen.Add(host.Id) || shipped.ContainsKey(host.Id))
                {
                    continue;
                }

                yield return (host.Id, device.Mount?.AnchorBone);
            }
        }
    }

    /// <summary>The item's own prefab path, which names its bundle.</summary>
    private string? PrefabFor(string hostId)
    {
        if (!templateTable.Items.TryGetValue(new MongoId(hostId), out var item))
        {
            return null;
        }

        var prefab = item.Properties?.Prefab?.Path;
        return string.IsNullOrWhiteSpace(prefab) ? null : prefab;
    }

    /// <summary>A bundle key's file: a mod's, else the game client's beside this server. Null when neither has it.</summary>
    private string? BundleAt(string prefab)
    {
        return FromManifest(prefab) ?? FromModFolders(prefab) ?? FromGameClient(prefab);
    }

    /// <summary>
    /// The game's own bundles, for a VANILLA host the mod ships no mesh for.
    ///
    /// Both sources above only ever look inside mods, on the assumption that a host without a
    /// shipped mesh must have been added by one. Retail broke that by shipping an NVG newer than
    /// this mod's mesh set, which is vanilla and therefore in no mod folder at all.
    ///
    /// Found by position rather than configured: the client sits beside the server folder on a
    /// combined install and is simply absent on a split one, where this returns null and the
    /// caller logs it. Prefab paths are already relative to the Windows bundle root, so they map
    /// across with no rewriting.
    /// </summary>
    private string? FromGameClient(string prefab)
    {
        var relative = prefab.Replace('/', Path.DirectorySeparatorChar);
        var cwd = Directory.GetCurrentDirectory();

        foreach (var root in new[] { cwd, Directory.GetParent(cwd)?.FullName })
        {
            if (root is null)
            {
                continue;
            }

            var candidate = Path.Combine(
                root, "EscapeFromTarkov_Data", "StreamingAssets", "Windows", relative);

            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// A mod prefab drawn with a game model the server has no bundle for (ISB's GPNVG-18 uses the game's own) takes the
    /// mesh shipped for that model, matched by the dependency's file name.
    /// </summary>
    private static CotiHostMeshes.MeshEntry? ShippedModelOf(
        IEnumerable<string> dependencies, Dictionary<string, CotiHostMeshes.MeshEntry> shipped)
    {
        var slugs = dependencies.Select(CotiHostMeshBuilder.SlugFor).ToHashSet();
        return shipped.Values.FirstOrDefault(e => slugs.Contains(e.Slug));
    }

    /// <summary>SPT's own registry, which names the owning mod outright. Populated before this runs.</summary>
    private string? FromManifest(string prefab)
    {
        var info = bundleLoader.GetBundle(prefab);
        if (info is null)
        {
            return null;
        }

        var path = Path.Combine(Directory.GetCurrentDirectory(), info.ModPath, "bundles", info.FileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Mods ship bundles their manifest never lists, so a miss above is not the answer.</summary>
    private string? FromModFolders(string prefab)
    {
        var relative = prefab.Replace('/', Path.DirectorySeparatorChar);
        var modsRoot = Directory.GetParent(
            modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()))?.FullName;
        if (modsRoot is null)
        {
            return null;
        }

        foreach (var mod in Directory.EnumerateDirectories(modsRoot))
        {
            var candidate = Path.Combine(mod, "bundles", relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool FilesPresent(CotiHostMeshes.MeshEntry entry, params string[] folders)
    {
        return CotiHostMeshBuilder.FilesFor(entry).All(f => folders.Any(d => File.Exists(Path.Combine(d, f))));
    }

    private static Dictionary<string, CotiHostMeshes.MeshEntry> ReadIndex(string folder)
    {
        var path = Path.Combine(folder, "index.json");
        if (!File.Exists(path))
        {
            return new Dictionary<string, CotiHostMeshes.MeshEntry>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, CotiHostMeshes.MeshEntry>>(
                File.ReadAllText(path)) ?? new Dictionary<string, CotiHostMeshes.MeshEntry>();
        }
        catch (Exception)
        {
            // Unreadable means empty: shipped hosts get converted, cached hosts get rebuilt.
            return new Dictionary<string, CotiHostMeshes.MeshEntry>();
        }
    }

    private static Dictionary<string, Source> ReadSources(string folder)
    {
        var path = Path.Combine(folder, "sources.json");
        if (!File.Exists(path))
        {
            return new Dictionary<string, Source>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Source>>(File.ReadAllText(path))
                   ?? new Dictionary<string, Source>();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Dictionary<string, Source>();
        }
    }

    /// <summary>Deletes glb files this folder no longer has an entry for. Generated folder only.</summary>
    private static int RemoveOrphans(string folder, Dictionary<string, CotiHostMeshes.MeshEntry> index)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in index.Values)
        {
            foreach (var file in CotiHostMeshBuilder.FilesFor(entry))
            {
                wanted.Add(file);
            }
        }

        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.glb"))
        {
            if (wanted.Contains(Path.GetFileName(file)))
            {
                continue;
            }

            File.Delete(file);
            removed++;
        }

        return removed;
    }

    private static void WriteIndex(
        string folder, Dictionary<string, CotiHostMeshes.MeshEntry> index, Dictionary<string, Source> sources)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(Path.Combine(folder, "index.json"), JsonSerializer.Serialize(index, options));
        File.WriteAllText(Path.Combine(folder, "sources.json"), JsonSerializer.Serialize(sources, options));
    }
}
