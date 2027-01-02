using System.Reflection;
using Microsoft.Extensions.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using WTTServerCommonLib;
using HarmonyLib;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Extensions;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

using DriveRequest = SPTarkov.Server.Core.Models.Eft.Quests.HandoverQuestRequestData;
using DriveQuest = SPTarkov.Server.Core.Models.Eft.Common.Tables.Quest;
using DriveConditions = SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestConditionTypes;
using DriveCondition = SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestCondition;
using DriveItem = SPTarkov.Server.Core.Models.Eft.Common.Tables.Item;
using DrivePin = SPTarkov.Server.Core.Models.Eft.Common.Tables.PinLockState;

namespace SpreadTheSignal;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.xicarus.spreadthesignal";
    public string Name { get; init; } = "SpreadTheSignal";
    public string Author { get; init; } = "xicarus";
    public List<string>? Contributors { get; init; } = [];
    public Version Version { get; init; } = new("1.0.1");
    public Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; } = [];
    public Dictionary<string, Range>? ModDependencies { get; init; } = new()
    {
        {
            "com.wtt.commonlib",
            new Range(">=4.0.0")
        }
    };
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
}

[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class Plugin(WTTServerCommonLib.WTTServerCommonLib wttCommon, ILogger<Plugin> log) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var assembly = Assembly.GetExecutingAssembly();
        await wttCommon.CustomItemServiceExtended.CreateCustomItems(assembly);
        await wttCommon.CustomHideoutRecipeService.CreateHideoutRecipes(assembly);
        await wttCommon.CustomQuestService.CreateCustomQuests(assembly); // Mechanic's Spread the Signal line (quests.py)
        await wttCommon.CustomLootspawnService.CreateCustomLootSpawns(assembly); // the P1S and the AMS on the maps (printer_spawns.py)
        log.LogInformation("Spread the Signal 1.0.1 loaded core items, recipes and quests");
        await wttCommon.CustomAssortSchemeService.CreateCustomAssortSchemes(assembly); // vanilla items at traders (the bare AUG stocks: nylaug_server.py)
    }
}

// Virtual trigger slots. Install after the other item and compatibility passes.
// The matching client restricts the second mode to the selected item in this slot.
[Injectable(TypePriority = int.MaxValue - 72)]
public class TriggerSlots(TemplateTable templates, ILogger<TriggerSlots> log) : IOnLoad
{
    const string Safety = "cc8e149704f0d259f4915ae8", Kicker = "b8321d69d5b27e7dd8ed1ce9";
    const string SlotName = "mod_trigger";
    // Exact hosts only. The two initial slot IDs are fixed, the rest are stable per host.
    static readonly Dictionary<string, string> Vanilla = new()
    {
        ["5c07c60e0db834002330051f"] = "9b159147f1e790748b44f020",
        ["5d43021ca4b9362eab4b5e25"] = "3f1e7ae4848d32be9fb03ba0",
        ["5df8ce05b11454561e39243b"] = "24d7a9b9e76552d231137177",
        ["6932abeb5403890d0c09c926"] = "9500bb6a85d03b26d2f1bb84",
        ["60339954d62c9b14ed777c06"] = "ce80cb8e5f89c96bc085c34a",
        ["59e6152586f77473dc057aa1"] = "7046fde6add089b684dd6885",
        ["59e6687d86f77411d949b251"] = "fc3f04b79a474307766ba2bd",
        ["628b5638ad252a16da6dd245"] = "cd5aa1fde8d81c4eb36bf3d6",
        ["628b9c37a733087d0d7fe84b"] = "cfd90ceb5717544be9676c9b",
        ["59f9cabd86f7743a10721f46"] = "5867d57e8ebaf63b31312cbf",
        ["5c501a4d2e221602b412b540"] = "176eb3f414e90b1e0b4c23cf",
    };
    static readonly string[] Printed =
    [
        "f67afba70527c1e218aae045",
        "a75fe70c77696ba51d4419e9",
        "a83411c646e8a1a8652f603e",
        "c603967716a93a32f05e2820"
    ];
    public Task OnLoadAsync(CancellationToken cancellationToken = default)
    {
        var safety = new MongoId(Safety);
        var kicker = new MongoId(Kicker);
        foreach (var id in new[]
        {
            safety,
            kicker
        }

        )
            if (!templates.Items.TryGetValue(id, out var part) || part.Parent.ToString() != "5a74651486f7744e73386dd1")
                throw new InvalidOperationException($"Printer trigger item {id} missing or wrong class. Check the installed item database.");
        int fitted = 0;
        var allowed = Vanilla.Keys.Concat(Printed).ToHashSet();
        foreach (var key in allowed)
        {
            if (!templates.Items.TryGetValue(new MongoId(key), out var item) || item.Properties == null)
                throw new InvalidOperationException($"Printer trigger host {key} is missing.");
            var props = item.Properties;
            var slots = (props.Slots ?? []).ToList();
            var old = slots.SingleOrDefault(s => s.Name == SlotName);
            string? expected = Vanilla.GetValueOrDefault(key);
            // Preserve occupied slots and weapons with existing conversions.
            if (expected != null
                && (old != null && old.Id.ToString() != expected
                    || old == null && props.WeapFireType?.SetEquals(["single"]) != true))
            {
                log.LogWarning("xicarus: another mod changed the trigger or modes of {Host}. Skipping this host", key);
                continue;
            }

            if (expected == null && (old == null || old.Parent != item.Id))
                throw new InvalidOperationException($"Wrong printed trigger slot for {key}.");
            var filter = new HashSet<MongoId>
            {
                safety,
                kicker
            };
            var slot = new SPTarkov.Server.Core.Models.Eft.Common.Tables.Slot
            {
                Id = old?.Id ?? new MongoId(expected!),
                Parent = item.Id,
                Name = SlotName,
                Prototype = "55d30c4c4bdc2db4468b457e",
                Required = false,
                MergeSlotWithChildren = false,
                Properties = new()
                {
                    Filters = [new()
                    {
                        Filter = filter,
                        Shift = 0
                    }

                    ]
                }
            };
            if (old == null)
                slots.Add(slot);
            else
                slots[slots.IndexOf(old)] = slot;
            // Some mods create a shallow copy of a template. Do not give that copy our slot or modes.
            item.Properties = props with
            {
                Slots = slots,
                WeapFireType = ["single", "fullauto"]
            };
            fitted++;
        }

        // Clean up clones of a printed host made before this late pass. Retain
        // unrelated trigger choices and never change another gun's firing modes.
        foreach (var item in templates.Items.Values)
        {
            if (allowed.Contains(item.Id.ToString()) || item.Properties?.Slots is not { } equipped)
                continue;
            var slots = equipped.ToList();
            bool changed = false;
            for (int i = slots.Count - 1; i >= 0; --i)
            {
                var slotS = slots[i];
                if (slotS.Name != SlotName
                    || slotS.Properties?.Filters is not { } filters
                    || !filters.Any(f => f.Filter.Contains(safety) || f.Filter.Contains(kicker)))
                    continue;
                var keep = filters.Select(f => f with { Filter = f.Filter.Where(id => id != safety && id != kicker).ToHashSet() }).Where(f => f.Filter.Count
                    > 0).ToList();
                if (keep.Count == 0)
                    slots.RemoveAt(i);
                else
                    slots[i] = slotS with
                    {
                        Properties = slotS.Properties with
                        {
                            Filters = keep
                        }
                    };
                changed = true;
            }

            if (changed)
                item.Properties = item.Properties with
                {
                    Slots = slots
                };
        }

        log.LogInformation("xicarus: configured {Count} optional trigger slots", fitted);
        return Task.CompletedTask;
    }
}

// The Orca's pistol grip is printed into the lower: its grip slot holds only the printed TPU clamp covers and
// may stay empty. Run after every mod has loaded, since grip packs add their grips to every mod_pistol_grip slot.
[Injectable(TypePriority = int.MaxValue - 100)]
public class OrcaGrip(TemplateTable templates, ILogger<OrcaGrip> log) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var covers = new MongoId("7163dc53b7ea3fa607bad126");
        if (!templates.Items.ContainsKey(covers))
            return Task.CompletedTask;
        var n = 0;
        foreach (var item in templates.Items.Values)
        {
            if (item.Properties?.Prefab?.Path is not string path
                || !path.StartsWith("xicarus_orca/weapon_orca")
                || item.Properties.Slots is null)
                continue;
            foreach (var slot in item.Properties.Slots)
            {
                if (slot.Name != "mod_pistol_grip")
                    continue;
                slot.Required = false;
                foreach (var slotFilter in slot.Properties!.Filters!)
                    slotFilter.Filter = [covers];
                n++;
            }
        }

        log.LogInformation("xicarus: Orca grip slots reset to TPU covers only ({N})", n);
        return Task.CompletedTask;
    }
}

