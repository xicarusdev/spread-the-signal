#nullable enable
using Microsoft.Extensions.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Inventory;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;

namespace SpreadTheSignal;

// The dry box holds one spool. It is kept in the printer's own state (PrinterState.DryBox) in the same form as a slot of the
// AMS, so a
// print draws from it, an order that is called off gives back to it and an empty core leaves it by the code the AMS uses. While
// a spool is
// in the box it is not in the inventory: it is always in exactly one of the two, moved within one answer under the printer's
// lock.
// The box never holds a print back: a fiber spool in the stash prints all the same and goes into the box by itself if it can.
public static partial class Printer
{
    static HideoutItem? InBox(PrinterState st) => st.DryBox?.Items?.FirstOrDefault();

    static IEnumerable<HideoutSlot> SpoolSlots(PmcData pmc, PrinterState? st)
    {
        foreach (var slot in Area(pmc)?.Slots ?? new())
            yield return slot;
        if (st?.DryBox is { } box)
            yield return box;
    }

    static bool Fiber(string tpl) => Filament.TryGetValue(tpl, out var filamentData) && filamentData.x == 1;

    // what a job drew through the box: all carbon and glass fiber, and whatever else lay in it when it was ordered
    static IEnumerable<TakenSpool> Through(PrintJob job) => job.TakenSpools.Where(t => t.Box || Fiber(t.Tpl));

    // a print is running off the box: the spool stays until it is done, or until the power is gone
    static bool Feeding(PmcData pmc, PrinterState st)
        => Powered(pmc) && st.Jobs.Any(j => j.Printer > 0 && j.Left > 0 && Through(j).Any());

    // order "box" with a spool's id: from the stash into the box. What is in the box takes its place in the stash
    static string? BoxIn(PmcData pmc, MongoId session, PrinterState st, string id, ItemEventRouterResponse output)
    {
        if (Held(st, nameof(PrinterState.DryBox)))
            return "Dry box data needs review";
        if (Level(pmc) < 3)
            return "Dry box · level 3";
        if (Feeding(pmc, st))
            return "Printing";
        var item = Look(pmc).Spools.FirstOrDefault(s => s.Item != null && s.Grams > 0 && s.Item.Id.ToString() == id)?.Item;
        return item == null ? "Spool not in the stash" : Load(pmc, session, st, item, output);
    }

    // order "unbox": back into the stash, the same spool with the same weight. No room: it stays in the box
    static string? BoxOut(PmcData pmc, MongoId session, PrinterState st, ItemEventRouterResponse output)
    {
        if (Held(st, nameof(PrinterState.DryBox)))
            return "Dry box data needs review";
        if (InBox(st) == null)
            return "Dry box empty";
        if (Feeding(pmc, st))
            return "Printing";
        return Unload(pmc, session, st, output) ? null : "Stash full";
    }

    static bool Unload(PmcData pmc, MongoId session, PrinterState st, ItemEventRouterResponse output)
    {
        if (InBox(st)is not { } held)
            return true;
        var group = new List<Item>
        {
            Loose(held)
        };
        if (pmc.Inventory!.Items!.Any(i => i.Id == held.Id))
            return false; // leave both records for review
        if (!Fits(session, group))
            return false;
        var raid = held.Upd?.SpawnedInSession == true;
        Inventory.AddItemsToStash(
            session,
            new AddItemsDirectRequest
            {
                ItemsWithModsToAdd = new List<List<Item>> { group },
                FoundInRaid = raid,
                UseSortingTable = false,
                Callback = null
            },
            pmc,
            output);
        if (pmc.Inventory.Items!.All(i => i.Id != held.Id))
            return false; // not placed after all
        st.DryBox = null;
        return true;
    }

    static Item Loose(HideoutItem held)
        => Clone(new List<Item>
        {
            new() { Id = held.Id, Template = held.Template, Upd = held.Upd ?? new Upd { StackObjectsCount = 1 } }
        })[0];

