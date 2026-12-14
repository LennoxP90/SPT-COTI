using Coti.Shared;
using Xunit;

public class CotiDeviceMergeTests
{
    private static CotiParsedFile File(string path, string device, params string[] hostIds)
    {
        var d = new CotiDeviceFile
        {
            Schema = 1,
            Device = device,
            DisplayName = device,
            Tuned = true,
            Mask = new CotiMaskBlock { CenterX = 0.5f, CenterY = 0.5f, Radius = 0.27f, Feather = 0.01f },
            Mount = new CotiMountBlock { Scale = 1f },
        };
        foreach (var id in hostIds)
            d.Hosts.Add(new CotiHostRef { Id = id });
        return new CotiParsedFile { Path = path, Device = d };
    }

    private static CotiParsedFile Requiring(string path, string device, string requires, params string[] hostIds)
    {
        var f = File(path, device, hostIds);
        f.Device!.Requires = requires;
        return f;
    }

    [Fact]
    public void ADeviceWhoseRequiredModIsAbsentLeavesItsHostsFreeForAnotherFile()
    {
        // If a device cannot be used, whatever else covers that host must be free to.
        //
        // "a-gated" sorts before "z-fallback", so without gating before the host claim the gated
        // device would win the host, the fallback would be warned off as a duplicate, and the gate
        // would then drop the winner, leaving the host covered by nothing.
        var r = CotiDeviceMerge.Merge(
            new[]
            {
                Requiring("a-gated.json", "gated", "com.absent.mod", "H1"),
                File("z-fallback.json", "fallback", "H1"),
            },
            new[] { "com.present.mod" });

        Assert.Single(r.Devices);
        Assert.Equal("fallback", r.Devices[0].Device);
        Assert.Empty(r.Warnings);
        Assert.Contains(r.Notes, n => n.Contains("com.absent.mod"));
    }

    [Fact]
    public void ADeviceWhoseRequiredModIsLoadedKeepsItsHosts()
    {
        var r = CotiDeviceMerge.Merge(
            new[] { Requiring("a.json", "chimera", "com.present.mod", "H1") },
            new[] { "COM.PRESENT.MOD" });   // case-insensitive, as the log prints it either way

        Assert.Single(r.Devices);
        Assert.Equal("chimera", r.Devices[0].Device);
        Assert.Empty(r.Notes);
    }

    [Fact]
    public void WithNoLoadedModListNothingIsGated()
    {
        // Merge is called this way by the tests above and by anything that has no server context;
        // a null list must not drop every device that declares a requirement.
        var r = CotiDeviceMerge.Merge(new[] { Requiring("a.json", "chimera", "com.absent.mod", "H1") });

        Assert.Single(r.Devices);
        Assert.Empty(r.Notes);
    }

    private static CotiParsedFile Untuned(string path, string device, params string[] hostIds)
    {
        var f = File(path, device, hostIds);
        f.Device!.Tuned = false;
        return f;
    }

    [Fact]
    public void AMeasuredPoseBeatsAnAutoDiscoveredStubWhateverTheFileNames()
    {
        // A player runs with a host mod but no addon, so auto-discovery writes a seeded stub to the
        // folder root. The addon, installed later, lives in a subfolder. Both files claim the host.
        //
        // Sorted by path, "nvg_dtnvg.json" comes before "wtt-cag/dtnvs.json", so ordering by path
        // alone would hand the host to the stub and ignore the measured pose.
        var r = CotiDeviceMerge.Merge(new[]
        {
            Untuned("nvg_dtnvg.json", "nvg_dtnvg", "H1"),
            File("wtt-cag/dtnvs.json", "dtnvs", "H1"),
        });

        Assert.Single(r.Devices);
        Assert.Equal("dtnvs", r.Devices[0].Device);
        Assert.True(r.Devices[0].Tuned);
    }

    [Fact]
    public void TheSupersededStubIsANoteNotAWarning()
    {
        // Installing an addon over a stub is the intended workflow, so it must not look like a
        // fault, but it is reported because the stub is now unused.
        var r = CotiDeviceMerge.Merge(new[]
        {
            Untuned("nvg_dtnvg.json", "nvg_dtnvg", "H1"),
            File("wtt-cag/dtnvs.json", "dtnvs", "H1"),
        });

        Assert.Empty(r.Warnings);
        Assert.Contains(r.Notes, n => n.Contains("superseded") && n.Contains("nvg_dtnvg.json"));
    }