// Extend compatible slots after all weapons and barrels have loaded.
[Injectable(TypePriority = int.MaxValue - 98)]
public class PhysicalFits(TemplateTable templates, ILogger<PhysicalFits> log) : IOnLoad
{
    static readonly (string[] Slots, string[] Near, string[] Add)[] Rules =
    {
        (
            new[] { "mod_stock", "mod_stock_000", "mod_stock_001", "mod_stock_002" },
            new[] { "5649be884bdc2d79388b4577" },
            new[] { "ff10658a6896d83bfec7fb3e" }),
        (
            new[] { "mod_muzzle" },
            new[] { "5a9fbb84a2750c00137fa685" },
            new[] { "6ad3271e730fb296804bba37", "a637de44035baf0dde8a25f9", "c34880599acab064aacd2777" }),
        (
            new[] { "mod_muzzle" },
            new[] { "5a32a064c4a28200741e22de", "544a38634bdc2d58388b4568" },
            new[] { "787e0aff6d14a6748348dd96", "a0ff8c6a755cb2e5836f6c02", "8512ce5aa527d3888cd8b7d1" }),
        (new[] { "mod_muzzle" }, new[] { "544a38634bdc2d58388b4568" }, new[] { "027336ab7c797cf8dfc13a32" }),
        (new[] { "mod_muzzle" }, new[] { "5fbe7618d6fa9c00c571bb6c" }, new[] { "c34880599acab064aacd2777" }),
        (
            new[] { "mod_stock", "mod_stock_000", "mod_stock_001", "mod_stock_002" },
            new[] { "5d135e83d7ad1a21b83f42d8", "5d44069ca4b9361ebd26fc37", "617154aa1cb55961fa0fdb3b" },
            new[] { "15521039c43621b383e81aaf" }),
        (
            new[] { "mod_muzzle" },
            new[]
            {
                "=50b4c3f68a76338509eb220b",
                "=55d35ee94bdc2d61338b4568",
                "=55d3632e4bdc2d972f8b4569",
                "=587de4282459771bca0ec90b",
                "=5894a2c386f77427140b8342",
                "=59984ab886f7743e98271174",
                "=59f9cabd86f7743a10721f46",
                "=5a6b5b8a8dc32e001207faf3",
                "=5a6b5e468dc32e001207faf5",
                "=5a6b5ed88dc32e000c52ec86",
                "=5ac66cb05acfc40198510a10",
                "=5ac66d015acfc400180ae6e4",
                "=5bb20d92d4351e00853263eb",
                "=5bb20d9cd4351e00334c9d8a",
                "=5bb20da5d4351e0035629dbf",
                "=5bb20dadd4351e00367faeff",
                "=5c0000c00db834001a6697fc",
                "=5c0e2f94d174af029f650d56",
                "=5c48a2852e221602b21d5923",
                "=5c5db5852e2216003a0fe71a",
                "=5c5db5962e2216000e5e46eb",
                "=5c5db5b82e2216003a0fe71d",
                "=5c5db5c62e22160012542255",
                "=5c6d85e02e22165df16b81f4",
                "=5cadc1c6ae9215000f2775a4",
                "=5d440b93a4b9364276578d4b",
                "=5d440b9fa4b93601354d480c",
                "=5fbbc366ca32ed67276c1557",
                "=5fbbc383d5cb881a7363194a",
                "=602a95fe4e02ce1eaa358729",
                "=603372b4da11d6478d5a07ff",
                "=603372d154072b51b239f9e1",
                "=603372f153a60014f970616d",
                "=603373004e02ce1eaa358814",
                "=6183fc15d3a39d50044c13e9",
                "=6183fd911cb55961fa0fdce9",
                "=6183fd9e8004cc50514c358f",
                "=622b379bf9cfc87d675d2de5",
                "=622b3858034a3e17ad0b81f5",
                "=622b38c56762c718e457e246",
                "=630f27f04f3f6281050b94d7",
                "=63d3ce0446bd475bcb50f55f",
                "=63d3d44a2a49307baf09386d",
                "=680f87118c5d2ff9020005cd",
                "=6810d2c6485a5ea11b01e3ad",
                "=68a63ac58e1fe612970728f2",
                "=68a86bd51d1284a8e20e39d5",
                "=68caaa93269e10396503acf6",
                "=68caabc3f42a4476cf0be2a6",
                "=6a15b1fdbf497aade1003af2",
                "=6a3cea4494a96a17e00c4b69",
                "=723984ff7b044c9c52b61e34",
                "=7a911cdc2a0bfe9e1140732f",
                "=a8abaa0a185b29dff65a4038",
                "=cdad2576b16e9497fce35062",
                "=f3cd8dc9cc46be48bfa7f2af"
            },
            new[] { "929e961f64a015c34b7f926b" }),
        (new[] { "mod_nvg" }, new[] { "=5a16b8a9fcdbcb00165aa6ca" }, new[] { "0e186aea34c10567558c07f3" })
    };

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var n = 0;
        foreach (var(slots, near, add)in Rules)
        {
            var nearIds = near.Where(x => x[0] != '=').Select(x => new MongoId(x)).ToList();
            var hosts = near.Where(x => x[0] == '=').Select(x => new MongoId(x[1..])).ToList(); // "=id": that host itself
            var addIds = add.Select(x => new MongoId(x)).Where(x => templates.Items.ContainsKey(x)).ToList();
            foreach (var item in templates.Items.Values)
                foreach (var slot in item.Properties?.Slots ?? [])
                    if (slot.Name != null && slots.Contains(slot.Name))
                        foreach (var slotFilter in slot.Properties?.Filters ?? [])
                            if (slotFilter.Filter != null && (hosts.Contains(item.Id) || nearIds.Any(slotFilter.Filter.Contains)))
                                foreach (var id in addIds)
                                    if (id != item.Id && slotFilter.Filter.Add(id))
                                        n++;
        }

        log.LogInformation("xicarus: printed parts added to {N} slot entries they physically fit", n);
        return Task.CompletedTask;
    }
}

// The hideout weapon stands (WeaponStand_Stash_1..3) list the guns they take by template: every gun this mod and its
// .22 guns add (their prefabs live in xicarus_* bundles) goes on that list, after every mod has loaded.
[Injectable(TypePriority = int.MaxValue - 94)]
public class RackGuns(TemplateTable templates, ILogger<RackGuns> log) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var guns = templates.Items.Values
            .Where(i => i.Properties?.Prefab?.Path is string text
                && text.StartsWith("xicarus_")
                && i.Properties.WeapClass != null
                && i.Properties.Chambers != null)
            .Select(i => i.Id)
            .ToList();
        var n = 0;
        var stands = templates.Items.Values.Where(i => i.Name != null && i.Name.StartsWith("WeaponStand_Stash")).ToList();
        log.LogInformation(
            "xicarus: weapon stands {S}, grids {G}",
            stands.Count,
            stands.Sum(x => x.Properties?.Grids?.Count() ?? -1));
        foreach (var stand in stands)
            foreach (var grid in stand.Properties?.Grids ?? [])
                foreach (var gridFilter in grid.Properties?.Filters ?? [])
                {
                    if (gridFilter.Filter is null)
                        continue;
                    foreach (var id in guns)
                        if (!gridFilter.Filter.Contains(id))
                        {
                            gridFilter.Filter.Add(id);
                            n++;
                        }
                }

        log.LogInformation("xicarus: {G} printed guns on the weapon stands ({N} filter entries)", guns.Count, n);
        return Task.CompletedTask;
    }
}

// Three trophy slots on the 3D printer (hideout customization, Items tab): Benchies only, from printer level 1.
// Apply the printer filter after general figurine filters have loaded.
[Injectable(TypePriority = int.MaxValue - 90)]
public class PrinterTrophies(TemplateTable templates, HideoutTable hideout, JsonUtil json, ILogger<PrinterTrophies> log) : IOnLoad
{
    static readonly MongoId Stash = new("673c7b00cbf4b984b5099181"); // the hideout customization stash
    static readonly string[] Benchies =
    {
        "df8b29c28d117e5b9606398f"
    };
    static readonly string[] SlotIds =
    {
        "6a7e0000aa00000000000011",
        "6a7e0000aa00000000000012",
        "6a7e0000aa00000000000013"
    };
    static readonly string[] EntryIds =
    {
        "6a7e0000aa00000000000021",
        "6a7e0000aa00000000000022",
        "6a7e0000aa00000000000023"
    };
    static readonly string[] CondIds =
    {
        "6a7e0000aa00000000000031",
        "6a7e0000aa00000000000032",
        "6a7e0000aa00000000000033"
    };

    T Clone<T>(T x) => json.Deserialize<T>(json.Serialize(x))!;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!templates.Items.TryGetValue(Stash, out var stash) || stash.Properties?.Slots is not { } slots)
            return Task.CompletedTask;
        var proto = slots.FirstOrDefault(s => s.Name?.StartsWith("Statuette_") ?? false);
        var entryProto = hideout.Customisation.Slots?.FirstOrDefault(s => s.Type == "statuetteSlot");
        if (proto == null || entryProto == null)
            return Task.CompletedTask;
        var list = slots.ToList();
        list.RemoveAll(s => s.Name?.StartsWith("Statuette_Printer_") ?? false);
        hideout.Customisation.Slots!.RemoveAll(s => s.SlotId?.StartsWith("Statuette_Printer_") ?? false);
        for (var i = 0; i < 3; i++)
        {
            var name = "Statuette_Printer_" + (i + 1);
            var slot = Clone(proto);
            slot.Id = new MongoId(SlotIds[i]);
            slot.Name = name;
            slot.Required = false;
            foreach (var slotFilter in slot.Properties!.Filters!)
                slotFilter.Filter = Benchies.Select(b => new MongoId(b)).ToHashSet();
            list.Add(slot);
            var entry = Clone(entryProto);
            entry.Id = EntryIds[i];
            entry.SlotId = name;
            entry.SystemName = name;
            entry.AreaTypeId = PrinterArea.Number;
            entry.Index = i;
            entry.IsEnabled = true;
            foreach (var questCondition in entry.Conditions ?? new())
            {
                questCondition.Id = new MongoId(CondIds[i]);
                questCondition.AreaType = (SPTarkov.Server.Core.Models.Enums.Hideout.HideoutAreas)PrinterArea.Number;
                questCondition.Value = 1;
                questCondition.CompareMethod = ">=";
            }

            hideout.Customisation.Slots.Add(entry);
        }

        // a poster slot on the back of the level 4 store shelf (any poster, as the vanilla poster slots)
        var pproto = slots.FirstOrDefault(s => s.Name?.StartsWith("Poster_") ?? false);
        var pentry = hideout.Customisation.Slots?.FirstOrDefault(s => s.Type == "posterSlot");
        list.RemoveAll(s => s.Name?.StartsWith("Poster_Printer_") ?? false);
        hideout.Customisation.Slots!.RemoveAll(s => s.SlotId?.StartsWith("Poster_Printer_") ?? false);
        if (pproto != null && pentry != null)
        {
            const string name = "Poster_Printer_1";
            var slot = Clone(pproto);
            slot.Id = new MongoId("6a7e0000aa00000000000014");
            slot.Name = name;
            slot.Required = false;
            list.Add(slot);
            var entry = Clone(pentry);
            entry.Id = "6a7e0000aa00000000000024";
            entry.SlotId = name;
            entry.SystemName = name;
            entry.AreaTypeId = PrinterArea.Number;
            entry.Index = 0;
            entry.IsEnabled = true;
            foreach (var questCondition in entry.Conditions ?? new())
            {
                questCondition.Id = new MongoId("6a7e0000aa00000000000034");
                questCondition.AreaType = (SPTarkov.Server.Core.Models.Enums.Hideout.HideoutAreas)PrinterArea.Number;
                questCondition.Value = 4;
                questCondition.CompareMethod = ">=";
            }

            hideout.Customisation.Slots.Add(entry);
        }

        stash.Properties.Slots = list;
        log.LogInformation("xicarus: 3 trophy slots and a poster slot on the 3D printer");
        return Task.CompletedTask;
    }
}

