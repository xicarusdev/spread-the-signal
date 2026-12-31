#nullable enable
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.DI.Routing;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Inventory;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SpreadTheSignal;

public sealed record PourRequest : BaseInteractionRequestData
{
    public const string Operation = "XicarusSpoolPour";
    [JsonPropertyName("requestId")]
    public string? Token { get; set; }

    [JsonPropertyName("sourceId")]
    public string? Source { get; set; }

    [JsonPropertyName("targetId")]
    public string? Target { get; set; }

    [JsonPropertyName("sourceAmount")]
    public double? FromGrams { get; set; }

    [JsonPropertyName("targetAmount")]
    public double? ToGrams { get; set; }
}

[Injectable(TypePriority = int.MaxValue - 83)]
public sealed class PourSetup(IReadOnlyList<SptMod> mods) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken ct)
    {
        Printer.PourEnabled = mods.Any(m => string.Equals(
            m?.ModMetadata?.ModGuid,
            "com.lacyway.mc",
            StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    }
}

[Injectable]
public sealed class PourEvents(ICloner cloner)
    : ItemEventRouter([new ItemRouteAction<PourRequest>(
        PourRequest.Operation,
        (url, pmc, body, session, output, ct) => new ValueTask<ItemEventRouterResponse>(Printer.Pour(
            session,
            pmc,
            body,
            output,
            cloner,
            ct)))]);

public static partial class Printer
{
    internal static bool PourEnabled;
    static readonly HashSet<(MongoId, Guid)> poured = [];

    // Read the small set of active reservations. Never scan a stash from a menu poll.
    static IEnumerable<string> PourBlocks(PmcData pmc, PrinterState state)
    {
        // The item event refuses changes to insured and hot-keyed rows.
        // Advertise the same exclusions before offering the green target.
        if (pmc.InsuredItems != null)
            foreach (var row in pmc.InsuredItems)
                if (row.ItemId is { } insured)
                    yield return insured.ToString();
        if (pmc.Inventory?.FastPanel != null)
            foreach (var id in pmc.Inventory.FastPanel.Values)
                yield return id.ToString();
        foreach (var slot in Area(pmc)?.Slots ?? [])
            foreach (var item in slot.Items ?? [])
                yield return item.Id.ToString();
        if (InBox(state)is { } held)
            yield return held.Id.ToString();
        if (state is RetainedState safe)
            foreach (var id in safe.HeldIds)
                yield return id;
        foreach (var job in state.Jobs)
        {
            if (job.Left <= 0)
                continue;
            foreach (var roll in job.TakenSpools)
                yield return roll.From;
            foreach (var unit in job.TakenItems)
                foreach (var item in unit)
                    yield return item.Id.ToString();
        }
    }

    static void PublishPour(PmcData pmc, PrinterState state, Dictionary<string, object?> reply)
    {
        if (!PourEnabled || ReservationsUnknown(state) || Held(state, nameof(PrinterState.DryBox)))
            return;
        try
        {
            reply["pourBlock"] = PourBlocks(pmc, state).ToArray();
            reply["spoolPour"] = true;
        }
        catch
        { /* Unreadable reservations leave the optional action unavailable. */
        }
    }

    static int Milli(double? grams)
    {
        if (grams is not (>= 0 and <= 1000) || !double.IsFinite(grams.Value))
            throw new InvalidOperationException();
        var units = (int)Math.Round(grams.Value * 1000);
        if (Math.Abs(grams.Value * 1000 - units) > 0.000001)
            throw new InvalidOperationException();
        return units;
    }

    internal static ItemEventRouterResponse Pour(
        MongoId session,
        PmcData pmc,
        PourRequest r,
        ItemEventRouterResponse output,
        ICloner cloner,
        CancellationToken ct)
    {
        ItemEventRouterResponse Refuse()
        {
            (output.Warnings ??= []).Add(new Warning
            {
                Code = BackendErrorCodes.ItemsMissingFromStash,
                ErrorMessage = "Spools unavailable or changed"
            });
            return output;
        }

        if (output.Warnings is { Count: > 0 })
            return output;
        if (!PourEnabled)
            return Refuse();
        lock (Gate)
        {
            try
            {
                if (ct.IsCancellationRequested
                    || session.IsEmpty
                    || r.Action != PourRequest.Operation
                    || r.FromOwner != null
                    || r.ToOwner != null
                    || r.ExtensionData is { Count: > 0 }
                    || r.Token is not { Length: 32 }
                    || !Guid.TryParseExact(r.Token, "N", out var token)
                    || token == Guid.Empty
                    || poured.Count >= 65536
                    || poured.Contains((session, token))
                    || r.Source is not { Length: 24 }
                    || r.Target is not { Length: 24 }
                    || r.Source == r.Target
                    || output.ProfileChanges?.GetValueOrDefault(session)?.Items is not { } delta
                    || delta.NewItems is not { Count: 0 }
                    || delta.DeletedItems is not { Count: 0 }
                    || delta.ChangedItems is not { Count: 0 })
                    return Refuse();
                var full = Profiles.GetFullProfile(session);
                if (Paused(full)
                    || PendingBackup(full)
                    || full?.CharacterData?.PmcData == null
                    || !ReferenceEquals(full.CharacterData.PmcData, pmc)
                    || pmc.Inventory?.Items is not { } items
                    || Area(pmc) == null)
                    return Refuse();
                var inv = pmc.Inventory;
                // StateOf could migrate old saves. This action must only read reservations.
                PrinterState printerState = new();
                if (full.ExtensionData?.TryGetValue(Key, out var raw) == true)
                    printerState = ReadSections(full, pmc, raw);
                if (ReservationsUnknown(printerState) || Held(printerState, nameof(PrinterState.DryBox)))
                    return Refuse();
                if (PourBlocks(pmc, printerState).Any(id => id == r.Source || id == r.Target))
                    return Refuse();
                var map = items.ToDictionary(i => i.Id.ToString(), StringComparer.Ordinal);
                if (!map.TryGetValue(r.Source, out var from)
                    || !map.TryGetValue(r.Target, out var to)
                    || from.Id.IsEmpty
                    || to.Id.IsEmpty
                    || from.Template != to.Template
                    || !Filament.ContainsKey(from.Template.ToString())
                    || !Templates.Items.ContainsKey(from.Template)
                    || items.Any(i => i.ParentId == r.Source || i.ParentId == r.Target)
                    || pmc.InsuredItems?.Any(i => i.ItemId == from.Id || i.ItemId == to.Id) == true
                    || inv.FastPanel?.Values.Any(id => id == from.Id || id == to.Id) == true)
                    return Refuse();

                bool Owned(Item item)
                {
                    int steps = 0;
                    if ((item.Upd?.StackObjectsCount ?? 1) != 1 || item.Upd?.UnlimitedCount == true || !InGrid(item))
                        return false;
                    for (int depth = 0; depth < 32; depth++)
                    {
                        if (item.Upd?.PinLockState is not (null or PinLockState.Free)
                            || item.ParentId == null
                            || string.IsNullOrEmpty(item.SlotId)
                            || !map.TryGetValue(item.ParentId, out var parent))
                            return false;
                        if (parent.Id == inv.Equipment)
                            return depth > 0 && item.Location == null && item.SlotId is "Backpack" or "TacticalVest" or "Pockets";
                        if (!InGrid(item) || !Templates.Items.TryGetValue(parent.Template, out var host))
                            return false;
                        if (parent.Id == inv.Stash)
                            return item.SlotId == "hideout";
                        if (host.Properties?.Grids?.Any(g => g.Name == item.SlotId) != true)
                            return false;
                        for (var mongoId = parent.Template; !mongoId.IsEmpty;)
                        {
                            if (mongoId == SecureContainer || !Templates.Items.TryGetValue(mongoId, out var tpl))
                                return false;
                            if (++steps > 128)
                                return false;
                            mongoId = tpl.Parent;
                        }

                        item = parent;
                    }

                    return false;
                }

                if (!Owned(from) || !Owned(to))
                    return Refuse();
                int a = Milli(from.Upd?.Resource?.Value ?? Full), b = Milli(to.Upd?.Resource?.Value ?? Full);
                if (a == 0 || b == 1000000 || a != Milli(r.FromGrams) || b != Milli(r.ToGrams))
                    return Refuse();
                int transfer = Math.Min(a, 1000000 - b);
                Item Changed(Item row, int units)
                {
                    var copy = cloner.Clone(row) ?? throw new InvalidOperationException();
                    if (ReferenceEquals(copy, row)
                        || (copy.Upd != null && ReferenceEquals(copy.Upd, row.Upd))
                        || (copy.Upd?.Resource != null && ReferenceEquals(copy.Upd.Resource, row.Upd?.Resource)))
                        throw new InvalidOperationException();
                    ((copy.Upd ??= new Upd
                    {
                        StackObjectsCount = 1
                    }

                    ).Resource ??= new()).Value = units / 1000.0;
                    return copy;
                }

                var dest = Changed(to, b + transfer);
                dest.Upd!.SpawnedInSession = from.Upd?.SpawnedInSession == true && to.Upd?.SpawnedInSession == true;
                var next = items.ToList();
                next[items.IndexOf(to)] = dest;
                List<Item> changed = [dest];
                List<DeletedItem> deleted = [];
                if (transfer == a)
                {
                    next.RemoveAt(items.IndexOf(from));
                    deleted.Add(new() { Id = from.Id });
                }
                else
                {
                    var left = Changed(from, a - transfer);
                    next[items.IndexOf(from)] = left;
                    changed.Add(left);
                }

                var pending = cloner.Clone(changed);
                if (pending == null
                    || !ReferenceEquals(items, inv.Items)
                    || ct.IsCancellationRequested
                    || !poured.Add((session, token)))
                    return Refuse();
                delta.ChangedItems = pending;
                delta.DeletedItems = deleted;
                inv.Items = next;
                return output;
            }
            catch
            {
                return Refuse();
            }
        }
    }
}