    static string? Load(PmcData pmc, MongoId session, PrinterState st, Item item, ItemEventRouterResponse output)
    {
        if (pmc.Inventory!.Items!.Any(i => i.ParentId == item.Id.ToString()))
            return "Spool not in the stash";
        var held = InBox(st);
        var into = new HideoutSlot
        {
            LocationIndex = 0,
            Items = new()
            {
                new HideoutItem
                {
                    Id = item.Id,
                    Template = item.Template,
                    Upd = Clone(new List<Item> { item })[0].Upd
                }
            }
        };
        Item? back = null;
        if (held != null && SamePlace(pmc, item, held))
        {
            // straight into the new one's place, so a full stash is no obstacle. Only in the stash's own grid: the game can not
            // put an
            // item an answer brings into a case
            back = Loose(held);
            (back.ParentId, back.SlotId, back.Location) = (item.ParentId, item.SlotId, item.Location);
        }
        else if (held != null && !Unload(pmc, session, st, output))
            return "Stash full";
        Inventory.RemoveItem(pmc, item.Id, session, output);
        output.ProfileChanges[session].Items!.ChangedItems!.RemoveAll(i => i.Id == item.Id); // an order may just have drawn on it: gone, not changed
        st.DryBox = into;
        if (back == null)
            return null;
        pmc.Inventory.Items!.Add(back);
        output.ProfileChanges[session].Items!.NewItems!.Add(back);
        return null;
    }

    static bool SamePlace(PmcData pmc, Item item, HideoutItem held)
        => item.ParentId == pmc.Inventory?.Stash?.ToString()
            && InGrid(item)
            && pmc.Inventory!.Items!.All(i => i.Id != held.Id)
            && Templates.Items.TryGetValue(item.Template, out var templateItem)
            && Templates.Items.TryGetValue(held.Template, out var templateItemB)
            && templateItem.Properties?.Width == templateItemB.Properties?.Width
            && templateItem.Properties?.Height == templateItemB.Properties?.Height;

    // an order has drawn on a fiber spool in the stash: what is left of that spool goes into the box. Never at the cost of the
    // order, and
    // never in place of a spool another print still draws on
    static void SelfLoad(PmcData pmc, MongoId session, PrinterState st, PrintJob job, ItemEventRouterResponse output)
    {
        if (Level(pmc) < 3 || Held(st, nameof(PrinterState.DryBox)) || ReservationsUnknown(st))
            return;
        try
        {
            var item = job.TakenSpools
                .Where(t => !t.Box && Fiber(t.Tpl))
                .Select(t => pmc.Inventory!.Items!.FirstOrDefault(i => i.Id.ToString() == t.From))
                .FirstOrDefault(i => i != null);
            if (item == null
                || InBox(st)is { } held && st.Jobs.Any(j => j.Left > 0 && j.TakenSpools.Any(t => t.From == held.Id.ToString())))
                return;
            Load(pmc, session, st, item, output);
        }
        catch (Exception error)
        {
            Log.LogWarning(error, "xicarus: the spool stays in the stash");
        }
    }

    // for the client: the spool in the box, what the running prints draw through it, and with the full list what could go in
    static void PublishBox(PmcData pmc, PrinterState st, Stock? stock, Dictionary<string, object?> o)
    {
        if (Held(st, nameof(PrinterState.DryBox)))
        {
            o["box"] = D(("blocked", true), ("loose", Array.Empty<object>()), ("draw", Array.Empty<object>()));
            return;
        }

        var held = InBox(st);
        var box = D(
            ("id", held?.Id.ToString()),
            ("tpl", held?.Template.ToString()),
            ("grams", held == null ? 0.0 : GramsOn(held.Upd)),
            ("feeding", Feeding(pmc, st)),
            (
                "draw",
                st.Jobs
                    .Where(j => j.Printer > 0 && j.Left > 0)
                    .SelectMany(j => Through(j).GroupBy(t => t.Tpl).Select(g => D(
                        ("job", j.Order.Id),
                        ("tpl", g.Key),
                        ("grams", g.Sum(t => t.Grams)))))
                    .ToList()));
        if (stock != null)
            box["loose"] = stock.Spools
                .Where(s => s.Item != null && s.Grams > 0 && !stock.Kids.ContainsKey(s.Item.Id.ToString()))
                .GroupBy(s => s.Tpl)
                .Select(g => g.OrderBy(s => s.Grams).First())
                .OrderByDescending(s => Fiber(s.Tpl))
                .ThenBy(s => Name(s.Tpl))
                .Select(s => D(("id", s.Item!.Id.ToString()), ("tpl", s.Tpl), ("grams", s.Grams)))
                .ToList();
        o["box"] = box;
    }
}