// The independent 3D printer hideout area, its filament
// slots and names, and the filament each print uses (taken from the loaded spools when it starts).
[Injectable(TypePriority = OnLoadOrder.Preload + 2)]
public class PrinterArea(
    HideoutTable hideout,
    LocaleTable locales,
    JsonUtil json,
    EventOutputHolder output,
    HttpResponseUtil http,
    ILogger<PrinterArea> log) : IOnLoad
{
    public const int Number = 28;
    public const string Template = "6b31ff5e55a4db5bee003d28";
    public const string AreaJson = 
        """{"_id": "6b31ff5e55a4db5bee003d28", "type": 28, "enabled": true, "needsFuel": true,"""
        + """ "takeFromSlotLocked": false, "craftGivesExp": true, "displayLevel": true,"""
        + """ "enableAreaRequirements": true, "requirements": [],"""
        + """ "stages": {"""
        + "\"0\": {\"requirements\": [], \"bonuses\": [], \"slots\": 0, \"constructionTime\": 0.0, \"description\": \"\","
        + """ "container": "", "autoUpgrade": false, "displayInterface": true, "improvements": []},"""
        + """ "1": {"""
        + "\"requirements\": [{\"areaType\": 4, \"requiredLevel\": 1, \"type\": \"Area\"},"
        + """ {"templateId": "500dc7c79501360a270d672c", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "59e36c6f86f774176c10a2a7", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "57347cd0245977445a2d6ff1", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "57347c5b245977448d35f6e1", "count": 4, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"}"""
        + """],"""
        + """ "bonuses": ["""
        + """{"id": "6a7e0000aa00000000000001", "value": 1.0, "passive": true, "production": false,"""
        + """ "visible": true,"""
        + """ "filter": ["efb84068944f2fa33a9c89b3", "fcd21a4e5e5b258c430e2d48", "19032346373afe22de8fbab5","""
        + """ "8b6faca7d8eec6b78e1372f3", "7a4f7fc4dbd93af2e452ef8f", "c075e8f7645a816aba964ba7","""
        + """ "7667f53c7acbfde9bda7ede4", "0731781351be2610f5ef7939", "b4251e3e0748a60e90259dae","""
        + """ "2c0bd8a944c8fd6c19a56939", "360c5c04d016fc86b35dd484", "c1ffaf2d0e70f77c862db984","""
        + """ "df59a31cc46861bed4afe547", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb"],"""
        + """ "icon": "/files/Hideout/icon_hideout_fuelslots.png", "type": "AdditionalSlots"},"""
        + """ {"id": "99dd72f262d82093e2678c44", "value": 0.0, "passive": true, "production": false,"""
        + """ "visible": true, "icon": "/files/Hideout/icon_hideout_createitem_generic.png", "type": "TextBonus"}"""
        + """],"""
        + """ "slots": 0, "constructionTime": 900.0, "description": "", "container": "", "autoUpgrade": false,"""
        + """ "displayInterface": true, "improvements": []},"""
        + """ "2": {"""
        + "\"requirements\": [{\"areaType\": 10, \"requiredLevel\": 1, \"type\": \"Area\"},"
        + """ {"templateId": "8a103877de90fe79915c7fec", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "5d1b39a386f774252339976f", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "5c06779c86f77426e00dd782", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "61bf7b6302b3924be92fa8c3", "count": 2, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"}"""
        + """],"""
        + """ "bonuses": ["""
        + """{"id": "6a7e0000aa00000000000002", "value": 3.0, "passive": true, "production": false,"""
        + """ "visible": true,"""
        + """ "filter": ["efb84068944f2fa33a9c89b3", "fcd21a4e5e5b258c430e2d48", "19032346373afe22de8fbab5","""
        + """ "8b6faca7d8eec6b78e1372f3", "7a4f7fc4dbd93af2e452ef8f", "c075e8f7645a816aba964ba7","""
        + """ "7667f53c7acbfde9bda7ede4", "0731781351be2610f5ef7939", "b4251e3e0748a60e90259dae","""
        + """ "2c0bd8a944c8fd6c19a56939", "360c5c04d016fc86b35dd484", "c1ffaf2d0e70f77c862db984","""
        + """ "df59a31cc46861bed4afe547", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb"],"""
        + """ "icon": "/files/Hideout/icon_hideout_fuelslots.png", "type": "AdditionalSlots"},"""
        + """ {"id": "2c2d519fdd910e766bffd056", "value": 0.0, "passive": true, "production": false,"""
        + """ "visible": true, "icon": "/files/Hideout/icon_hideout_unlocked.png", "type": "TextBonus"},"""
        + """ {"id": "496a0b9b2f7c39264b8321d2", "value": 0.0, "passive": true, "production": false,"""
        + """ "visible": true, "icon": "/files/Hideout/icon_hideout_createitem_generic.png", "type": "TextBonus"}"""
        + """],"""
        + """ "slots": 0, "constructionTime": 2700.0, "description": "", "container": "", "autoUpgrade": false,"""
        + """ "displayInterface": true, "improvements": []},"""
        + """ "3": {"""
        + "\"requirements\": [{\"areaType\": 10, \"requiredLevel\": 1, \"type\": \"Area\"},"
        + """ {"templateId": "0b9f2088c68a43629993c47e", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "59e36c6f86f774176c10a2a7", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "5d1b32c186f774252167a530", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "1c93f72d0d0b4f1cb08ac9b0", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"}"""
        + """],"""
        + """ "bonuses": ["""
        + """{"id": "6a7e0000aa00000000000053", "value": 0.0, "passive": true, "production": false,"""
        + """ "visible": true, "icon": "/files/Hideout/icon_hideout_unlocked.png", "type": "TextBonus"}"""
        + """],"""
        + """ "slots": 0, "constructionTime": 1800.0, "description": "", "container": "", "autoUpgrade": false,"""
        + """ "displayInterface": true, "improvements": []},"""
        + """ "4": {"""
        + "\"requirements\": [{\"areaType\": 10, \"requiredLevel\": 2, \"type\": \"Area\"},"
        + """ {"templateId": "500dc7c79501360a270d672c", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "5d1b2fa286f77425227d1674", "count": 1, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "590a3b0486f7743954552bdb", "count": 2, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"},"""
        + """ {"templateId": "57347c2e24597744902c94a1", "count": 2, "isFunctional": false, "isEncoded": false,"""
        + """ "type": "Item"}"""
        + """],"""
        + """ "bonuses": ["""
        + """{"id": "ef90dd3a594d1f61704e3bef", "value": 0.0, "passive": true, "production": false,"""
        + " \"visible\": true, \"icon\": \"/files/Hideout/icon_hideout_createitem_generic.png\", \"type\": \"TextBonus\""
        + """},"""
        + """ {"id": "227f6b0fa55e40eba66c9b7a", "value": 0.0, "passive": true, "production": false,"""
        + " \"visible\": true, \"icon\": \"/files/Hideout/icon_hideout_createitem_generic.png\", \"type\": \"TextBonus\""
        + """},"""
        + """ {"id": "ddb25fe3b6583ede14c1717a", "value": 0.0, "passive": true, "production": false,"""
        + """ "visible": true, "icon": "/files/Hideout/icon_hideout_unlocked.png", "type": "TextBonus"}"""
        + """],"""
        + """ "slots": 0, "constructionTime": 10800.0, "description": "", "container": "", "autoUpgrade": false,"""
        + """ "displayInterface": true, "improvements": []}"""
        + """}"""
        + """}""";

    public static void Validate(HideoutTable db, bool installed)
    {
        var matches = db.Areas
            .Concat(db.CustomAreas ?? new())
            .Where(a => (int)a.Type == Number || a.Id.ToString() == Template)
            .ToList();
        if (matches.Count != (installed ? 1 : 0) || matches.Any(a => (int)a.Type != Number || a.Id.ToString() != Template))
            throw new InvalidOperationException("Spread the Signal area 28 or its template ID is in use. Resolve that conflict before loading a profile.");
        if (db.Production.Recipes.Any(r => ((int? )r.AreaType == Number) != PrinterPatch.IsPrint(r.Id.ToString())))
            throw new InvalidOperationException("Spread the Signal found another area's recipe on 28 or a misplaced printer recipe. Check both plugin versions.");
    }

    // the area as the server sends it: its text bonuses come out of the JSON without their passive and visible flags
    // (the slot bonuses keep theirs), and a bonus the game reads as invisible is left out of the level's list
    public static HideoutArea Area(JsonUtil json)
    {
        var area = json.Deserialize<HideoutArea>(AreaJson)!;
        foreach (var stage in area.Stages?.Values ?? Enumerable.Empty<SPTarkov.Server.Core.Models.Eft.Hideout.Stage>())
            foreach (var bonus in stage.Bonuses ?? new())
            {
                bonus.IsPassive ??= true;
                bonus.IsProduction ??= false;
                bonus.IsVisible ??= true;
            }

        return area;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var area = Area(json);
        Validate(hideout, false);
        hideout.Areas.Add(area);
        foreach (var lang in locales.Global.Values)
            lang.AddTransformer(d =>
            {
                if (d == null)
                    return d;
                // Respect a locale supplied earlier by a compatible mod.
                if (!d.ContainsKey("Caliber22LR"))
                    d["Caliber22LR"] = ".22 LR";
                d["hideout_area_28_name"] = "3D Printer";
                d["hideout_area_28_stage_1_description"] = "P1S · single color";
                d["hideout_area_28_stage_2_description"] = "AMS · multicolor and 3 waiting jobs";
                d["hideout_area_28_stage_3_description"] = "Dry box · carbon and glass fiber";
                d["hideout_area_28_stage_4_description"] = "Second P1S · two prints, ten waiting, recycling";
                d["hideout_99dd72f262d82093e2678c44"] = "Job list: 1 waiting job";
                d["hideout_496a0b9b2f7c39264b8321d2"] = "Job list: 3 waiting jobs";
                d["hideout_2c2d519fdd910e766bffd056"] = "Multicolor printing";
                d["hideout_6a7e0000aa00000000000053"] = "Carbon and glass fiber";
                d["hideout_ef90dd3a594d1f61704e3bef"] = "Print time reduced by 25%";
                d["hideout_227f6b0fa55e40eba66c9b7a"] = "Two printers and 10 waiting jobs";
                d["hideout_ddb25fe3b6583ede14c1717a"] = "Recycler: shred printed parts into recycled filament";
                return d;
            });
        PrinterPatch.Output = output;
        PrinterPatch.Http = http;
        new Harmony("dev.xicarus.printer").Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.SingleProductionStart)),
            prefix: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.Prefix)));
        new Harmony("dev.xicarus.printer").Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.ContinuousProductionStart)),
            prefix: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.BlockContinuous)));
        Hollow.Install();
        // the profile fixer only seeds slots for vanilla areas: 1 slot at level 1, 4 with the AMS
        new Harmony("dev.xicarus.printer").Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.UpgradeComplete)),
            postfix: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.AfterUpgrade)));
        new Harmony("dev.xicarus.printer").Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.PutItemsInAreaSlots)),
            prefix: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.BeforePut)),
            finalizer: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.EndPut)));
        // SPT takes items out of the slots only of the areas it knows hold resources (generator, water collector, air
        // filtering unit...): for any other area it throws, the game has already moved the spool, and the profile falls
        // out of step. The printer's spools come out the same way the air filters do.
        new Harmony("dev.xicarus.printer").Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.TakeItemsFromAreaSlots)),
            prefix: new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.TakeOut)));
        log.LogInformation("Spread the Signal registered the 3D printer on area 28.");
        return Task.CompletedTask;
    }
}

// Validate again after later mods. No tree state, localization or production entries are changed.
[Injectable(TypePriority = int.MaxValue - 80)]
public class PrinterProfileGuard(HideoutTable hideout, SPTarkov.Server.Core.Helpers.Profile.ProfileHelper profiles) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        PrinterArea.Validate(hideout, true);
        PrinterPatch.Profiles = profiles;
        var hooks = new Harmony("dev.xicarus.printer.profile");
        var prefix = new HarmonyMethod(typeof(PrinterPatch), nameof(PrinterPatch.PrepareProfile));
        hooks.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.GameStart)), prefix: prefix);
        hooks.Patch(
            AccessTools.Method(typeof(SPTarkov.Server.Core.Helpers.Profile.HideoutHelper), "UpdateAreaSlots"),
            prefix: new HarmonyMethod(typeof(Printer), nameof(Printer.AllowSlotUpdate)));
        // Profile creation can happen after GameStart. Add the area before SPT clones its outgoing profile.
        hooks.Patch(
            AccessTools.Method(typeof(SPTarkov.Server.Core.Helpers.Profile.ProfileHelper), "GetCompleteProfile"),
            prefix: prefix);
        return Task.CompletedTask;
    }
}

// a P1S with things inside is never used up. The game's client already asks for an empty one when it builds an area, sells or
// hands in, but the server would take whatever it is told to and delete the contents with it: refused here, before anything is
// taken
public static class Hollow
{
    const string P1S = "500dc7c79501360a270d672c", Why = "Empty the P1S first";

