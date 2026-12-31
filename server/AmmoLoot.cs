using HarmonyLib;
using Microsoft.Extensions.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Items;

namespace SpreadTheSignal;

// Add only to the copy used by one dynamic loot roll. Keep the cached spawn
// records, existing weights, forced spawns and other mods' choices intact.
[Injectable(TypePriority = int.MaxValue - 80)]
public sealed class AmmoLoot(TemplateTable templates, ItemFilterService filters, LocationConfig config, ILogger<AmmoLoot> log)
    : IOnLoad
{
    const string Owner = "com.xicarus.spreadthesignal.looseammo";
    static readonly MongoId Ammo = new("5485a8684bdc2da71d8b4567");
    static readonly MongoId Box = new("543be5cb4bdc2deb348b4568");
    static readonly MongoId Standard = new("ad683cd5bdf05f1eb56f903a");
    static readonly MongoId Hollow = new("94e45430a43c744d30fe0b7d");
    static readonly string[] Reserved = ["christmas", "halloween", "scourge", "event_", "quest_", "xicarus_"];
    static AmmoLoot? live;
    static int errors;
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var method = AccessTools.Method(typeof(LocationLootGenerator), nameof(LocationLootGenerator.GenerateDynamicLoot));
            if (method == null
                || !method.GetParameters().Any(p => p.Name == "dynamicLootDist" && p.ParameterType == typeof(LooseLoot))
                || !method.GetParameters().Any(p => p.Name == "locationName" && p.ParameterType == typeof(string)))
                throw new InvalidOperationException("Changed dynamic loot method");
            if (Harmony.GetPatchInfo(method)?.Prefixes.Any(p => p.owner == Owner) != true)
                new Harmony(Owner).Patch(
                    method,
                    prefix: new HarmonyMethod(typeof(AmmoLoot), nameof(Before)) { priority = Priority.Last });
            live = this;
        }
        catch (Exception error)
        {
            log.LogWarning(error, "Loose .22 additions disabled. Trader offers remain available.");
        }

        return Task.CompletedTask;
    }

    static void Before(ref LooseLoot dynamicLootDist, string locationName)
    {
        if (live is not { } active)
            return;
        try
        {
            dynamicLootDist = active.Extend(dynamicLootDist, locationName);
        }
        catch (Exception error)
        {
            if (Interlocked.Increment(ref errors) == 1)
                active.Report(error);
        }
    }

    void Report(Exception error) => log.LogWarning(error, "Skipped optional loose ammunition for this roll");
    static bool IsReserved(string? value)
    {
        if (value == null)
            return false;
        foreach (var text in Reserved)
            if (value.Contains(text, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    bool Eligible(MongoId id)
        => templates.Items.TryGetValue(id, out var templateItem)
            && templateItem.Parent == Ammo
            && templateItem.Properties?.QuestItem == false
            && !filters.IsItemBlacklisted(id)
            && !filters.IsLootableItemBlacklisted(id);

    public LooseLoot Extend(LooseLoot source, string map)
    {
        if (source?.Spawnpoints == null || string.IsNullOrWhiteSpace(map) || IsReserved(map))
            return source!;
        bool sv = Eligible(Standard), hp = Eligible(Hollow);
        if (!sv && !hp)
            return source;
        var deny = config.LooseLootBlacklist?.GetValueOrDefault(map.ToLowerInvariant());
        var forced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spawnpoint in source.SpawnpointsForced ?? [])
        {
            if (spawnpoint?.Template?.Id != null)
                forced.Add(spawnpoint.Template.Id);
            if (!string.IsNullOrWhiteSpace(spawnpoint?.LocationId))
                forced.Add(spawnpoint.LocationId);
        }

        var points = source.Spawnpoints.ToList();
        int changes = 0;
        for (int i = 0; i < points.Count; ++i)
        {
            var point = points[i];
            if (point?.Template is not { IsContainer: false, IsAlwaysSpawn: false } tpl
                || point.Probability is not (> 0 and < 1)
                || string.IsNullOrEmpty(tpl.Id)
                || tpl.Items == null
                || point.ItemDistribution == null
                || deny?.Contains(tpl.Id) == true
                || forced.Contains(tpl.Id)
                || forced.Contains(point.LocationId ?? "")
                || IsReserved(tpl.Id)
                || IsReserved(point.LocationId))
                continue;

            double ammoWeight = 0;
            bool skip = false;
            foreach (var row in tpl.Items)
            {
                if (!string.IsNullOrEmpty(row.ParentId))
                    continue;
                if (row.Template == Standard
                    || row.Template == Hollow
                    || !templates.Items.TryGetValue(row.Template, out var templateItem)
                    || templateItem.Properties?.QuestItem != false)
                {
                    skip = true;
                    break;
                }

                // Most maps use a box as the root and cartridges as children.
                // Count a root's distribution only once. Never count the cartridges inside it.
                if ((templateItem.Parent != Ammo && templateItem.Parent != Box) || string.IsNullOrEmpty(row.ComposedKey))
                    continue;
                foreach (var weight in point.ItemDistribution)
                    if (weight.ComposedKey?.Key == row.ComposedKey && weight.RelativeProbability is> 0)
                        ammoWeight += weight.RelativeProbability.Value;
            }

            if (skip || !(ammoWeight > 0) || !double.IsFinite(ammoWeight))
                continue;
            var rows = tpl.Items.ToList();
            var weights = point.ItemDistribution.ToList();
            void Add(MongoId item, double proportion)
            {
                var id = new MongoId();
                var key = "sts-ammo-" + id;
                rows.Add(new SptLootItem { Id = id, Template = item, ComposedKey = key });
                weights.Add(new LooseLootItemDistribution
                {
                    ComposedKey = new ComposedKey { Key = key },
                    RelativeProbability = ammoWeight * proportion
                });
            }

            if (sv)
                Add(Standard, 0.03);
            if (hp)
                Add(Hollow, 0.015);
            points[i] = point with
            {
                Template = tpl with
                {
                    Items = rows
                },
                ItemDistribution = weights
            };
            ++changes;
        }

        return changes == 0 ? source : source with
        {
            Spawnpoints = points
        };
    }
}