    [Fact]
    public void TwoTunedDevicesClashingIsStillAWarning()
    {
        // Two measured poses for one host is a real conflict a human has to resolve, and path
        // order still decides it deterministically.
        var r = CotiDeviceMerge.Merge(new[]
        {
            File("z-second.json", "second", "H1"),
            File("a-first.json", "first", "H1"),
        });

        Assert.Single(r.Devices);
        Assert.Equal("first", r.Devices[0].Device);
        Assert.Contains(r.Warnings, w => w.Contains("z-second.json"));
    }

    [Fact]
    public void TwoUntunedStubsStillResolveByPath()
    {
        var r = CotiDeviceMerge.Merge(new[]
        {
            Untuned("z.json", "z", "H1"),
            Untuned("a.json", "a", "H1"),
        });

        Assert.Single(r.Devices);
        Assert.Equal("a", r.Devices[0].Device);
    }

    [Fact]
    public void MergesDistinctDevices()
    {
        var r = CotiDeviceMerge.Merge(new[] { File("a.json", "pvs14", "111"), File("b.json", "gpnvg", "222") });

        Assert.Equal(2, r.Devices.Count);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void DuplicateDeviceNameKeepsTheFirstSortedPathAndWarns()
    {
        // Sorted by path, so "a.json" wins over "z.json" deterministically. Input order must not
        // decide the outcome, so results are reproducible across filesystems that enumerate
        // differently.
        var r = CotiDeviceMerge.Merge(new[] { File("z.json", "pvs14", "222"), File("a.json", "pvs14", "111") });

        Assert.Single(r.Devices);
        Assert.Equal("111", r.Devices[0].Hosts[0].Id);
        Assert.Contains(r.Warnings, w => w.Contains("pvs14") && w.Contains("z.json"));
    }

    [Fact]
    public void DuplicateHostIdAcrossDevicesDropsTheLoserAndWarns()
    {
        // One id cannot have two poses. The whole losing file is dropped along with the clashing
        // entry, because a file claiming another file's host is not trustworthy.
        var r = CotiDeviceMerge.Merge(new[] { File("a.json", "pvs14", "111"), File("b.json", "clone", "111") });

        Assert.Single(r.Devices);
        Assert.Equal("pvs14", r.Devices[0].Device);
        Assert.Contains(r.Warnings, w => w.Contains("111"));
    }

    [Fact]
    public void AMalformedFileSkipsItselfOnly()
    {
        var broken = new CotiParsedFile { Path = "bad.json", Device = null, ParseError = "unexpected token" };
        var r = CotiDeviceMerge.Merge(new[] { broken, File("a.json", "pvs14", "111") });

        Assert.Single(r.Devices);
        Assert.Contains(r.Warnings, w => w.Contains("bad.json") && w.Contains("unexpected token"));
    }

    [Fact]
    public void AnUnknownSchemaSkipsTheFileRatherThanBindingDefaults()
    {
        var f = File("future.json", "whatever", "111");
        f.Device!.Schema = 2;
        var r = CotiDeviceMerge.Merge(new[] { f });

        Assert.Empty(r.Devices);
        Assert.Contains(r.Warnings, w => w.Contains("schema"));
    }

    [Fact]
    public void ANonPositiveMaskRadiusSkipsTheFile()
    {
        // A non-positive radius draws no circle, which reads as COTI being broken rather
        // than as a bad file. Catch it at load, where it can be named.
        var f = File("flat.json", "flat", "111");
        f.Device!.Mask.Radius = 0f;
        var r = CotiDeviceMerge.Merge(new[] { f });

        Assert.Empty(r.Devices);
        Assert.Contains(r.Warnings, w => w.Contains("flat.json"));
    }

    [Fact]
    public void ANullHostsListSkipsTheFileInsteadOfThrowing()
    {
        // An explicit "hosts": null in a hand-edited file overwrites the property
        // initialiser, so the guard cannot rely on construction. Merge throwing here would
        // take down the whole table over one bad file, which the skips-itself-only contract
        // forbids.
        var f = File("nullhosts.json", "broken", "111");
        f.Device!.Hosts = null!;

        var r = CotiDeviceMerge.Merge(new[] { f });

        Assert.Empty(r.Devices);
        Assert.Contains(r.Warnings, w => w.Contains("nullhosts.json"));
    }

    [Fact]
    public void AnEmptyHostsListSkipsTheFileToo()
    {
        // Empty is as useless as null: nothing can mount the device, and it would otherwise
        // vanish at resolve time with no line naming the file. It is also what a published
        // "hosts": null or "hosts": [null] arrives as, since the DTO substitutes rather than
        // throwing on the ungated publish route.
        var f = File("nohosts.json", "broken", "111");
        f.Device!.Hosts.Clear();

        var r = CotiDeviceMerge.Merge(new[] { f });

        Assert.Empty(r.Devices);
        Assert.Contains(r.Warnings, w => w.Contains("nohosts.json"));
    }

    [Fact]
    public void ANullHostEntrySkipsThatEntryInsteadOfThrowing()
    {
        // A hand-edited "hosts": [null, {...}] deserialises to a list containing a null entry.
        // Both the clash scan and the registration loop walk Hosts, so a null entry must not
        // throw in either one. The entry is skipped and the rest of the file kept.
        var f = File("nullentry.json", "pvs14", "111");
        f.Device!.Hosts.Add(null!);

        var r = CotiDeviceMerge.Merge(new[] { f });

        Assert.Single(r.Devices);
        Assert.Equal("pvs14", r.Devices[0].Device);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void SlotNameMatchesTheTransformTheClientCreates()
    {
        // Pins the literal rather than the constant, so a change to the constant cannot quietly
        // change what the client and server agree the slot is called.
        Assert.Equal("mod_coti", CotiIds.ModSlotName);
    }

    [Fact]
    public void AMultiTubeFileWithABrokenTubeStillLoadsAndTheWarningNamesTheFile()
    {
        // Merge validates the tubes of every file it keeps: the broken tube goes, the device and its layout stay.
        var f = File("addons/c11/chimera.json", "chimera", "H1");
        f.Device!.Layout = "quad";
        f.Device.Tubes = new Dictionary<string, CotiTube>
        {
            ["tube_1"] = new CotiTube { Mount = new CotiMountBlock { AnchorBone = "axis_3", Scale = 1f } },
            ["tube_9"] = new CotiTube { Mount = new CotiMountBlock { Scale = 1f } },
        };

        var r = CotiDeviceMerge.Merge(new[] { f });

        var device = Assert.Single(r.Devices);
        Assert.Equal("quad", device.Layout);
        Assert.Equal(new[] { "tube_1" }, device.Tubes!.Keys.ToArray());
        var warning = Assert.Single(r.Warnings);
        Assert.StartsWith("addons/c11/chimera.json: tube \"tube_9\"", warning);
    }

    [Fact]
    public void AV1FileMergesExactlyAsBefore()
    {
        var r = CotiDeviceMerge.Merge(new[] { File("vanilla_pvs14.json", "vanilla_pvs14", "H1") });

        var device = Assert.Single(r.Devices);
        Assert.Null(device.Layout);
        Assert.Null(device.Tubes);
        Assert.False(device.IsMultiTube);
        Assert.Empty(r.Warnings);
        Assert.Empty(r.Notes);
    }

    [Theory]
    [InlineData("com.lennoxp90.armory")]
    [InlineData("com.c11.truenorth4")]
    public void ThePublicAndTheArmoryCopyOfADeviceShareItsIdWithoutConflict(string loadedGuid)
    {
        // The local Armory addon repeats every public addon device under the same id, so saved settings carry over.
        // Only one host mod is ever loaded, and the gate drops the other copy before it claims the id or the host.
        var r = CotiDeviceMerge.Merge(
            new[]
            {
                Requiring("addons-local/armory/com.c11.truenorth4_dtnvs.json", "com.c11.truenorth4_dtnvs", "com.lennoxp90.armory", "H1"),
                Requiring("addons/c11-true-north/com.c11.truenorth4_dtnvs.json", "com.c11.truenorth4_dtnvs", "com.c11.truenorth4", "H1"),
            },
            new[] { loadedGuid });

        Assert.Empty(r.Warnings);
        Assert.Equal(loadedGuid, Assert.Single(r.Devices).Requires);
        Assert.Single(r.Notes);

        var resolved = CotiHostResolver.Resolve(r, new ItemsWith("H1"), new HashSet<string> { loadedGuid });
        Assert.Empty(resolved.Warnings);
        Assert.Equal(loadedGuid, resolved.ByHostId["H1"].Device.Requires);
    }

    private sealed class ItemsWith : ICotiItemView
    {
        private readonly HashSet<string> _ids;
        public ItemsWith(params string[] ids) { _ids = new HashSet<string>(ids); }
        public bool Exists(string id) => _ids.Contains(id);
        public string? PrefabPath(string id) => null;
        public string? ParentOf(string id) => null;
        public IEnumerable<string> AllIds() => _ids;
    }
}