    public static void Install()
    {
        var harmony = new Harmony("dev.xicarus.printer.hollow");
        DriveRules.Install(harmony);
        harmony.Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.StartUpgrade)),
            prefix: new HarmonyMethod(typeof(Printer), nameof(Printer.NativeStart)),
            postfix: new HarmonyMethod(typeof(Printer), nameof(Printer.NativeStarted)),
            finalizer: new HarmonyMethod(typeof(Printer), nameof(Printer.NativeExit)));
        harmony.Patch(
            AccessTools.Method(typeof(HideoutController), nameof(HideoutController.UpgradeComplete)),
            prefix: new HarmonyMethod(typeof(Printer), nameof(Printer.CompleteAllowed)),
            postfix: new HarmonyMethod(typeof(Printer), nameof(Printer.NativeCompleted)),
            finalizer: new HarmonyMethod(typeof(Printer), nameof(Printer.NativeExit)));
        harmony.Patch(
            AccessTools.Method(
                typeof(SPTarkov.Server.Core.Helpers.Commerce.TradeHelper),
                nameof(SPTarkov.Server.Core.Helpers.Commerce.TradeHelper.SellItem)),
            prefix: new HarmonyMethod(typeof(Hollow), nameof(Sell)));
        harmony.Patch(
            AccessTools.Method(
                typeof(SPTarkov.Server.Core.Callbacks.QuestCallbacks),
                nameof(SPTarkov.Server.Core.Callbacks.QuestCallbacks.HandoverQuest)),
            prefix: new HarmonyMethod(typeof(Hollow), nameof(HandIn)),
            finalizer: new HarmonyMethod(typeof(DriveRules), nameof(DriveRules.End)));
    }

    static bool Full(PmcData pmc, IEnumerable<MongoId>? ids)
    {
        var items = pmc?.Inventory?.Items;
        if (items == null || ids == null)
            return false;
        var asked = ids.Select(x => x.ToString()).ToHashSet();
        var printers = items.Where(i => i != null && i.Template.ToString() == P1S && asked.Contains(i.Id.ToString())).Select(i => i.Id.ToString()).ToHashSet();
        return printers.Count > 0 && items.Any(i => i != null && i.ParentId != null && printers.Contains(i.ParentId.ToString()));
    }

    static ItemEventRouterResponse Refuse(ItemEventRouterResponse output)
        => PrinterPatch.Http!.AppendErrorToOutput(output, Why, BackendErrorCodes.ItemsMissingFromStash);

    public static bool Build(
        PmcData pmcData,
        HideoutUpgradeRequestData request,
        MongoId sessionID,
        ItemEventRouterResponse output)
    {
        try
        {
            if (!Full(pmcData, request.Items?.Select(i => i.Id)))
                return true;
            Refuse(output);
            return false;
        }
        catch (Exception)
        {
            Printer.WarnOnce(pmcData, "printer inventory", "Check the contents of your P1S before trying again.");
            Printer.Reject(default, Why, output);
            return false;
        }
    }

    public static bool Sell(
        PmcData profileWithItemsToSell,
        SPTarkov.Server.Core.Models.Eft.Trade.ProcessSellTradeRequestData sellRequest,
        ItemEventRouterResponse output)
    {
        try
        {
            if (!Full(profileWithItemsToSell, sellRequest.Items?.Select(i => i.Id)))
                return true;
            Refuse(output);
            return false;
        }
        catch (Exception)
        {
            Printer.WarnOnce(profileWithItemsToSell, "printer inventory", "Check the contents of your P1S before trying again.");
            Printer.Reject(default, Why, output);
            return false;
        }
    }

    public static bool HandIn(
        PmcData pmcData,
        SPTarkov.Server.Core.Models.Eft.Quests.HandoverQuestRequestData info,
        MongoId sessionID,
        ref ValueTask<ItemEventRouterResponse> __result)
    {
        try
        {
            if (!DriveRules.Allow(pmcData, info, sessionID))
            {
                var output = PrinterPatch.Output!.GetOutput(sessionID);
                __result = new ValueTask<ItemEventRouterResponse>(PrinterPatch.Http!.AppendErrorToOutput(
                    output,
                    "Select design drives in the quest window.",
                    BackendErrorCodes.ItemsMissingFromStash));
                return false;
            }

            if (Printer.MissingEquipment(sessionID, pmcData, info.QuestId, info.ConditionId)is { } reason)
            {
                var response = PrinterPatch.Output!.GetOutput(sessionID);
                PrinterPatch.Http!.AppendErrorToOutput(response, reason, BackendErrorCodes.ItemsMissingFromStash);
                __result = new ValueTask<ItemEventRouterResponse>(response);
                return false;
            }

            if (!Full(pmcData, info.Items?.Select(i => i.Id)))
                return true;
            __result = new ValueTask<ItemEventRouterResponse>(Refuse(PrinterPatch.Output!.GetOutput(sessionID)));
            return false;
        }
        catch (Exception)
        {
            Printer.WarnOnce(pmcData, "quest item checks", "Review the selected quest items.");
            __result = new ValueTask<ItemEventRouterResponse>(Printer.Reject(sessionID, "Check the selected items"));
            return false;
        }
    }
}

[Injectable(TypePriority = int.MaxValue - 70)]
public sealed class FlashQuestSetup(SPTarkov.Server.Core.Helpers.Quest.QuestHelper quests) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        DriveRules.Bind(quests);
        return Task.CompletedTask;
    }
}

// The normal template stays unchanged. A guarded manual selection grants a short-lived,
// single-use permission for this session, quest, condition and exact item set only.
public record DriveArm : SPTarkov.Server.Core.Models.Utils.IRequestData
{
    public string? qid { get; set; }
    public string? conditionId { get; set; }
    public List<SelectedDrive>? items { get; set; }
}

public record SelectedDrive
{
    public string? id { get; set; }
    public int count { get; set; }
}

public static class DriveRules
{
    public const string Flash = "590c621186f774138d11ea29";
    sealed record Ticket(string Quest, string Hand, string[] Selected, long Expires);
    static readonly Dictionary<MongoId, Ticket> pending = new();
    static bool ready;
    sealed record Scope(PmcData Owner, DriveRequest Request, DriveQuest Source, DriveQuest Copy, Action Restore);
    [ThreadStatic]
    static Scope? current;
    static SPTarkov.Server.Core.Helpers.Quest.QuestHelper? helper;
    public static void Bind(SPTarkov.Server.Core.Helpers.Quest.QuestHelper quests) => helper = quests;

    public static void Install(Harmony harmony)
    {
        try
        {
            var method = AccessTools.Method(
                typeof(SPTarkov.Server.Core.Helpers.Quest.QuestHelper),
                "GetQuestFromDb",
                [typeof(MongoId), typeof(PmcData)]);
            if (method == null || method.ReturnType != typeof(DriveQuest))
                return;
            var patch = AccessTools.Method(typeof(DriveRules), nameof(LocalQuest));
            harmony.Patch(method, postfix: new HarmonyMethod(patch));
            ready = Harmony.GetPatchInfo(method)?.Postfixes.Any(x => x.PatchMethod == patch) == true;
        }
        catch (Exception)
        {
            ready = false;
        }
    }

    public static void LocalQuest(MongoId __0, PmcData __1, ref DriveQuest? __result)
    {
        if (current is { } scope
            && scope.Request.QuestId == __0
            && ReferenceEquals(__1, scope.Owner)
            && ReferenceEquals(scope.Source, __result))
            __result = scope.Copy;
    }

    static bool Known(string tpl) => Plates.IsDesign(tpl) && Printer.Templates.Items.ContainsKey(new MongoId(tpl));
    static bool Enabled => ready && helper != null && Printer.Templates?.Items != null;

    static bool Id(string? s) => s?.Length == 24 && s.All(x => x >= '0' && x <= '9' || x >= 'a' && x <= 'f');
    public static string Respond(MongoId session, DriveArm? arm)
    {
        string Reply(bool ok) => System.Text.Json.JsonSerializer.Serialize(new { ok });
        if (!Enabled || arm == null)
            return Reply(false);
        if (arm.items == null && arm.qid == null && arm.conditionId == null)
        {
            var drives = Printer.Templates.Items.Keys.Select(x => x.ToString()).Where(Plates.IsDesign).Order().ToArray();
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                ok = drives.Length > 0,
                action = "QuestHandover",
                protocol = "sts-drive-1",
                drives
            });
        }

        lock (pending)
        {
            var now = Environment.TickCount64;
            pending.Remove(session);
            foreach (var key in pending.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
                pending.Remove(key);
            if (!Id(arm.qid)
                || !Id(arm.conditionId)
                || arm.items is not { Count: > 0 and <= 256 } rows
                || rows.Any(x => x == null || !Id(x.id) || x.count != 1)
                || rows.Select(x => x.id).Distinct().Count() != rows.Count)
                return Reply(false);
            pending.Add(
                session,
                new(arm.qid!, arm.conditionId!, rows.Select(x => x.id!).Order(StringComparer.Ordinal).ToArray(), now + 10000));
            return Reply(true);
        }
    }

    public static void End(DriveRequest info)
    {
        if (current is { } scope && ReferenceEquals(info, scope.Request))
        {
            current = null;
            scope.Restore();
        }
    }

    public static DriveConditions? ForHandIn(DriveConditions conditions, MongoId id, IReadOnlyCollection<string> files)
    {
        var all = conditions.AvailableForFinish;
        var hand = all.SingleOrDefault(c => c.Id == id);
        if (hand?.ConditionType != "HandoverItem"
            || hand.Target?.List?.Contains(Flash) != true
            || hand.IsEncoded == true
            || hand.DogtagLevel > 0
            || files.Count == 0)
            return null;
        var rows = all.Select(c =>
        {
            if (c.Id != id
                && (c.ConditionType != "FindItem" || !(string.IsNullOrEmpty(c.ParentId) || c.ParentId == id.ToString())))
                return c;
            if (c.Target?.List?.Contains(Flash) != true || c.IsEncoded == true)
                return c;
            return c with
            {
                Target = new(new[] { Flash }.Concat(c.Target.List).Concat(files).Distinct().ToList(), null)
            };
        }).ToList();
        return conditions with
        {
            AvailableForFinish = rows
        };
    }

    static bool InStash(DriveItem item, Dictionary<MongoId, DriveItem> bag, string stash)
    {
        for (int i = 0; i < 40; i++)
        {
            if (item.Upd?.PinLockState is not (null or DrivePin.Free) || string.IsNullOrEmpty(item.ParentId))
                return false;
            if (item.ParentId == stash)
                return true;
            if (!bag.TryGetValue(new MongoId(item.ParentId), out var parent))
                return false;
            item = parent;
        }

        return false;
    }

    public static DriveRequest? Validate(
        DriveRequest body,
        DriveCondition hand,
        List<DriveItem> items,
        string stash,
        int done,
        Func<string, bool> known,
        out HashSet<string> files)
    {
        files = new();
        if (hand.Id != body.ConditionId
            || hand.ConditionType != "HandoverItem"
            || hand.Target?.List?.Contains(Flash) != true
            || body.Items is not { Count: > 0 and <= 256 } rows
            || done < 0
            || hand.Value is not double count
            || !double.IsFinite(count)
            || count != Math.Truncate(count)
            || rows.Count > count - done)
            return null;
        var seen = new HashSet<MongoId>();
        var bag = items.ToDictionary(x => x.Id);
        foreach (var row in rows)
        {
            if (row.Count != 1
                || !seen.Add(row.Id)
                || !bag.TryGetValue(row.Id, out var item)
                || (item.Upd?.StackObjectsCount ?? 1) != 1
                || hand.OnlyFoundInRaid == true && item.Upd?.SpawnedInSession != true
                || !InStash(item, bag, stash)
                || items.Any(x => x.ParentId == item.Id.ToString()))
                return null;
            string tpl = item.Template.ToString();
            if (tpl == Flash)
                continue;
            if (!known(tpl))
                return null;
            files.Add(tpl);
        }

        if (files.Count == 0)
            return null;
        // Check the design first so even a missing/ignored lookup hook cannot consume a vanilla item first.
        return body with
        {
            Items = rows.OrderBy(x => bag[x.Id].Template.ToString() == Flash).ToList()
        };
    }

    public static bool Allow(PmcData pmc, DriveRequest body, MongoId session)
    {
        Ticket? ticket;
        lock (pending)
            pending.Remove(session, out ticket);
        try
        {
            if (body.Items is not { Count: > 0 } rows)
                return true;
            var ids = rows.Select(x => x.Id).ToHashSet();
            if (pmc.Inventory?.Items is not { } bag)
                return false;
            if (!bag.Any(i => i != null && ids.Contains(i.Id) && Plates.IsDesign(i.Template.ToString())))
                return true;
            if (!Enabled
                || current != null
                || pmc.Id != session
                || ticket == null
                || ticket.Expires <= Environment.TickCount64
                || ticket.Quest != body.QuestId.ToString()
                || ticket.Hand != body.ConditionId.ToString()
                || !ticket.Selected.SequenceEqual(rows.Select(x => x.Id.ToString()).Order(StringComparer.Ordinal))
                || pmc.Inventory.Stash == null
                || pmc.TaskConditionCounters == null
                || pmc.Quests?.Any(s => s.QId == body.QuestId && s.Status == QuestStatusEnum.Started) != true)
                return false;
            var quest = helper!.GetQuestFromDb(body.QuestId, pmc);
            var hand = quest?.Conditions?.AvailableForFinish?.SingleOrDefault(c => c.Id == body.ConditionId);
            if (quest == null || hand == null)
                return false;
            var done = pmc.TaskConditionCounters.GetValueOrDefault(body.ConditionId);
            if (done != null && done.SourceId != body.QuestId)
                return false;
            var req = Validate(body, hand, bag, pmc.Inventory.Stash.ToString()!, done?.Value ?? 0, Known, out var files);
            if (req == null || ForHandIn(quest.Conditions!, body.ConditionId, files)is not { } conditions)
                return false;
            var scoped = quest with
            {
                Conditions = conditions
            };
            current = new(pmc, body, quest, scoped, () => body.Items = rows);
            if (!ReferenceEquals(helper.GetQuestFromDb(body.QuestId, pmc), scoped))
            {
                End(body);
                return false;
            }

            body.Items = req.Items;
            return true;
        }
        catch (Exception)
        {
            End(body);
            return false;
        }
    }
}

public static class PrinterPatch
{
    public static EventOutputHolder? Output;
    public static HttpResponseUtil? Http;
    static readonly Dictionary<string, int> Grams = new()
    {
        ["b2da1d37da8ae87d266ba54e"] = 40,
        ["2e9dbce4f0b8c6da79a5f2b3"] = 40,
        ["2997316fe0da0762a4107885"] = 120,
        ["9bda7be51e0c2e169b71288d"] = 70,
        ["cc6ae06a2bd15da654a0805e"] = 100,
        ["3dd8ef378ce4d28b92222994"] = 130,
        ["2e3f0b8062df9c9ff8508086"] = 60,
        ["56ea3adc8afd68231fde71a5"] = 80,
        ["f859b9a3d40a6fe8c2886267"] = 55,
        ["a4031c99d0cf923e27a94ed2"] = 13,
        ["a5640b6d9fa09d2460ab090e"] = 5,
        ["c77dc110a050a2a5eb772a3f"] = 190,
        ["3a1ec1e3565854fde030f26a"] = 150,
        ["62d442db509ffca2984b7817"] = 140,
        ["38f097014d6beeea20123522"] = 95,
        ["2dac8e86b5f7a50c60b48b44"] = 230,
        ["6485acf5a47f6c7d37bf8c1b"] = 190,
        ["13a93e1592e12d8a4aded881"] = 120,
        ["02e346f7b3258102df34c9c8"] = 20,
        ["b8bbcb0f79a0f19afa5f8d03"] = 160,
        ["9eac5fb05cdb625d6b92032c"] = 140,
        ["516241232d0a24e455979717"] = 180,
        ["77a43925f6d6287897680d00"] = 45,
        ["9a0a181b86e539792d7c3599"] = 210,
        ["07904cadd04501c4526487ad"] = 160,
        ["5e6db16c46e940603ce67d3b"] = 260,
        ["29b607873842bf826c8a2341"] = 120,
        ["17ea9e5a2f0d70ab40bc7388"] = 230,
        ["0a5186c87b28e008a1ced7a2"] = 60,
        ["b924a64370214d7c4cf06581"] = 200,
        ["e50382a250c6028e7cfac970"] = 260,
        ["fe1bbc5571b77f5acc06e94a"] = 110,
        ["6a5bf597d96a9cc1ac9ac820"] = 70,
        ["88f31a597181e5d108fba1e3"] = 290,
        ["393892f098276cfd4fe5afb5"] = 230,
        ["5bd903baf87efdf8200164de"] = 120,
        ["6e62edab94d9c30d8819cd28"] = 720,
        ["ef5d70786a7492738b0495cf"] = 62,
        ["08bc0e67dac108e3b6ff03bb"] = 111,
        ["34ab36c27ea38243227b23b2"] = 72,
        ["21e09db0e47d54b6a5d1f460"] = 262,
        ["bb5401bb24b98f09dac0a26f"] = 26,
        ["b82baba70e9c50f2b8690bfb"] = 430,
        ["4e2950cb61b67069aff1f2be"] = 485,
        ["e4895c2eb734ddd3107faae8"] = 170,
        ["df378dd360188cc9b6bf104a"] = 90,
        ["ff18805c13c3852dea942d9e"] = 140,
        ["b41495137c918ca8e112282f"] = 90,
        ["fe0d2b370e1fac09253f677a"] = 70,
        ["0d536e32c20b1047dfbaeb95"] = 75,
        ["0b43ce2bc41dd25d2cdbced6"] = 260,
        ["93e725e5930bf4e58f1e0745"] = 950,
        ["413080bafce2ac1857b6bbae"] = 210,
        ["53c92359e4e0217df52ceb2d"] = 55,
        ["02ebd9785596393a92d543e3"] = 24
    };
    static readonly HashSet<string> Filament = new()
    {
        "efb84068944f2fa33a9c89b3",
        "fcd21a4e5e5b258c430e2d48",
        "19032346373afe22de8fbab5",
        "8b6faca7d8eec6b78e1372f3",
        "7a4f7fc4dbd93af2e452ef8f",
        "c075e8f7645a816aba964ba7",
        "7667f53c7acbfde9bda7ede4",
        "0731781351be2610f5ef7939",
        "b4251e3e0748a60e90259dae",
        "2c0bd8a944c8fd6c19a56939",
        "360c5c04d016fc86b35dd484",
        "c1ffaf2d0e70f77c862db984",
        "df59a31cc46861bed4afe547",
        "df5cbb66b2dfb2cbcd6fa544",
        "2d58af1ed706146d969017eb"
    };
    // recipe -> the colours it prints in: one group per colour, any spool of a group will do (two-tone prints need
    // a spool from each group: the AMS). Recipes without an entry take any filament.
    static readonly Dictionary<string, string[][]> Colours = new()
    {
        ["b2da1d37da8ae87d266ba54e"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3"
            }
        },
        ["2e9dbce4f0b8c6da79a5f2b3"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3"
            }
        },
        ["2997316fe0da0762a4107885"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["9bda7be51e0c2e169b71288d"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["cc6ae06a2bd15da654a0805e"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["3dd8ef378ce4d28b92222994"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["2e3f0b8062df9c9ff8508086"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["56ea3adc8afd68231fde71a5"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["f859b9a3d40a6fe8c2886267"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["a4031c99d0cf923e27a94ed2"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["a5640b6d9fa09d2460ab090e"] = new[]
        {
            new[]
            {
                "2d58af1ed706146d969017eb"
            }
        },
        ["c77dc110a050a2a5eb772a3f"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["3a1ec1e3565854fde030f26a"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["62d442db509ffca2984b7817"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["38f097014d6beeea20123522"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["2dac8e86b5f7a50c60b48b44"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["6485acf5a47f6c7d37bf8c1b"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["13a93e1592e12d8a4aded881"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["02e346f7b3258102df34c9c8"] = new[]
        {
            new[]
            {
                "7a4f7fc4dbd93af2e452ef8f"
            }
        },
        ["b8bbcb0f79a0f19afa5f8d03"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["9eac5fb05cdb625d6b92032c"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["516241232d0a24e455979717"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["77a43925f6d6287897680d00"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["9a0a181b86e539792d7c3599"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["07904cadd04501c4526487ad"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["5e6db16c46e940603ce67d3b"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["29b607873842bf826c8a2341"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["17ea9e5a2f0d70ab40bc7388"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["0a5186c87b28e008a1ced7a2"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["b924a64370214d7c4cf06581"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["e50382a250c6028e7cfac970"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["fe1bbc5571b77f5acc06e94a"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["6a5bf597d96a9cc1ac9ac820"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["88f31a597181e5d108fba1e3"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["393892f098276cfd4fe5afb5"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["5bd903baf87efdf8200164de"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["6e62edab94d9c30d8819cd28"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["ef5d70786a7492738b0495cf"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["08bc0e67dac108e3b6ff03bb"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["34ab36c27ea38243227b23b2"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["21e09db0e47d54b6a5d1f460"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["bb5401bb24b98f09dac0a26f"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["b82baba70e9c50f2b8690bfb"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["4e2950cb61b67069aff1f2be"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["e4895c2eb734ddd3107faae8"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["df378dd360188cc9b6bf104a"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["ff18805c13c3852dea942d9e"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["b41495137c918ca8e112282f"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["fe0d2b370e1fac09253f677a"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["0d536e32c20b1047dfbaeb95"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["0b43ce2bc41dd25d2cdbced6"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["93e725e5930bf4e58f1e0745"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["413080bafce2ac1857b6bbae"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["53c92359e4e0217df52ceb2d"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        },
        ["02ebd9785596393a92d543e3"] = new[]
        {
            new[]
            {
                "efb84068944f2fa33a9c89b3",
                "df5cbb66b2dfb2cbcd6fa544",
                "2d58af1ed706146d969017eb"
            }
        }
    };
    static readonly Dictionary<string, string> ColourName = new()
    {
        ["efb84068944f2fa33a9c89b3"] = "black",
        ["fcd21a4e5e5b258c430e2d48"] = "bone white",
        ["19032346373afe22de8fbab5"] = "lime green",
        ["8b6faca7d8eec6b78e1372f3"] = "rainbow silk",
        ["7a4f7fc4dbd93af2e452ef8f"] = "TPU (flexible)",
        ["c075e8f7645a816aba964ba7"] = "white",
        ["7667f53c7acbfde9bda7ede4"] = "gray",
        ["0731781351be2610f5ef7939"] = "olive green",
        ["b4251e3e0748a60e90259dae"] = "flat dark earth",
        ["2c0bd8a944c8fd6c19a56939"] = "ASA coyote brown",
        ["360c5c04d016fc86b35dd484"] = "PETG-CF ranger green",
        ["c1ffaf2d0e70f77c862db984"] = "silk gold",
        ["df59a31cc46861bed4afe547"] = "hot pink",
        ["df5cbb66b2dfb2cbcd6fa544"] = "recycled black",
        ["2d58af1ed706146d969017eb"] = "PLA black"
    };
    static readonly HashSet<string> BuiltIn = new()
    {
        "4c768f36631b610b655be495",
        "4685fe537cf7e936d8ebd88a",
        "1383b9db3475c20a332798df"
    };
    public static bool IsPrint(string recipeId)
        => Grams.ContainsKey(recipeId) || recipeId == Plates.Recipe || recipeId == Recycler.Recipe;
    public static SPTarkov.Server.Core.Helpers.Profile.ProfileHelper? Profiles;
    public static void PrepareProfile(MongoId sessionId)
    {
        try
        {
            if (sessionId.IsEmpty)
                return;
            var full = Profiles?.GetFullProfile(sessionId);
            var pmc = full?.CharacterData?.PmcData;
            if (pmc?.Hideout?.Areas is not { Count: > 0 })
                return;
            Printer.TryPrepare(full!);
        }
        catch (Exception)
        {
            Printer.WarnOnce(null, "printer profile lookup", "Open the profile again after checking backup access.");
        }
    }

    // The server only starts when area 28 is our printer, so an unmarked one in a save is ours too. Another mod that builds
    // every area, or a save editor, leaves the mark out. Someone else's mark is never replaced.
    static bool Owned(SPTarkov.Server.Core.Models.Eft.Common.Tables.BotHideoutArea area)
    {
        const string owner = "xicarusPrinterArea";
        if (area.ExtensionData?.GetValueOrDefault(owner) is { } mark)
            return mark.ToString() == PrinterArea.Template;
        area.ExtensionData ??= new();
        area.ExtensionData[owner] = PrinterArea.Template;
        return true;
    }

    public static void EnsurePrinter(PmcData pmc, bool validateOnly = false)
    {
        const string owner = "xicarusPrinterArea";
        var areas = pmc.Hideout!.Areas!;
        var found = areas.Where(a => (int)a.Type == PrinterArea.Number).ToList();
        var tree = areas.Where(a => (int)a.Type == 21).ToList();
        if (tree.Count > 1
            || tree.Any(a => a.Slots?.Any(s => s?.Items?.Any(i => IsFilament(i.Template.ToString())) == true) == true
                || (a.LastRecipe is { } last && IsPrint(last.ToString()))))
            throw new InvalidOperationException("Legacy printer or modified tree detected on area 21. Keep your original save and migrate a backup before using this build.");
        if (found.Count > 1
            || found.Any(a => !Owned(a)
                || a.Level == null
                || a.Level < 0
                || a.Level > 4))
            throw new InvalidOperationException("Unrecognized printer area 28 in this profile. No automatic conversion attempted.");
        // Jobs of our own wait in the save until the printer is built again. Only an old hideout production can not.
        if (pmc.Hideout.Production?.Keys.Any(k => IsPrint(k.ToString())) == true && (found.Count == 0 || found[0].Level == 0))
            throw new InvalidOperationException("Printer jobs without a built, owned printer. Migrate a backup before loading this profile.");
        if (validateOnly)
            return; // The target level is resolved before slot validation.
        if (found.Count == 0)
            areas.Add(new SPTarkov.Server.Core.Models.Eft.Common.Tables.BotHideoutArea
            {
                Type = (SPTarkov.Server.Core.Models.Enums.Hideout.HideoutAreas)PrinterArea.Number,
                Level = 0,
                Active = true,
                PassiveBonusesEnabled = true,
                CompleteTime = 0,
                Constructing = false,
                Slots = new(),
                LastRecipe = new MongoId(""),
                ExtensionData = new() { [owner] = PrinterArea.Template }
            });
        EnsureSlots(pmc);
    }

    internal static SPTarkov.Server.Core.Models.Eft.Common.Tables.BotHideoutArea? CheckedArea(PmcData pmc)
    {
        var area = pmc.Hideout?.Areas?.SingleOrDefault(a => (int)a.Type == PrinterArea.Number);
        if (area == null)
            return null;
        if (!Owned(area)
            || area.Level is null or < 0 or > 4)
            throw new InvalidOperationException("Unrecognized printer area 28 in this profile.");
        return area;
    }

    public static SPTarkov.Server.Core.Models.Eft.Common.Tables.BotHideoutArea? OwnedPrinter(PmcData pmc)
    {
        var area = CheckedArea(pmc);
        if (area == null)
            return null;
        var count = area.Level >= 2 ? 4 : area.Level >= 1 ? 1 : 0;
        var used = new HashSet<int>();
        foreach (var slot in area.Slots ?? new())
            if (slot?.LocationIndex is not int i || i < 0 || i >= count || !used.Add(i))
                throw new InvalidOperationException("Invalid or duplicate printer slot on area 28. Check a profile backup.");
        return area;
    }

    static SptProfile? ReadyForSlots(PmcData pmc, MongoId session)
    {
        var full = Printer.Profiles.GetFullProfile(session);
        return full?.CharacterData?.PmcData is { } actual && ReferenceEquals(actual, pmc) && Printer.TryPrepare(full)
            ? full
            : null;
    }

    public static bool BeforePut(
        PmcData pmcData,
        HideoutPutItemInRequestData addItemToHideoutRequest,
        MongoId sessionID,
        ref ItemEventRouterResponse __result,
        ref bool __state)
    {
        try
        {
            if ((int? )addItemToHideoutRequest.AreaType != PrinterArea.Number)
                return true;
            Printer.EnterSlots(ref __state);
            if (ReadyForSlots(pmcData, sessionID)is { } full
                && Printer.CanLoad(full, pmcData, addItemToHideoutRequest)
                && Output!.GetOutput(sessionID).Warnings?.Any() != true)
                return true;
            __result = Printer.Reject(sessionID, "Check the printer slots and use a loose spool");
            return false;
        }
        catch (Exception)
        {
            Printer.WarnOnce(pmcData, "spool transfer", "Printer slots could not be verified.");
            __result = Printer.Reject(sessionID, "Check printer backup");
            return false;
        }
    }

    public static void EndPut(ref bool __state) => Printer.NativeExit(ref __state);

    public static void AfterUpgrade(
        PmcData pmcData,
        HideoutUpgradeCompleteRequestData request,
        ItemEventRouterResponse output,
        bool __runOriginal)
    {
        try
        {
            if (__runOriginal && output.Warnings?.Any() != true && (int? )request.AreaType == PrinterArea.Number)
                EnsureSlots(pmcData);
        }
        catch (Exception)
        {
            Printer.WarnOnce(pmcData, "printer slot setup", "Check the printer level before loading a spool.");
        }
    }

    public static void EnsureSlots(PmcData pmcData)
    {
        var area = CheckedArea(pmcData);
        if (area != null)
            area.Slots = Printer.CheckedSlots(pmcData, area, area.Level!.Value);
    }

    public static bool TakeOut(
        HideoutController __instance,
        PmcData pmcData,
        HideoutTakeItemOutRequestData request,
        MongoId sessionID,
        ref ItemEventRouterResponse __result)
    {
        try
        {
            if ((int? )request.AreaType != PrinterArea.Number)
                return true;
            lock (Printer.SlotGate)
            {
                var output = Output!.GetOutput(sessionID);
                if (output.Warnings?.Any() == true)
                {
                    __result = output;
                    return false;
                }

                if (ReadyForSlots(pmcData, sessionID) == null
                    || OwnedPrinter(pmcData)is not { } area
                    || request.Slots?.ToArray()is not [var at]
                    || area.Slots?.SingleOrDefault(slot => slot.LocationIndex == at)is not { Items.Count: 1 } slot
                    || pmcData.Inventory?.Items is not { } inventory
                    || output.ProfileChanges?.GetValueOrDefault(sessionID)?.Items is not { } delta)
                {
                    __result = Printer.Reject(sessionID, "Check the printer slot", output);
                    return false;
                }

                // SPT's filter removal inserts one item then clears this slot. If
                // insertion fails partway, put both sides of the transfer back.
                var before = inventory.ToList();
                var added = delta.NewItems?.ToList();
                var spool = slot.Items;
                try
                {
                    __result = (ItemEventRouterResponse)AccessTools.Method(typeof(HideoutController), "RemoveResourceFromArea").Invoke(
                        __instance,
                        new object[] { sessionID, pmcData, request, output, area })!;
                    if (__result.Warnings?.Any() == true && slot.Items != null)
                    {
                        inventory.Clear();
                        inventory.AddRange(before);
                        delta.NewItems = added;
                    }
                }
                catch (Exception)
                {
                    inventory.Clear();
                    inventory.AddRange(before);
                    delta.NewItems = added;
                    slot.Items = spool;
                    throw;
                }

                return false;
            }
        }
        catch (Exception)
        {
            Printer.WarnOnce(pmcData, "spool transfer", "Printer slots could not be verified.");
            __result = Printer.Reject(sessionID, "Check printer backup");
            return false;
        }
    }

    public static int GramsOf(string recipe) => Grams.TryGetValue(recipe, out var g) ? g : 0;
    public static string[][] GroupsOf(string recipe) => Colours.TryGetValue(recipe, out var textsAll) ? textsAll : new[]
    {
        Filament.ToArray()
    };
    public static string NameOf(string spool) => ColourName.TryGetValue(spool, out var name) ? name : spool;
    public static bool IsFilament(string tpl) => Filament.Contains(tpl);

    // the printer's recipes only carry times and products now: jobs are ordered through Printer (printer_jobs.cs), which takes
    // the
    // filament and the parts. Started the hideout's way a print would cost nothing.
    public static bool BlockContinuous(
        HideoutContinuousProductionStartRequestData request,
        MongoId sessionID,
        ref ItemEventRouterResponse __result)
    {
        if (request.RecipeId is not { } id || !IsPrint(id.ToString()))
            return true;
        __result = Printer.Reject(sessionID, "Use the 3D printer menu");
        return false;
    }

    public static bool Prefix(
        HideoutSingleProductionStartRequestData request,
        MongoId sessionID,
        ref ItemEventRouterResponse __result)
    {
        if (!IsPrint(request.RecipeId.ToString()))
            return true;
        __result = Printer.Reject(sessionID, "Use the 3D printer menu");
        return false;
    }

    // SPT hands out a crafted weapon as its whole default preset; a printed one is its receiver only: the other parts
    // are printed (or bought) apart and fitted in the modding screen
    public static bool BuiltInPart(string tpl) => BuiltIn.Contains(tpl);
    // parts that come fitted to a printed part: template -> (slot, fitted template) (the HTRD27 barrel's sight)
    public static readonly Dictionary<string, (string slot, string tpl)[]> Fitted = new()
    {
        ["afaabce4c0b8131b102aab24"] = new[]
        {
            ("mod_sight_rear", "77f70a59c1989b96d2619d38")
        }
    };

    public static void Fit(List<List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item>> reward)
    {
        foreach (var items in reward)
            foreach (var root in items.ToList())
                if (Fitted.TryGetValue(root.Template.ToString(), out var parts))
                    foreach (var(slot, tpl)in parts)
                        if (!items.Any(i => i.ParentId == root.Id.ToString() && i.SlotId == slot))
                            items.Add(new()
                            {
                                Id = new MongoId(),
                                Template = new MongoId(tpl),
                                ParentId = root.Id.ToString(),
                                SlotId = slot,
                                Upd = new SPTarkov.Server.Core.Models.Eft.Common.Tables.Upd { StackObjectsCount = 1 }
                            });
    }

    public static List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item> Receiver(List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item> items)
    {
        var ids = items.Select(i => i.Id.ToString()).ToHashSet();
        var root = items.FirstOrDefault(i => i.ParentId == null || !ids.Contains(i.ParentId.ToString()!));
        if (root == null)
            return items;
        return new[]
        {
            root
        }.Concat(items.Where(i => i.ParentId == root.Id.ToString() && BuiltIn.Contains(i.Template.ToString()))).ToList();
    }
}

// One part on a build plate of the printer menu's custom page.
public record PlatePart
{
    public string Recipe { get; set; } = "";
    public List<string> Spools { get; set; } = new(); // one filament template per colour group of the recipe
}

// a build plate as the menu used to send it, and as plates/<profile>.json kept it: read once more for a print that was going on
// when the mod was updated (Printer.Migrate)
public record PlateRequest
{
    public List<PlatePart> Parts { get; set; } = new();
    public List<List<PlatePart>> Queued { get; set; } = new();
    public double Seconds { get; set; }
}

public record PaintRequest : SPTarkov.Server.Core.Models.Utils.IRequestData
{
}

[Injectable]
public class PlateRouter(JsonUtil json)
    : StaticRouter(
        json,
        [
            new RouteAction<DriveArm>(
                "/xicarus/printer/drives",
                (url, request, sessionId, output, ct) => new ValueTask<string>(DriveRules.Respond(sessionId, request))),
            new RouteAction<PrinterStateRequest>(
                "/xicarus/printer/state",
                (url, request, sessionId, output, ct) => new ValueTask<string>(Printer.State(sessionId, request))),
            new RouteAction<PrinterShopRequest>(
                "/xicarus/printer/shop",
                (url, request, sessionId, output, ct) => new ValueTask<string>(Printer.ShopState(sessionId, request))),
            new RouteAction<PrinterSetRequest>(
                "/xicarus/printer/set",
                (url, request, sessionId, output, ct) => new ValueTask<string>(Printer.Set(sessionId, request))),
            new RouteAction<PaintRequest>(
                "/xicarus/printer/paint",
                (url, request, sessionId, output, ct) => new ValueTask<string>(Plates.Paints(sessionId))),
            new RouteAction<PaintRequest>(
                "/xicarus/printer/builds",
                (url, request, sessionId, output, ct) => new ValueTask<string>(Plates.Builds(sessionId)))
        ])
{
}

[Injectable(TypePriority = int.MaxValue - 85)]
public class PlateSetup(
    LocaleTable locales,
    JsonUtil json,
    SPTarkov.Server.Core.Helpers.Items.PresetHelper presets,
    SPTarkov.Server.Core.Utils.Cloners.ICloner cloner) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // names in the printer's messages, as the player's English locale has them
        Printer.Locale = key => locales.Global.TryGetValue("en", out var lazyLoad)
            && lazyLoad.Value is { } globalLocaleDictionary
            && globalLocaleDictionary.TryGetValue(key, out var value)
            ? value
            : null;
        Plates.Json = json;
        Plates.Presets = presets;
        Plates.Cloner = cloner;
        return Task.CompletedTask;
    }
}

public static class Plates
{
    public const string Recipe = "c99dbd0718939c1e98dc24ff";
    static readonly Dictionary<string, string> Design = new()
    {
        ["c77dc110a050a2a5eb772a3f"] = "d3dc9ea80e43cb3407040013",
        ["3a1ec1e3565854fde030f26a"] = "d3dc9ea80e43cb3407040013",
        ["62d442db509ffca2984b7817"] = "d3dc9ea80e43cb3407040013",
        ["38f097014d6beeea20123522"] = "d3dc9ea80e43cb3407040013",
        ["2dac8e86b5f7a50c60b48b44"] = "d3dc9ea80e43cb3407040013",
        ["6485acf5a47f6c7d37bf8c1b"] = "d3dc9ea80e43cb3407040013",
        ["13a93e1592e12d8a4aded881"] = "d3dc9ea80e43cb3407040013",
        ["02e346f7b3258102df34c9c8"] = "d3dc9ea80e43cb3407040013",
        ["b8bbcb0f79a0f19afa5f8d03"] = "1b924c54b82adf3fc9443991",
        ["9eac5fb05cdb625d6b92032c"] = "1b924c54b82adf3fc9443991",
        ["516241232d0a24e455979717"] = "1b924c54b82adf3fc9443991",
        ["77a43925f6d6287897680d00"] = "1b924c54b82adf3fc9443991",
        ["9a0a181b86e539792d7c3599"] = "e45d5369f8b5c878d166b9f7",
        ["07904cadd04501c4526487ad"] = "e45d5369f8b5c878d166b9f7",
        ["5e6db16c46e940603ce67d3b"] = "e45d5369f8b5c878d166b9f7",
        ["29b607873842bf826c8a2341"] = "e45d5369f8b5c878d166b9f7",
        ["17ea9e5a2f0d70ab40bc7388"] = "5e72b768ce81642ba274419f",
        ["ff18805c13c3852dea942d9e"] = "3a9eebc9a6d2f8c4b9e2a798",
        ["b41495137c918ca8e112282f"] = "3a9eebc9a6d2f8c4b9e2a798",
        ["fe0d2b370e1fac09253f677a"] = "3a9eebc9a6d2f8c4b9e2a798",
        ["0d536e32c20b1047dfbaeb95"] = "3a9eebc9a6d2f8c4b9e2a798",
        ["0b43ce2bc41dd25d2cdbced6"] = "3a9eebc9a6d2f8c4b9e2a798",
        ["0a5186c87b28e008a1ced7a2"] = "c44207c30cfa5ebdfd47ea35",
        ["b924a64370214d7c4cf06581"] = "a4a88a2a113b597da7df5d01",
        ["e50382a250c6028e7cfac970"] = "ed727e3ed859799f0988513b",
        ["fe1bbc5571b77f5acc06e94a"] = "ed727e3ed859799f0988513b",
        ["6a5bf597d96a9cc1ac9ac820"] = "ed727e3ed859799f0988513b",
        ["88f31a597181e5d108fba1e3"] = "208c76149816bf15a0ffc64b",
        ["393892f098276cfd4fe5afb5"] = "a4a88a2a113b597da7df5d01",
        ["5bd903baf87efdf8200164de"] = "fb809fbfd1ad99d6ca3e216d",
        ["6e62edab94d9c30d8819cd28"] = "2b2e0cc064720c6c461b3bb2",
        ["ef5d70786a7492738b0495cf"] = "2b2e0cc064720c6c461b3bb2",
        ["93e725e5930bf4e58f1e0745"] = "44696d577a6b75093f9dfe62",
        ["08bc0e67dac108e3b6ff03bb"] = "32c12f61369716e9479438e2",
        ["34ab36c27ea38243227b23b2"] = "c2ab0dd89ba022b09fac3edc",
        ["21e09db0e47d54b6a5d1f460"] = "9ca0626fd2a90df980f55c45",
        ["bb5401bb24b98f09dac0a26f"] = "f7d76c325b03347b57187005",
        ["b82baba70e9c50f2b8690bfb"] = "eef90c96e4adc2dcca61b406",
        ["4e2950cb61b67069aff1f2be"] = "eef90c96e4adc2dcca61b406",
        ["e4895c2eb734ddd3107faae8"] = "e95007766c464c1d5b716957",
        ["df378dd360188cc9b6bf104a"] = "c3800822d7a40a762709fbaa",
        ["413080bafce2ac1857b6bbae"] = "9267232469cfe2390b335d71",
        ["53c92359e4e0217df52ceb2d"] = "9267232469cfe2390b335d71",
        ["02ebd9785596393a92d543e3"] = "9267232469cfe2390b335d71",
        ["a5640b6d9fa09d2460ab090e"] = "51e7d2d2d209956f6f829731",
        ["2997316fe0da0762a4107885"] = "a43a6f75ee30a025029d98f4",
        ["9bda7be51e0c2e169b71288d"] = "a43a6f75ee30a025029d98f4",
        ["cc6ae06a2bd15da654a0805e"] = "a43a6f75ee30a025029d98f4",
        ["3dd8ef378ce4d28b92222994"] = "a43a6f75ee30a025029d98f4",
        ["2e3f0b8062df9c9ff8508086"] = "a43a6f75ee30a025029d98f4",
        ["56ea3adc8afd68231fde71a5"] = "a43a6f75ee30a025029d98f4",
        ["f859b9a3d40a6fe8c2886267"] = "a43a6f75ee30a025029d98f4",
        ["c99dbd0718939c1e98dc24ff"] = "a43a6f75ee30a025029d98f4",
        ["28029e9218ec11b97243882e"] = "a43a6f75ee30a025029d98f4"
    };
    static readonly Dictionary<string, string> DesignName = new()
    {
        ["a43a6f75ee30a025029d98f4"] = "FTN.6 suppressor design files",
        ["1b924c54b82adf3fc9443991"] = "FGC-9 MkII design files",
        ["d3dc9ea80e43cb3407040013"] = "Orca V5.3 design files",
        ["e45d5369f8b5c878d166b9f7"] = "3DSS Printorez design files",
        ["5e72b768ce81642ba274419f"] = "Plastikov V4 design files",
        ["3a9eebc9a6d2f8c4b9e2a798"] = "Hitchhiker design files",
        ["c44207c30cfa5ebdfd47ea35"] = "Beer Brat angled grip design files",
        ["a4a88a2a113b597da7df5d01"] = "SL-15 V4.8 design files",
        ["ed727e3ed859799f0988513b"] = "Nylaug design files",
        ["208c76149816bf15a0ffc64b"] = "SL-308 V3.9 design files",
        ["fb809fbfd1ad99d6ca3e216d"] = "STNKR handguard design files",
        ["2b2e0cc064720c6c461b3bb2"] = "Grozn't design files",
        ["eef90c96e4adc2dcca61b406"] = "AR-VAL design files",
        ["32c12f61369716e9479438e2"] = "Typewriter foregrip design files",
        ["c2ab0dd89ba022b09fac3edc"] = "Folding PDW foregrip design files",
        ["9ca0626fd2a90df980f55c45"] = "LSW handguard design files",
        ["f7d76c325b03347b57187005"] = "Picatinny grip adapter design files",
        ["e95007766c464c1d5b716957"] = "FOSS Dot design files",
        ["44696d577a6b75093f9dfe62"] = "Guinea Pig XL design files",
        ["c3800822d7a40a762709fbaa"] = "PVS Nachtmahr design files",
        ["51e7d2d2d209956f6f829731"] = "Super Safety design files",
        ["9267232469cfe2390b335d71"] = "Not-A-Glock design files"
    };
    public static JsonUtil? Json;
    public static SPTarkov.Server.Core.Helpers.Items.PresetHelper? Presets;
    public static SPTarkov.Server.Core.Utils.Cloners.ICloner? Cloner;

    static string Folder
        => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "plates");

    public static string? DesignOf(string recipe) => Design.TryGetValue(recipe, out var text) ? text : null;
    public static bool IsDesign(string tpl) => DesignName.ContainsKey(tpl);
    public static string DesignTitle(string design) => DesignName.TryGetValue(design, out var name) ? name : "design files";

    public static string Ok(string extra = "") => "{" + Json!.Serialize("ok") + ":true" + extra + "}";

    // custom colours: a part printed in filament its colourway does not name keeps them, by item id, in
    // plates/paint_<profile>.json; the printer plugin asks for them (/xicarus/printer/paint) and paints the models
    static string PaintFile(string session) => System.IO.Path.Combine(Folder, "paint_" + session + ".json");

    public static Dictionary<string, List<string>> PaintsOf(string session)
    {
        var path = PaintFile(session);
        if (!System.IO.File.Exists(path))
            return new();
        var paints = Json!.Deserialize<Dictionary<string, List<string>>>(System.IO.File.ReadAllText(path));
        if (paints == null || paints.Values.Any(s => s == null || s.Any(string.IsNullOrEmpty)))
            throw new InvalidOperationException("Unreadable paint record");
        return paints;
    }

    public static string Paints(MongoId sessionId)
    {
        try
        {
            return Json!.Serialize(PaintsOf(sessionId.ToString())) ?? "{}";
        }
        catch (Exception)
        {
            Printer.WarnOnce(null, "custom colours", "Check the saved paint file.");
            return "{}";
        }
    }

    // the profile's saved weapon builds for the printer menu's Builds list: each item's template and slot, and its own
    // colours where it has them (paint by item id), so a whole build can be laid on the plate in its colours
    public static string Builds(MongoId sessionId)
    {
        try
        {
            var full = PrinterPatch.Profiles?.GetFullProfile(sessionId);
            var paints = PaintsOf(sessionId.ToString());
            var builds = new List<Dictionary<string, object?>>();
            foreach (var weaponBuild in full?.UserBuildData?.WeaponBuilds ?? new())
            {
                if (weaponBuild.Items == null || weaponBuild.Items.Count == 0)
                    continue;
                builds.Add(new Dictionary<string, object?>
                {
                    ["name"] = weaponBuild.Name,
                    ["items"] = weaponBuild.Items.Select(i => new Dictionary<string, object?>
                    {
                        ["tpl"] = i.Template.ToString(),
                        ["slot"] = i.SlotId ?? "",
                        ["spools"] = paints.TryGetValue(i.Id.ToString(), out var texts) ? texts : null,
                    }).ToList(),
                });
            }

            return Json!.Serialize(new Dictionary<string, object> { ["ok"] = true, ["builds"] = builds })
                ?? "{\"ok\":false,\"builds\":[]}";
        }
        catch (Exception)
        {
            Printer.WarnOnce(null, "saved builds", "Check your saved build and colour data.");
            return "{\"ok\":false,\"builds\":[]}";
        }
    }

    public static bool Custom(PlatePart p)
    {
        var groups = PrinterPatch.GroupsOf(p.Recipe);
        if (p.Spools.Count != groups.Length)
            return true;
        for (var i = 0; i < groups.Length; i++)
            if (!groups[i].Contains(p.Spools[i]))
                return true;
        return false;
    }

    public static void KeepPaints(string session, IEnumerable<KeyValuePair<string, List<string>>> add)
    {
        try
        {
            var list = add.ToList();
            if (list.Count == 0)
                return;
            lock (PaintCarry.Gate)
            {
                var paints = PaintsOf(session);
                foreach (var(id, spools)in list)
                    paints[id] = spools;
                System.IO.Directory.CreateDirectory(Folder);
                var file = PaintFile(session);
                System.IO.File.WriteAllText(
                    file + ".new",
                    Json!.Serialize(paints) ?? throw new InvalidOperationException("Missing paint data"));
                System.IO.File.Move(file + ".new", file, true);
            }

            PaintCarry.Know(session, list.Select(x => x.Key));
        }
        catch (Exception)
        {
            Printer.WarnOnce(null, "custom colours", "Check the saved paint file and folder access.");
        }
    }

    // a printed item as it comes off the printer: a gun is its receiver, with only what is printed into it
    public static List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item> Made(MongoId tpl)
    {
        if (Presets!.HasPreset(tpl))
        {
            var items = Cloner!.Clone(Presets.GetDefaultPreset(tpl)!.Items)!.ReplaceIDs().ToList();
            items.RemapRootItemId();
            var made = PrinterPatch.Receiver(items);
            made[0].ParentId = null;
            made[0].SlotId = null;
            return made;
        }

        return new()
        {
            new()
            {
                Id = new MongoId(),
                Template = tpl,
                Upd = new SPTarkov.Server.Core.Models.Eft.Common.Tables.Upd
                {
                    StackObjectsCount = 1
                }
            }
        };
    }

    public static string FolderPath => Folder;
}

// Level 4's recycler: printed parts from the stash go in the hopper and come out as spools of recycled filament holding a share
// of what they were printed from (Printer.Recycle makes the job). A part with mods on it (other than parts printed into it) is
// refused: take the mods off first.
public static class Recycler
{
    public const string Recipe = "28029e9218ec11b97243882e";
    public const string Spool = "df5cbb66b2dfb2cbcd6fa544";
    const double Yield = 0.7;
    static readonly Dictionary<string, int> Printed = new()
    {
        ["6ad3271e730fb296804bba37"] = 120,
        ["787e0aff6d14a6748348dd96"] = 70,
        ["a637de44035baf0dde8a25f9"] = 100,
        ["c34880599acab064aacd2777"] = 130,
        ["a0ff8c6a755cb2e5836f6c02"] = 60,
        ["8512ce5aa527d3888cd8b7d1"] = 80,
        ["027336ab7c797cf8dfc13a32"] = 55,
        ["df8b29c28d117e5b9606398f"] = 13,
        ["f67afba70527c1e218aae045"] = 190,
        ["4f6a79c7efb335b888136aa2"] = 150,
        ["bdb12d8bb1c8b15d3469b83b"] = 140,
        ["d94cad50040558a21cff8c8e"] = 95,
        ["b5da603d2553d9f31499382e"] = 230,
        ["91fef592413a1dd4a19fa29b"] = 190,
        ["44dd5e5abfcc4276be23a658"] = 120,
        ["7163dc53b7ea3fa607bad126"] = 20,
        ["a83411c646e8a1a8652f603e"] = 160,
        ["7f2925a85e1b11421003c861"] = 140,
        ["f0fb1a331bb7fca2ec3484d6"] = 180,
        ["b99bbcf78398c2eea6ff8904"] = 45,
        ["9769a995b6c0badab2e1a693"] = 210,
        ["ee22f7a72a45aebfa44292bf"] = 160,
        ["03a9dce634b8c464ddb1bdd2"] = 260,
        ["f23594b00ba6326f196c2deb"] = 120,
        ["ed2320e6a99f08437629b835"] = 230,
        ["764762ab7f5a0ae4bc1ed407"] = 60,
        ["a75fe70c77696ba51d4419e9"] = 200,
        ["0b0eb8b378fd78b0006d972e"] = 260,
        ["097f41bfdc4d226b91dfca45"] = 110,
        ["f12950a7055512e656d2eb56"] = 70,
        ["c603967716a93a32f05e2820"] = 290,
        ["ff10658a6896d83bfec7fb3e"] = 230,
        ["083cd9e2b0cb639b3cf172df"] = 120,
        ["82c3e14b032f3148e2da91e9"] = 720,
        ["29d6c22c28258e2792ca923b"] = 62,
        ["8b109a53834374e52de1853c"] = 111,
        ["112e2ca3995da8873f8db1d8"] = 72,
        ["107464fcc6b64d9ed6cec8e5"] = 262,
        ["471879bccf6f5f713b7a7e18"] = 26,
        ["4443ced243a16508393e66c9"] = 430,
        ["3031e2c0531e1daef74039cd"] = 485,
        ["e8e0c46d28183a491bbf4297"] = 170,
        ["0e186aea34c10567558c07f3"] = 90,
        ["cc8e149704f0d259f4915ae8"] = 5,
        ["4429e2399ac263ccc9a5b399"] = 140,
        ["ceb28dac5aab56fa67a4fd06"] = 90,
        ["2f35fda9e19bcce042a53053"] = 70,
        ["b2c4efd22b60ac9892e815ca"] = 75,
        ["afaabce4c0b8131b102aab24"] = 260,
        ["354216558a29d4d275914045"] = 950,
        ["bae377bf256136ea9f10471c"] = 210,
        ["cfef06faa528d35272a66518"] = 55,
        ["4fe065c3f69c3330cce6930b"] = 24
    }; // printed item template -> grams
    // shredding, then extruding about 0.7 kg an hour, at the printer's time scale (ar57_server.time_scale)
    public static double SecondsFor(double grams) => Math.Max(60, Math.Round((300 + grams * 5) * 0.05327510917030567));

    // the hopper's grams back; null with a reason when an item cannot go in
    public static string? Check(PmcData pmc, List<string> ids, out double grams)
    {
        grams = 0;
        var items = pmc.Inventory?.Items ?? new();
        var byId = items.ToDictionary(i => i.Id.ToString());
        var stash = pmc.Inventory?.Stash?.ToString();
        if (ids.Count == 0)
            return "Put printed parts in the hopper first";
        foreach (var id in ids.Distinct())
        {
            if (!byId.TryGetValue(id, out var item))
                return "A part in the hopper is no longer in your stash";
            if (!Printed.TryGetValue(item.Template.ToString(), out var g))
                return "Only printed parts can be recycled";
            var inStash = false;
            for (var x = item; x != null; x = x.ParentId != null && byId.TryGetValue(x.ParentId, out var up) ? up : null)
                if (x.ParentId == stash)
                {
                    inStash = true;
                    break;
                }

            if (!inStash)
                return "Recycle parts from the stash, not from your gear";
            var stack = new Stack<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item>(items.Where(c => c.ParentId == id));
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                if (PrinterPatch.BuiltInPart(c.Template.ToString()))
                    continue;
                if (!Printed.ContainsKey(c.Template.ToString()) || ids.Contains(c.Id.ToString()))
                    return "Take the mods off a part before recycling it";
                foreach (var itemCc in items.Where(i => i.ParentId == c.Id.ToString()))
                    stack.Push(itemCc);
            }

            grams += g;
        }

        grams = Math.Floor(grams * Yield);
        return null;
    }

    // spools of recycled filament, 1 kg each at most, holding the grams won back
    public static List<List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item>> SpoolsOf(double left)
    {
        var reward = new List<List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item>>();
        while (left > 0)
        {
            var g = Math.Min(1000, left);
            reward.Add(new List<SPTarkov.Server.Core.Models.Eft.Common.Tables.Item>
            {
                new()
                {
                    Id = new MongoId(),
                    Template = new MongoId(Spool),
                    Upd = new SPTarkov.Server.Core.Models.Eft.Common.Tables.Upd
                    {
                        StackObjectsCount = 1,
                        Resource = new SPTarkov.Server.Core.Models.Eft.Common.Tables.UpdResource { Value = g },
                    },
                }
            });
            left -= g;
        }

        return reward;
    }
}
